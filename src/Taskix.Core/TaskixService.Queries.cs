using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Taskix.Core;

public sealed partial class TaskixService
{
	private const string ProjectSelect = """
		SELECT id, key, name, description, created_at,
			(SELECT group_concat(path, char(31)) FROM project_paths WHERE project_id = projects.id),
			(SELECT group_concat(key, char(31)) FROM project_aliases WHERE project_id = projects.id)
		FROM projects
		""";

	private const string TaskSelect = """
		SELECT t.id, p.key, t.number, t.title, t.description, t.status, t.priority,
			(SELECT p.key || '-' || parent.number FROM tasks parent WHERE parent.id = t.parent_id),
			(SELECT group_concat(label, char(31)) FROM task_labels WHERE task_id = t.id),
			t.claimed_by, t.claimed_at, t.created_at, t.updated_at, t.design, t.summary, t.session,
			(SELECT name FROM regions WHERE id = t.region_id)
		FROM tasks t JOIN projects p ON p.id = t.project_id
		""";

	private const string EntrySelect = """
		SELECT e.id, p.key, p.key || '-' || t.number, e.kind, e.body, e.author, e.created_at, e.reply_to, e.retracted_at, e.retracted_reason
		FROM entries e JOIN projects p ON p.id = e.project_id LEFT JOIN tasks t ON t.id = e.task_id
		""";

	private const string ActivitySelect = """
		SELECT a.seq, p.key, p.key || '-' || t.number, a.entry_id, a.actor, a.at, a.kind, a.field, a.old_value, a.new_value
		FROM activity a JOIN projects p ON p.id = a.project_id LEFT JOIN tasks t ON t.id = a.task_id
		""";

	private const string OpenStatuses = "'InProgress', 'Blocked', 'Review'";

	private const string OpenQuestion = """
		e.kind = 'Question' AND e.retracted_at IS NULL
			AND NOT EXISTS (SELECT 1 FROM entries reply WHERE reply.reply_to = e.id AND reply.retracted_at IS NULL)
		""";

	public IReadOnlyList<Project> ListProjects() => Read(sql => Projects(sql, "ORDER BY key"));

	public Project GetProject(string projectRef) => Read(sql => ResolveProject(sql, projectRef));

	public TaskItem GetTaskItem(string taskRef) => Read(sql => LoadTask(sql, ResolveTask(sql, taskRef).Id));

	public TaskDetail GetTask(string taskRef) =>
		Read(sql =>
		{
			var id = ResolveTask(sql, taskRef).Id;
			var links = sql.Query(
				"""
				SELECT fp.key || '-' || f.number, tp.key || '-' || target.number, l.kind
				FROM task_links l
				JOIN tasks f ON f.id = l.from_id JOIN projects fp ON fp.id = f.project_id
				JOIN tasks target ON target.id = l.to_id JOIN projects tp ON tp.id = target.project_id
				WHERE l.from_id = $id OR l.to_id = $id
				ORDER BY l.kind, f.number, target.number
				""",
				reader => new TaskLink(reader.GetString(0), reader.GetString(1), reader.Enum<LinkKind>(2)),
				("$id", id));
			return new TaskDetail(
				LoadTask(sql, id),
				Tasks(sql, "WHERE t.parent_id = $id ORDER BY t.number", ("$id", id)),
				links,
				Entries(sql, "WHERE e.task_id = $id ORDER BY e.id", ("$id", id)),
				Activity(sql, "WHERE a.task_id = $id ORDER BY a.seq", ("$id", id)));
		});

	public IReadOnlyList<TaskItem> ListTasks(string projectRef, TaskQuery query) =>
		Read(sql =>
		{
			var project = ResolveProject(sql, projectRef);
			var conditions = new List<string> { "t.project_id = $project" };
			var args = new List<(string, object?)> { ("$project", project.Id), ("$limit", query.Limit) };
			if (query.Statuses is { Count: > 0 } statuses)
			{
				var names = statuses.Select((status, i) => (Name: $"$status{i}", Status: status)).ToList();
				conditions.Add($"t.status IN ({string.Join(", ", names.Select(n => n.Name))})");
				args.AddRange(names.Select(n => (n.Name, (object?)n.Status)));
			}
			else if (!query.IncludeClosed)
				conditions.Add("t.status NOT IN ('Done', 'Dropped')");

			if (!string.IsNullOrWhiteSpace(query.Label))
			{
				conditions.Add("EXISTS (SELECT 1 FROM task_labels l WHERE l.task_id = t.id AND l.label = $label)");
				args.Add(("$label", query.Label.Trim()));
			}

			if (!string.IsNullOrWhiteSpace(query.ClaimedBy))
			{
				conditions.Add("t.claimed_by = $claimedBy");
				args.Add(("$claimedBy", query.ClaimedBy.Trim()));
			}

			if (!string.IsNullOrWhiteSpace(query.Parent))
			{
				conditions.Add("t.parent_id = $parent");
				args.Add(("$parent", ResolveTask(sql, query.Parent).Id));
			}

			if (query.Region is not null && ResolveRegionId(sql, project.Id, query.Region) is { } regionId)
			{
				conditions.Add("t.region_id = $region");
				args.Add(("$region", regionId));
			}
			else if (query.Region is not null)
				conditions.Add("t.region_id IS NULL");

			return Tasks(sql, $"WHERE {string.Join(" AND ", conditions)} ORDER BY t.priority DESC, t.number LIMIT $limit", [.. args]);
		});

	public IReadOnlyList<Entry> ListEntries(string projectRef, EntryQuery query) =>
		Read(sql =>
		{
			var project = ResolveProject(sql, projectRef);
			var conditions = new List<string> { "e.project_id = $project" };
			var args = new List<(string, object?)> { ("$project", project.Id), ("$limit", query.Limit) };
			if (query.Kinds is { Count: > 0 } kinds)
			{
				var names = kinds.Select((kind, i) => (Name: $"$kind{i}", Kind: kind)).ToList();
				conditions.Add($"e.kind IN ({string.Join(", ", names.Select(n => n.Name))})");
				args.AddRange(names.Select(n => (n.Name, (object?)n.Kind)));
			}

			if (!query.IncludeRetracted)
				conditions.Add("e.retracted_at IS NULL");
			return Entries(sql, $"WHERE {string.Join(" AND ", conditions)} ORDER BY e.id DESC LIMIT $limit", [.. args]);
		});

	public ProjectBrief Brief(string projectRef, int readyLimit = 10, int knowledgeLimit = 10, int doneLimit = 5) =>
		Read(sql =>
		{
			var project = ResolveProject(sql, projectRef);
			var p = ("$project", (object?)project.Id);
			var counts = sql.Query(
					"SELECT status, count(*) FROM tasks WHERE project_id = $project GROUP BY status",
					reader => (Status: reader.Enum<Status>(0), Count: reader.GetInt32(1)), p)
				.ToDictionary(row => row.Status, row => row.Count);
			var returned = Returned(sql, project.Id);
			var ready = Tasks(sql, "WHERE t.project_id = $project AND t.status = 'Ready' ORDER BY t.priority DESC, t.number LIMIT $limit", p, ("$limit", readyLimit + returned.Count))
				.Where(task => returned.All(item => item.Task.Ref != task.Ref))
				.Take(readyLimit)
				.ToList();
			return new ProjectBrief(
				project,
				counts,
				Tasks(sql, $"WHERE t.project_id = $project AND t.status IN ({OpenStatuses}) ORDER BY t.priority DESC, t.number", p),
				ready,
				Tasks(sql, "WHERE t.project_id = $project AND t.status = 'Done' ORDER BY t.updated_at DESC LIMIT $limit", p, ("$limit", doneLimit)),
				OpenQuestions(sql, project.Id),
				Entries(
					sql,
					"WHERE e.project_id = $project AND e.kind IN ('Finding', 'Decision') AND e.retracted_at IS NULL ORDER BY e.id DESC LIMIT $limit",
					p, ("$limit", knowledgeLimit)),
				returned,
				Regions(sql, project.Id));
		});

	public IReadOnlyList<SearchHit> Search(string text, string? projectRef = null, int limit = 20) =>
		Read(sql =>
		{
			var terms = SearchTerm().Matches(text).Select(match => $"\"{match.Value}\"*").ToList();
			if (terms.Count == 0)
				throw new TaskixException("Search needs at least one word.");
			var args = new (string, object?)[]
			{
				("$query", string.Join(" OR ", terms)),
				("$project", projectRef is null ? null : ResolveProject(sql, projectRef).Id),
				("$limit", limit)
			};
			var taskHits = sql.Query(
				"""
				SELECT t.id, bm25(tasks_fts), snippet(tasks_fts, -1, '**', '**', '…', 16)
				FROM tasks_fts JOIN tasks t ON t.id = tasks_fts.rowid
				WHERE tasks_fts MATCH $query AND ($project IS NULL OR t.project_id = $project)
				ORDER BY bm25(tasks_fts) LIMIT $limit
				""",
				reader => (Rank: reader.GetDouble(1), Hit: new SearchHit(null, null, reader.GetString(2)), Id: reader.GetInt64(0), IsTask: true),
				args);
			var entryHits = sql.Query(
				"""
				SELECT e.id, bm25(entries_fts), snippet(entries_fts, -1, '**', '**', '…', 16)
				FROM entries_fts JOIN entries e ON e.id = entries_fts.rowid
				WHERE entries_fts MATCH $query AND ($project IS NULL OR e.project_id = $project)
				ORDER BY bm25(entries_fts) LIMIT $limit
				""",
				reader => (Rank: reader.GetDouble(1), Hit: new SearchHit(null, null, reader.GetString(2)), Id: reader.GetInt64(0), IsTask: false),
				args);
			return taskHits.Concat(entryHits)
				.OrderBy(hit => hit.Rank)
				.Take(limit)
				.Select(hit => hit.IsTask ? hit.Hit with { Task = LoadTask(sql, hit.Id) } : hit.Hit with { Entry = LoadEntry(sql, hit.Id) })
				.ToList();
		});

	public IReadOnlyList<ActivityItem> History(string? projectRef, long? afterSeq = null, int limit = 50, long? beforeSeq = null) =>
		Read(sql =>
		{
			var project = ("$project", projectRef is null ? null : (object?)ResolveProject(sql, projectRef).Id);
			const string inProject = "($project IS NULL OR a.project_id = $project)";
			if (afterSeq is { } after)
				return Activity(sql, $"WHERE {inProject} AND a.seq > $after ORDER BY a.seq LIMIT $limit", project, ("$after", after), ("$limit", limit));
			var latest = Activity(
				sql,
				$"WHERE {inProject} AND ($before IS NULL OR a.seq < $before) ORDER BY a.seq DESC LIMIT $limit",
				project, ("$before", beforeSeq), ("$limit", limit));
			latest.Reverse();
			return latest;
		});

	public IReadOnlyList<Entry> ListOpenQuestions(string projectRef) => Read(sql => OpenQuestions(sql, ResolveProject(sql, projectRef).Id));

	public IReadOnlyDictionary<string, int> OpenQuestionCounts() =>
		Read(sql => sql.Query(
				$"SELECT p.key, count(*) FROM entries e JOIN projects p ON p.id = e.project_id WHERE {OpenQuestion} GROUP BY p.key",
				reader => (Key: reader.GetString(0), Count: reader.GetInt32(1)))
			.ToDictionary(row => row.Key, row => row.Count));

	public long LatestSeq() => Read(sql => sql.ScalarOrNull("SELECT max(seq) FROM activity") ?? 0);

	private T Read<T>(Func<Sql, T> action)
	{
		using var connection = database.Open();
		return action(new Sql(connection));
	}

	private static Project ResolveProject(Sql sql, string reference)
	{
		var projects = Projects(sql, "ORDER BY key");
		var match = Refs.LooksLikePath(reference)
			? projects
				.SelectMany(project => project.Paths.Select(root => (Project: project, Root: root)))
				.Where(candidate => Refs.IsWithin(Refs.NormalizePath(reference), candidate.Root))
				.OrderByDescending(candidate => candidate.Root.Length)
				.Select(candidate => candidate.Project)
				.FirstOrDefault()
			: projects.FirstOrDefault(project => project.Answers(reference.Trim()));
		if (match is not null)
			return match;

		var known = projects.Count == 0
			? "No projects exist yet."
			: "Known projects: " + string.Join("; ", projects.Select(project =>
				project.Paths.Count == 0 ? $"{project.Key} ({project.Name})" : $"{project.Key} ({project.Name}) at {string.Join(", ", project.Paths)}"));
		throw new TaskixException($"No project matches '{reference}'. {known}");
	}

	private static TaskKey ResolveTask(Sql sql, string reference)
	{
		var (key, number) = Refs.ParseTask(reference);
		return sql.Query(
			"""
			SELECT t.id, t.project_id FROM tasks t
			WHERE t.number = $number AND t.project_id IN (SELECT id FROM projects WHERE key = $key UNION SELECT project_id FROM project_aliases WHERE key = $key)
			""",
			reader => new TaskKey(reader.GetInt64(0), reader.GetInt64(1)),
			("$key", key), ("$number", number)).SingleOrDefault() ?? throw new TaskixException($"No task {Refs.Task(key, number)}.");
	}

	private static Project LoadProject(Sql sql, long id) => Projects(sql, "WHERE id = $id", ("$id", id)).Single();

	private static TaskItem LoadTask(Sql sql, long id) => Tasks(sql, "WHERE t.id = $id", ("$id", id)).Single();

	private static Entry LoadEntry(Sql sql, long id) => Entries(sql, "WHERE e.id = $id", ("$id", id)).Single();

	private static List<ReturnedTask> Returned(Sql sql, long projectId) =>
	[
		.. sql.Query(
				"""
				SELECT t.id, a.actor, a.at
				FROM tasks t
				JOIN activity a ON a.seq = (SELECT max(seq) FROM activity WHERE task_id = t.id AND kind = 'TaskChanged' AND field = 'status')
				WHERE t.project_id = $project AND t.status = 'Ready' AND a.old_value = 'review' AND a.new_value = 'ready'
				ORDER BY a.seq
				""",
				reader => (Id: reader.GetInt64(0), By: reader.GetString(1), At: reader.GetString(2)),
				("$project", projectId))
			.Select(row => new ReturnedTask(
				LoadTask(sql, row.Id),
				row.By,
				Timestamps.Parse(row.At),
				Entries(sql, "WHERE e.task_id = $id AND e.author = $by AND e.created_at = $at AND e.retracted_at IS NULL ORDER BY e.id DESC", ("$id", row.Id), ("$by", row.By), ("$at", row.At)).FirstOrDefault()))
	];

	private static List<Entry> OpenQuestions(Sql sql, long projectId) =>
		Entries(sql, $"WHERE e.project_id = $project AND {OpenQuestion} ORDER BY e.id", ("$project", projectId));

	private static List<Project> Projects(Sql sql, string clause, params (string, object?)[] args) =>
		sql.Query($"{ProjectSelect} {clause}", ReadProject, args);

	private static List<TaskItem> Tasks(Sql sql, string clause, params (string, object?)[] args) =>
		sql.Query($"{TaskSelect} {clause}", ReadTask, args);

	private static List<Entry> Entries(Sql sql, string clause, params (string, object?)[] args) =>
		sql.Query($"{EntrySelect} {clause}", ReadEntry, args);

	private static List<ActivityItem> Activity(Sql sql, string clause, params (string, object?)[] args) =>
		sql.Query($"{ActivitySelect} {clause}", ReadActivity, args);

	private static Project ReadProject(SqliteDataReader reader) =>
		new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.List(5), reader.Time(4), reader.List(6));

	private static TaskItem ReadTask(SqliteDataReader reader) =>
		new(
			reader.GetString(1),
			reader.GetInt64(2),
			reader.GetString(3),
			reader.GetString(4),
			reader.Enum<Status>(5),
			(Priority)reader.GetInt32(6),
			reader.NullableString(7),
			reader.List(8),
			reader.NullableString(9),
			reader.NullableTime(10),
			reader.Time(11),
			reader.Time(12),
			reader.GetString(13),
			reader.GetString(14),
			reader.GetString(15),
			reader.NullableString(16));

	private static Entry ReadEntry(SqliteDataReader reader) =>
		new(
			reader.GetInt64(0),
			reader.GetString(1),
			reader.NullableString(2),
			reader.Enum<EntryKind>(3),
			reader.GetString(4),
			reader.GetString(5),
			reader.Time(6),
			reader.NullableInt64(7),
			reader.NullableTime(8),
			reader.NullableString(9));

	private static ActivityItem ReadActivity(SqliteDataReader reader) =>
		new(
			reader.GetInt64(0),
			reader.GetString(1),
			reader.NullableString(2),
			reader.NullableInt64(3),
			reader.GetString(4),
			reader.Time(5),
			reader.Enum<ActivityKind>(6),
			reader.NullableString(7),
			reader.NullableString(8),
			reader.NullableString(9));

	[GeneratedRegex(@"[\p{L}\p{N}_]+")]
	private static partial Regex SearchTerm();

	private sealed record TaskKey(long Id, long ProjectId);
}
