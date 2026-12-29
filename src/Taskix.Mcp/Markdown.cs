using System.Text;
using Taskix.Core;

namespace Taskix.Mcp;

internal static class Markdown
{
	private const int ExcerptLength = 280;

	public static string Projects(IReadOnlyList<Project> projects)
	{
		if (projects.Count == 0)
			return "No projects yet.";
		var builder = new StringBuilder();
		foreach (var project in projects)
		{
			builder.Append($"- **{project.Key}** {project.Name}");
			if (project.Paths.Count > 0)
				builder.Append($" · {string.Join(", ", project.Paths)}");
			builder.AppendLine();
		}

		return builder.ToString();
	}

	public static string Project(Project project)
	{
		var builder = new StringBuilder($"# {project.Key} · {project.Name}\n");
		builder.AppendLine($"Created {Timestamps.Display(project.CreatedAt)}");
		if (project.Paths.Count > 0)
			builder.AppendLine($"Folders: {string.Join(", ", project.Paths)}");
		if (project.Aliases.Count > 0)
			builder.AppendLine($"Formerly: {string.Join(", ", project.Aliases)}");
		if (project.Description.Length > 0)
			builder.AppendLine().AppendLine(project.Description);
		return builder.ToString();
	}

	public static string Brief(ProjectBrief brief, string actor)
	{
		var builder = new StringBuilder(Project(brief.Project));
		builder.AppendLine()
			.AppendLine($"You are `{actor}`.")
			.AppendLine("Tasks: " + string.Join(" · ", Enum.GetValues<Status>().Select(status =>
				$"{EnumText.Name(status)} {brief.Counts.GetValueOrDefault(status)}")));
		Section(builder, "Regions", brief.Regions.Select(RegionLine));
		Section(builder, "Sent back", brief.Returned.Select(ReturnedLine));
		Section(builder, "Active", ByRegion(brief.Active, brief.Regions).Select(TaskLine));
		var readyTotal = brief.Counts.GetValueOrDefault(Status.Ready);
		Section(builder, readyTotal > brief.Ready.Count ? $"Ready (top {brief.Ready.Count} of {readyTotal})" : "Ready", ByRegion(brief.Ready, brief.Regions).Select(TaskLine));
		Section(builder, "Open questions", brief.OpenQuestions.Select(EntryLine));
		Section(builder, "Recent findings and decisions", brief.RecentKnowledge.Select(EntryLine));
		Section(builder, "Recently done", brief.RecentlyDone.Select(TaskLine));
		return builder.ToString();
	}

	public static string Tasks(IReadOnlyList<TaskItem> tasks, int limit)
	{
		if (tasks.Count == 0)
			return "No matching tasks.";
		var builder = new StringBuilder();
		foreach (var task in tasks)
			builder.AppendLine(TaskLine(task));
		if (tasks.Count >= limit)
			builder.AppendLine($"(Showing the first {limit}; raise the limit or narrow the filter for more.)");
		return builder.ToString();
	}

	public static string TaskSummary(TaskItem task) => TaskLine(task)[2..];

	public static string RegionSummary(Region region) => RegionLine(region)[2..];

	public static string TaskDetail(TaskDetail detail)
	{
		var task = detail.Task;
		var builder = new StringBuilder($"# {task.Ref} · {task.Title}\n");
		var facts = new List<string> { $"status: {EnumText.Name(task.Status)}", $"priority: {EnumText.Name(task.Priority)}" };
		if (task.Region is not null)
			facts.Add($"region: {task.Region}");
		if (task.ParentRef is not null)
			facts.Add($"parent: {task.ParentRef}");
		if (task.Labels.Count > 0)
			facts.Add($"labels: {string.Join(", ", task.Labels)}");
		if (task.ClaimedBy is not null)
			facts.Add($"claimed by {task.ClaimedBy} since {Timestamps.Display(task.ClaimedAt!.Value)}");
		if (task.Session.Length > 0)
			facts.Add($"session: {task.Session}");
		facts.Add($"created {Timestamps.Display(task.CreatedAt)}");
		facts.Add($"updated {Timestamps.Display(task.UpdatedAt)}");
		builder.AppendLine(string.Join(" · ", facts));
		if (task.Summary.Length > 0)
			builder.AppendLine().AppendLine("## Summary").AppendLine(task.Summary);
		if (task.Design.Length > 0)
			builder.AppendLine().AppendLine("## Design").AppendLine(task.Design);
		if (task.Description.Length > 0)
			builder.AppendLine().AppendLine("## Description").AppendLine(task.Description);
		Section(builder, "Subtasks", detail.Subtasks.Select(TaskLine));
		Section(builder, "Links", detail.Links.Select(link => "- " + LinkFrom(link, task.Ref)));

		var timeline = detail.Entries.Select(entry => (At: entry.CreatedAt, Order: 0L, Text: EntryBlock(entry)))
			.Concat(detail.History
				.Where(activity => activity.Kind != ActivityKind.EntryAdded)
				.Select(activity => (activity.At, Order: activity.Seq, Text: $"- {Timestamps.Display(activity.At)} {activity.Actor} {ActivityText.Describe(activity, withinTask: true)}")))
			.OrderBy(item => item.At)
			.ThenBy(item => item.Order)
			.Select(item => item.Text);
		Section(builder, "Timeline", timeline);
		return builder.ToString();
	}

	public static string Entry(Entry entry) => EntryBlock(entry);

	public static string Entries(IReadOnlyList<Entry> entries) =>
		entries.Count == 0 ? "No matching entries." : string.Join("\n", entries.Select(EntryBlock));

	public static string Search(IReadOnlyList<SearchHit> hits)
	{
		if (hits.Count == 0)
			return "Nothing found.";
		var builder = new StringBuilder();
		foreach (var hit in hits)
		{
			if (hit.Task is { } task)
				builder.AppendLine($"- **{task.Ref}** {task.Title} · {EnumText.Name(task.Status)}: {OneLine(hit.Snippet)}");
			else if (hit.Entry is { } entry)
				builder.AppendLine($"- **{entry.Ref}** {EnumText.Name(entry.Kind)} on {entry.TaskRef ?? entry.ProjectKey}{(entry.IsRetracted ? " (retracted)" : "")}: {OneLine(hit.Snippet)}");
		}

		return builder.ToString();
	}

	public static string History(IReadOnlyList<ActivityItem> activity)
	{
		if (activity.Count == 0)
			return "No changes.";
		var builder = new StringBuilder();
		foreach (var item in activity)
			builder.AppendLine($"- #{item.Seq} {Timestamps.Display(item.At)} {item.Actor} {ActivityText.Describe(item)}");
		return builder.ToString();
	}

	public static string Link(TaskLink link) => $"{link.FromRef} {EnumText.Name(link.Kind)} {link.ToRef}";

	private static string LinkFrom(TaskLink link, string taskRef)
	{
		if (link.FromRef == taskRef)
			return $"{EnumText.Name(link.Kind)} {link.ToRef}";
		var inverse = link.Kind switch
		{
			LinkKind.Blocks => "blocked_by",
			LinkKind.Duplicates => "duplicated_by",
			_ => EnumText.Name(link.Kind)
		};
		return $"{inverse} {link.FromRef}";
	}

	private static void Section(StringBuilder builder, string title, IEnumerable<string> lines)
	{
		var items = lines.ToList();
		if (items.Count == 0)
			return;
		builder.AppendLine().AppendLine($"## {title}");
		foreach (var item in items)
			builder.AppendLine(item);
	}

	private static string TaskLine(TaskItem task)
	{
		var builder = new StringBuilder($"- **{task.Ref}** {task.Title} · {EnumText.Name(task.Status)}");
		if (task.Priority != Priority.Normal)
			builder.Append($" · {EnumText.Name(task.Priority)}");
		if (task.Region is not null)
			builder.Append($" · region {task.Region}");
		if (task.ClaimedBy is not null)
			builder.Append($" · claimed by {task.ClaimedBy}");
		if (task.ParentRef is not null)
			builder.Append($" · parent {task.ParentRef}");
		if (task.Labels.Count > 0)
			builder.Append($" · [{string.Join(", ", task.Labels)}]");
		return builder.ToString();
	}

	private static string RegionLine(Region region) =>
		region.Description.Length == 0 ? $"- **{region.Name}**" : $"- **{region.Name}**: {region.Description.ReplaceLineEndings(" ")}";

	private static IEnumerable<TaskItem> ByRegion(IEnumerable<TaskItem> tasks, IReadOnlyList<Region> regions)
	{
		var order = regions.Select((region, index) => (region.Name, Order: index + 1)).ToDictionary(item => item.Name, item => item.Order);
		return tasks.OrderBy(task => task.Region is null ? 0 : order.GetValueOrDefault(task.Region));
	}

	private static string ReturnedLine(ReturnedTask returned)
	{
		var line = $"{TaskLine(returned.Task)} · sent back by {returned.By}, {Timestamps.Display(returned.At)}";
		if (returned.Comment is not { } comment)
			return line;
		var quote = string.Join('\n', comment.Body.ReplaceLineEndings("\n").Split('\n').Select(text => $"  > {text}"));
		return $"{line}\n{quote}";
	}

	private static string EntryLine(Entry entry) =>
		$"- **{entry.Ref}** {EnumText.Name(entry.Kind)} on {entry.TaskRef ?? "project"} by {entry.Author}, {Timestamps.Display(entry.CreatedAt)}: {Excerpt(entry.Body)}";

	private static string EntryBlock(Entry entry)
	{
		var builder = new StringBuilder($"### {entry.Ref} · {EnumText.Name(entry.Kind)} on {entry.TaskRef ?? "project"} · {entry.Author} · {Timestamps.Display(entry.CreatedAt)}");
		if (entry.ReplyTo is { } replyTo)
			builder.Append($" · reply to {Refs.Entry(replyTo)}");
		builder.AppendLine();
		if (entry.RetractedAt is { } retractedAt)
			builder.AppendLine($"**Retracted {Timestamps.Display(retractedAt)}:** {entry.RetractedReason}");
		builder.AppendLine(entry.Body);
		return builder.ToString();
	}

	private static string Excerpt(string text)
	{
		var line = OneLine(text);
		return line.Length <= ExcerptLength ? line : line[..ExcerptLength].TrimEnd() + "…";
	}

	private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
