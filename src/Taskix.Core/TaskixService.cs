namespace Taskix.Core;

public sealed partial class TaskixService(Database database, TimeProvider? clock = null)
{
	private readonly TimeProvider _clock = clock ?? TimeProvider.System;

	public Project CreateProject(string actor, string key, string name, string description = "", IEnumerable<string>? paths = null) =>
		Write(actor, scope =>
		{
			var projectKey = Refs.ProjectKey(key);
			var projectName = Required(name, "Project name");
			EnsureKeyFree(scope.Sql, projectKey, null);
			var id = scope.Sql.Scalar(
				"INSERT INTO projects (key, name, description, created_at) VALUES ($key, $name, $description, $now) RETURNING id",
				("$key", projectKey), ("$name", projectName), ("$description", description.Trim()), ("$now", scope.Now));
			scope.Log(id, null, null, ActivityKind.ProjectCreated, newValue: projectName);
			foreach (var path in paths ?? [])
				AddPath(scope, id, path);
			return LoadProject(scope.Sql, id);
		});

	public Project UpdateProject(
		string actor,
		string projectRef,
		string? name = null,
		string? description = null,
		IEnumerable<string>? addPaths = null,
		IEnumerable<string>? removePaths = null,
		string? key = null) =>
		Write(actor, scope =>
		{
			var project = ResolveProject(scope.Sql, projectRef);
			if (key is not null && Refs.ProjectKey(key) is var newKey && newKey != project.Key)
				ChangeKey(scope, project, newKey);
			if (name is not null && Required(name, "Project name") is var newName && newName != project.Name)
			{
				scope.Sql.Execute("UPDATE projects SET name = $name WHERE id = $id", ("$name", newName), ("$id", project.Id));
				scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "name", project.Name, newName);
			}

			if (description is not null && description.Trim() is var newDescription && newDescription != project.Description)
			{
				scope.Sql.Execute("UPDATE projects SET description = $description WHERE id = $id", ("$description", newDescription), ("$id", project.Id));
				scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "description", project.Description, newDescription);
			}

			foreach (var path in addPaths ?? [])
				AddPath(scope, project.Id, path);
			foreach (var path in removePaths ?? [])
			{
				var normalized = Refs.NormalizePath(path);
				if (scope.Sql.Execute("DELETE FROM project_paths WHERE path = $path AND project_id = $id", ("$path", normalized), ("$id", project.Id)) == 0)
					throw new TaskixException($"{normalized} is not a folder of {project.Key}.");
				scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "path", oldValue: normalized);
			}

			return LoadProject(scope.Sql, project.Id);
		});

	public TaskItem CreateTask(
		string actor,
		string projectRef,
		string title,
		string description = "",
		Status status = Status.Backlog,
		Priority priority = Priority.Normal,
		string? parent = null,
		IEnumerable<string>? labels = null,
		string design = "",
		string? region = null) =>
		Write(actor, scope =>
		{
			var project = ResolveProject(scope.Sql, projectRef);
			var taskTitle = Required(title, "Title");
			long? parentId = string.IsNullOrWhiteSpace(parent) ? null : ResolveParent(scope.Sql, parent, project.Id, null);
			var regionId = region is null
				? parentId is { } parentKey ? scope.Sql.ScalarOrNull("SELECT region_id FROM tasks WHERE id = $id", ("$id", parentKey)) : null
				: ResolveRegionId(scope.Sql, project.Id, region);
			var number = scope.Sql.Scalar("UPDATE projects SET next_number = next_number + 1 WHERE id = $id RETURNING next_number - 1", ("$id", project.Id));
			var id = scope.Sql.Scalar(
				"""
				INSERT INTO tasks (project_id, number, title, description, design, status, priority, parent_id, region_id, created_at, updated_at)
				VALUES ($project, $number, $title, $description, $design, $status, $priority, $parent, $region, $now, $now)
				RETURNING id
				""",
				("$project", project.Id), ("$number", number), ("$title", taskTitle), ("$description", description.Trim()), ("$design", design.Trim()),
				("$status", status), ("$priority", (int)priority), ("$parent", parentId), ("$region", regionId), ("$now", scope.Now));
			SetLabels(scope.Sql, id, NormalizeLabels(labels ?? []));
			scope.Log(project.Id, id, null, ActivityKind.TaskCreated, newValue: taskTitle);
			return LoadTask(scope.Sql, id);
		});

	public TaskItem UpdateTask(string actor, string taskRef, TaskChanges changes) =>
		Write(actor, scope => Apply(scope, ResolveTask(scope.Sql, taskRef), changes));

	public TaskItem SubmitForReview(string actor, string taskRef, string summary, string? session = null) =>
		Write(actor, scope =>
		{
			var text = Required(summary, "Summary");
			var key = ResolveTask(scope.Sql, taskRef);
			if (LoadTask(scope.Sql, key.Id) is { IsClosed: true } closed)
				throw new TaskixException($"{closed.Ref} is {EnumText.Name(closed.Status)}; reopen it before submitting it for review.");
			return Apply(scope, key, new TaskChanges { Summary = text, Status = Status.Review, Session = session });
		});

	public TaskItem SendBack(string actor, string taskRef, string comment) =>
		Write(actor, scope =>
		{
			var text = Required(comment, "Comment");
			var key = ResolveTask(scope.Sql, taskRef);
			var entry = scope.Sql.Scalar(
				"""
				INSERT INTO entries (project_id, task_id, kind, body, author, created_at)
				VALUES ($project, $task, $kind, $body, $author, $now)
				RETURNING id
				""",
				("$project", key.ProjectId), ("$task", key.Id), ("$kind", EntryKind.Note), ("$body", text), ("$author", scope.Actor), ("$now", scope.Now));
			scope.Log(key.ProjectId, key.Id, entry, ActivityKind.EntryAdded, newValue: EnumText.Name(EntryKind.Note));
			return Apply(scope, key, new TaskChanges { Status = Status.Ready });
		});

	private static TaskItem Apply(WriteScope scope, TaskKey key, TaskChanges changes)
	{
		var task = LoadTask(scope.Sql, key.Id);
		var changed = false;

		void Set(string field, object? value, string? oldText, string? newText, string? column = null)
		{
			scope.Sql.Execute($"UPDATE tasks SET {column ?? field} = $value WHERE id = $id", ("$value", value), ("$id", key.Id));
			scope.Log(key.ProjectId, key.Id, null, ActivityKind.TaskChanged, field, oldText, newText);
			changed = true;
		}

		if (changes.Title is not null && Required(changes.Title, "Title") is var title && title != task.Title)
			Set("title", title, task.Title, title);
		if (changes.Description is not null && changes.Description.Trim() is var description && description != task.Description)
			Set("description", description, task.Description, description);
		if (changes.Design is not null && changes.Design.Trim() is var design && design != task.Design)
			Set("design", design, task.Design, design);
		if (changes.Summary is not null && changes.Summary.Trim() is var summary && summary != task.Summary)
			Set("summary", summary, task.Summary, summary);
		if (changes.Session is not null && SessionLink(changes.Session) is var session && session != task.Session)
			Set("session", session, task.Session, session);
		if (changes.Status is { } status && status != task.Status)
			Set("status", status, EnumText.Name(task.Status), EnumText.Name(status));
		if (changes.Priority is { } priority && priority != task.Priority)
			Set("priority", (int)priority, EnumText.Name(task.Priority), EnumText.Name(priority));
		if (changes.Parent is not null)
		{
			long? parentId = string.IsNullOrWhiteSpace(changes.Parent) ? null : ResolveParent(scope.Sql, changes.Parent, key.ProjectId, key.Id);
			var parentRef = parentId is { } id ? LoadTask(scope.Sql, id).Ref : null;
			if (parentRef != task.ParentRef)
				Set("parent", parentId, task.ParentRef, parentRef, "parent_id");
		}

		if (changes.Region is not null)
		{
			var regionId = ResolveRegionId(scope.Sql, key.ProjectId, changes.Region);
			var regionName = regionId is { } id ? LoadRegion(scope.Sql, id).Name : null;
			if (regionName != task.Region)
				Set("region", regionId, task.Region, regionName, "region_id");
		}

		if (changes.Labels is not null)
		{
			var labels = NormalizeLabels(changes.Labels);
			if (!labels.SequenceEqual(task.Labels, StringComparer.OrdinalIgnoreCase))
			{
				SetLabels(scope.Sql, key.Id, labels);
				scope.Log(key.ProjectId, key.Id, null, ActivityKind.TaskChanged, "labels", string.Join(", ", task.Labels), string.Join(", ", labels));
				changed = true;
			}
		}

		if (changes.Status is Status.Review or Status.Done or Status.Dropped && task.ClaimedBy is { } holder)
		{
			scope.Sql.Execute("UPDATE tasks SET claimed_by = NULL, claimed_at = NULL WHERE id = $id", ("$id", key.Id));
			scope.Log(key.ProjectId, key.Id, null, ActivityKind.Released, oldValue: holder);
		}

		if (changed)
			Touch(scope, key.Id);
		return LoadTask(scope.Sql, key.Id);
	}

	public TaskItem Claim(string actor, string taskRef, bool force = false, string? session = null) =>
		Write(actor, scope =>
		{
			var key = ResolveTask(scope.Sql, taskRef);
			var task = LoadTask(scope.Sql, key.Id);
			if (task.IsClosed)
				throw new TaskixException($"{task.Ref} is {EnumText.Name(task.Status)}; reopen it before claiming it.");
			if (task.ClaimedBy != scope.Actor)
				TakeClaim(scope, key, task, force);
			return Apply(scope, key, new TaskChanges { Session = session });
		});

	private static void TakeClaim(WriteScope scope, TaskKey key, TaskItem task, bool force)
	{
		if (task.ClaimedBy is { } holder && !force)
			throw new TaskixException($"{task.Ref} is claimed by {holder} since {Timestamps.Display(task.ClaimedAt!.Value)}. Claim it with force to take it over.");

		scope.Sql.Execute("UPDATE tasks SET claimed_by = $actor, claimed_at = $now WHERE id = $id", ("$actor", scope.Actor), ("$now", scope.Now), ("$id", key.Id));
		scope.Log(key.ProjectId, key.Id, null, ActivityKind.Claimed, oldValue: task.ClaimedBy, newValue: scope.Actor);
		if (task.Status is Status.Backlog or Status.Ready)
		{
			scope.Sql.Execute("UPDATE tasks SET status = $status WHERE id = $id", ("$status", Status.InProgress), ("$id", key.Id));
			scope.Log(key.ProjectId, key.Id, null, ActivityKind.TaskChanged, "status", EnumText.Name(task.Status), EnumText.Name(Status.InProgress));
		}

		Touch(scope, key.Id);
	}

	public TaskItem Release(string actor, string taskRef) =>
		Write(actor, scope =>
		{
			var key = ResolveTask(scope.Sql, taskRef);
			var task = LoadTask(scope.Sql, key.Id);
			if (task.ClaimedBy is not { } holder)
				return task;
			scope.Sql.Execute("UPDATE tasks SET claimed_by = NULL, claimed_at = NULL WHERE id = $id", ("$id", key.Id));
			scope.Log(key.ProjectId, key.Id, null, ActivityKind.Released, oldValue: holder);
			Touch(scope, key.Id);
			return LoadTask(scope.Sql, key.Id);
		});

	public Entry AddEntry(string actor, EntryKind kind, string body, string? taskRef = null, string? projectRef = null, long? replyTo = null) =>
		Write(actor, scope =>
		{
			var text = Required(body, "Entry body");
			var parent = replyTo is { } parentId ? LoadEntryOwner(scope.Sql, parentId) : null;
			EntryOwner owner;
			if (!string.IsNullOrWhiteSpace(taskRef))
			{
				var key = ResolveTask(scope.Sql, taskRef);
				owner = new EntryOwner(key.ProjectId, key.Id, null);
			}
			else if (!string.IsNullOrWhiteSpace(projectRef))
				owner = new EntryOwner(ResolveProject(scope.Sql, projectRef).Id, null, null);
			else
				owner = parent ?? throw new TaskixException("An entry needs a task or a project.");

			if (parent is not null && parent.ProjectId != owner.ProjectId)
				throw new TaskixException($"A reply must be in the same project as {Refs.Entry(replyTo!.Value)}.");

			var id = scope.Sql.Scalar(
				"""
				INSERT INTO entries (project_id, task_id, kind, body, author, created_at, reply_to)
				VALUES ($project, $task, $kind, $body, $author, $now, $reply)
				RETURNING id
				""",
				("$project", owner.ProjectId), ("$task", owner.TaskId), ("$kind", kind), ("$body", text),
				("$author", scope.Actor), ("$now", scope.Now), ("$reply", replyTo));
			scope.Log(owner.ProjectId, owner.TaskId, id, ActivityKind.EntryAdded, newValue: EnumText.Name(kind));
			return LoadEntry(scope.Sql, id);
		});

	public Entry RetractEntry(string actor, long entryId, string reason) =>
		Write(actor, scope =>
		{
			var why = Required(reason, "Reason");
			var owner = LoadEntryOwner(scope.Sql, entryId);
			if (owner.RetractedAt is not null)
				throw new TaskixException($"{Refs.Entry(entryId)} is already retracted.");
			scope.Sql.Execute(
				"UPDATE entries SET retracted_at = $now, retracted_reason = $reason WHERE id = $id",
				("$now", scope.Now), ("$reason", why), ("$id", entryId));
			scope.Log(owner.ProjectId, owner.TaskId, entryId, ActivityKind.EntryRetracted, newValue: why);
			return LoadEntry(scope.Sql, entryId);
		});

	public TaskLink Link(string actor, string fromRef, string toRef, LinkKind kind) =>
		Write(actor, scope =>
		{
			var (from, to) = ResolveLinkEnds(scope.Sql, fromRef, toRef);
			var link = new TaskLink(LoadTask(scope.Sql, from.Id).Ref, LoadTask(scope.Sql, to.Id).Ref, kind);
			var inserted = scope.Sql.Execute(
				"INSERT OR IGNORE INTO task_links (from_id, to_id, kind) VALUES ($from, $to, $kind)",
				("$from", from.Id), ("$to", to.Id), ("$kind", kind));
			if (inserted > 0)
				scope.Log(from.ProjectId, from.Id, null, ActivityKind.Linked, EnumText.Name(kind), newValue: link.ToRef);
			return link;
		});

	public TaskLink Unlink(string actor, string fromRef, string toRef, LinkKind kind) =>
		Write(actor, scope =>
		{
			var (from, to) = ResolveLinkEnds(scope.Sql, fromRef, toRef);
			var link = new TaskLink(LoadTask(scope.Sql, from.Id).Ref, LoadTask(scope.Sql, to.Id).Ref, kind);
			var deleted = scope.Sql.Execute(
				"DELETE FROM task_links WHERE from_id = $from AND to_id = $to AND kind = $kind",
				("$from", from.Id), ("$to", to.Id), ("$kind", kind));
			if (deleted == 0)
				throw new TaskixException($"{link.FromRef} has no {EnumText.Name(kind)} link to {link.ToRef}.");
			scope.Log(from.ProjectId, from.Id, null, ActivityKind.Unlinked, EnumText.Name(kind), oldValue: link.ToRef);
			return link;
		});

	private T Write<T>(string actor, Func<WriteScope, T> action)
	{
		var author = Required(actor, "Actor");
		using var connection = database.Open();
		using var transaction = connection.BeginTransaction();
		var result = action(new WriteScope(new Sql(connection, transaction), author, _clock.GetUtcNow()));
		transaction.Commit();
		return result;
	}

	private static void ChangeKey(WriteScope scope, Project project, string newKey)
	{
		EnsureKeyFree(scope.Sql, newKey, project.Id);
		scope.Sql.Execute("DELETE FROM project_aliases WHERE key = $key", ("$key", newKey));
		scope.Sql.Execute("INSERT INTO project_aliases (key, project_id) VALUES ($key, $id)", ("$key", project.Key), ("$id", project.Id));
		scope.Sql.Execute("UPDATE projects SET key = $key WHERE id = $id", ("$key", newKey), ("$id", project.Id));
		scope.Log(project.Id, null, null, ActivityKind.ProjectChanged, "key", project.Key, newKey);
	}

	private static void EnsureKeyFree(Sql sql, string key, long? projectId)
	{
		var owner = sql.ScalarOrNull("SELECT id FROM projects WHERE key = $key UNION SELECT project_id FROM project_aliases WHERE key = $key", ("$key", key));
		if (owner is null || owner == projectId)
			return;
		var holder = LoadProject(sql, owner.Value).Key;
		throw new TaskixException(holder == key ? $"Project {key} already exists." : $"{key} is a former key of project {holder}.");
	}

	private static void AddPath(WriteScope scope, long projectId, string path)
	{
		var normalized = Refs.NormalizePath(path);
		var owner = scope.Sql.ScalarOrNull("SELECT project_id FROM project_paths WHERE path = $path", ("$path", normalized));
		if (owner == projectId)
			return;
		if (owner is not null)
			throw new TaskixException($"{normalized} already belongs to project {LoadProject(scope.Sql, owner.Value).Key}.");
		scope.Sql.Execute("INSERT INTO project_paths (path, project_id) VALUES ($path, $id)", ("$path", normalized), ("$id", projectId));
		scope.Log(projectId, null, null, ActivityKind.ProjectChanged, "path", null, normalized);
	}

	private static long ResolveParent(Sql sql, string parentRef, long projectId, long? taskId)
	{
		var parent = ResolveTask(sql, parentRef);
		if (parent.ProjectId != projectId)
			throw new TaskixException("A parent task must be in the same project.");
		for (long? cursor = parent.Id; cursor is { } current; cursor = sql.ScalarOrNull("SELECT parent_id FROM tasks WHERE id = $id", ("$id", current)))
		{
			if (current == taskId)
				throw new TaskixException($"{parentRef.Trim().ToUpperInvariant()} cannot be the parent: it would make a task its own ancestor.");
		}

		return parent.Id;
	}

	private static (TaskKey From, TaskKey To) ResolveLinkEnds(Sql sql, string fromRef, string toRef)
	{
		var from = ResolveTask(sql, fromRef);
		var to = ResolveTask(sql, toRef);
		if (from.Id == to.Id)
			throw new TaskixException("A task cannot link to itself.");
		return (from, to);
	}

	private static EntryOwner LoadEntryOwner(Sql sql, long entryId) =>
		sql.Query(
			"SELECT project_id, task_id, retracted_at FROM entries WHERE id = $id",
			reader => new EntryOwner(reader.GetInt64(0), reader.NullableInt64(1), reader.NullableString(2)),
			("$id", entryId)).SingleOrDefault() ?? throw new TaskixException($"No entry {Refs.Entry(entryId)}.");

	private static List<string> NormalizeLabels(IEnumerable<string> labels) =>
	[
		.. labels.Select(label => label.Trim().ToLowerInvariant())
			.Where(label => label.Length > 0)
			.Distinct()
			.Order(StringComparer.OrdinalIgnoreCase)
	];

	private static void SetLabels(Sql sql, long taskId, IEnumerable<string> labels)
	{
		sql.Execute("DELETE FROM task_labels WHERE task_id = $id", ("$id", taskId));
		foreach (var label in labels)
			sql.Execute("INSERT INTO task_labels (task_id, label) VALUES ($id, $label)", ("$id", taskId), ("$label", label));
	}

	private static void Touch(WriteScope scope, long taskId) =>
		scope.Sql.Execute("UPDATE tasks SET updated_at = $now WHERE id = $id", ("$now", scope.Now), ("$id", taskId));

	private static string SessionLink(string link)
	{
		var trimmed = link.Trim();
		if (trimmed.Length > 0 && !Uri.TryCreate(trimmed, UriKind.Absolute, out _))
			throw new TaskixException($"'{link}' is not a link to a session.");
		return trimmed;
	}

	private static string Required(string text, string what) =>
		text.Trim() is { Length: > 0 } trimmed ? trimmed : throw new TaskixException($"{what} cannot be empty.");

	private sealed record EntryOwner(long ProjectId, long? TaskId, string? RetractedAt);

	private sealed record WriteScope(Sql Sql, string Actor, DateTimeOffset Now)
	{
		public void Log(long projectId, long? taskId, long? entryId, ActivityKind kind, string? field = null, string? oldValue = null, string? newValue = null) =>
			Sql.Execute(
				"""
				INSERT INTO activity (project_id, task_id, entry_id, actor, at, kind, field, old_value, new_value)
				VALUES ($project, $task, $entry, $actor, $at, $kind, $field, $old, $new)
				""",
				("$project", projectId), ("$task", taskId), ("$entry", entryId), ("$actor", Actor), ("$at", Now),
				("$kind", kind), ("$field", field), ("$old", oldValue), ("$new", newValue));
	}
}
