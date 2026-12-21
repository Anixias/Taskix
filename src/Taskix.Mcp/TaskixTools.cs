using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Taskix.Core;

namespace Taskix.Mcp;

[McpServerToolType]
public sealed class TaskixTools(TaskixService taskix)
{
	private const string ProjectParameter = "Project key (like TSK) or a folder inside one of the project's registered paths.";
	private const string TaskParameter = "Task reference like TSK-12.";

	[McpServerTool(Name = "list_projects", ReadOnly = true)]
	[Description("Lists every project with its key and registered folders.")]
	public string ListProjects() => Run(() => Markdown.Projects(taskix.ListProjects()));

	[McpServerTool(Name = "create_project")]
	[Description("Creates a project board. Ask the user before creating one.")]
	public string CreateProject(
		McpServer server,
		[Description("Short unique key, 2 to 10 letters or digits, like TSK. Task references are KEY-number.")] string key,
		[Description("Display name.")] string name,
		[Description("What the project is, in a few sentences of Markdown.")] string description = "",
		[Description("Absolute folders that belong to the project, usually the repository root.")] string[]? paths = null) =>
		Run(() => Markdown.Project(taskix.CreateProject(Actors.Of(server), key, name, description, paths)));

	[McpServerTool(Name = "update_project")]
	[Description("Renames a project, replaces its description, or adds and removes its folders.")]
	public string UpdateProject(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description("New display name.")] string? name = null,
		[Description("New description, replacing the old one.")] string? description = null,
		[Description("Absolute folders to add.")] string[]? addPaths = null,
		[Description("Folders to remove.")] string[]? removePaths = null) =>
		Run(() => Markdown.Project(taskix.UpdateProject(Actors.Of(server), project, name, description, addPaths, removePaths)));

	[McpServerTool(Name = "brief", ReadOnly = true)]
	[Description("Summary of a project to start work from: active and ready tasks with their claims, open questions, recent findings and decisions, recently finished tasks.")]
	public string Brief(McpServer server, [Description(ProjectParameter)] string project) =>
		Run(() => Markdown.Brief(taskix.Brief(project), Actors.Of(server)));

	[McpServerTool(Name = "list_tasks", ReadOnly = true)]
	[Description("Lists tasks of a project, highest priority first. Without statuses, lists every task that is not done or dropped.")]
	public string ListTasks(
		[Description(ProjectParameter)] string project,
		[Description("Only these statuses: backlog, ready, in_progress, blocked, review, done, dropped.")] string[]? statuses = null,
		[Description("Include done and dropped tasks when no statuses are given.")] bool includeClosed = false,
		[Description("Only tasks with this label.")] string? label = null,
		[Description("Only tasks claimed by this agent.")] string? claimedBy = null,
		[Description("Only subtasks of this task, like TSK-3.")] string? parent = null,
		[Description("Maximum number of tasks.")] int limit = 100) =>
		Run(() => Markdown.Tasks(taskix.ListTasks(project, new TaskQuery
		{
			Statuses = statuses?.Select(EnumText.Parse<Status>).ToList(),
			IncludeClosed = includeClosed,
			Label = label,
			ClaimedBy = claimedBy,
			Parent = parent,
			Limit = limit
		}), limit));

	[McpServerTool(Name = "list_entries", ReadOnly = true)]
	[Description("Lists a project's entries in full, newest first: the project's knowledge base of findings, decisions, questions and notes, from tasks and the project itself.")]
	public string ListEntries(
		[Description(ProjectParameter)] string project,
		[Description("Only these kinds: note, finding, decision, question.")] string[]? kinds = null,
		[Description("Include retracted entries.")] bool includeRetracted = false,
		[Description("Maximum number of entries.")] int limit = 50) =>
		Run(() => Markdown.Entries(taskix.ListEntries(project, new EntryQuery
		{
			Kinds = kinds?.Select(EnumText.Parse<EntryKind>).ToList(),
			IncludeRetracted = includeRetracted,
			Limit = limit
		})));

	[McpServerTool(Name = "search", ReadOnly = true)]
	[Description("Full-text search over task titles, descriptions and entries. Matches any of the words, best matches first.")]
	public string Search(
		[Description("Words to look for.")] string query,
		[Description("Limit to one project. Omit to search every project.")] string? project = null,
		[Description("Maximum number of results.")] int limit = 20) =>
		Run(() => Markdown.Search(taskix.Search(query, project, limit)));

	[McpServerTool(Name = "get_task", ReadOnly = true)]
	[Description("Full task: description, subtasks, links, and a timeline of its entries and every change made to it.")]
	public string GetTask([Description(TaskParameter)] string task) => Run(() => Markdown.TaskDetail(taskix.GetTask(task)));

	[McpServerTool(Name = "create_task")]
	[Description("Creates a task. Put what is known and what done looks like in the description.")]
	public string CreateTask(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description("Short imperative title.")] string title,
		[Description("Markdown: context, what is known, what done looks like.")] string description = "",
		[Description("backlog, ready, in_progress, blocked, review, done or dropped.")] string status = "backlog",
		[Description("low, normal, high or urgent.")] string priority = "normal",
		[Description("Parent task, like TSK-3, to make this a subtask.")] string? parent = null,
		[Description("Labels.")] string[]? labels = null) =>
		Run(() => Markdown.TaskSummary(taskix.CreateTask(
			Actors.Of(server), project, title, description, EnumText.Parse<Status>(status), EnumText.Parse<Priority>(priority), parent, labels)));

	[McpServerTool(Name = "update_task")]
	[Description("Changes a task's fields. Only the fields given change; every change is recorded in the task's history.")]
	public string UpdateTask(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("New title.")] string? title = null,
		[Description("New description, replacing the old one.")] string? description = null,
		[Description("backlog, ready, in_progress, blocked, review, done or dropped. Done and dropped release the claim.")] string? status = null,
		[Description("low, normal, high or urgent.")] string? priority = null,
		[Description("New parent task like TSK-3, or an empty string to make it top-level.")] string? parent = null,
		[Description("The full new set of labels, replacing the old ones.")] string[]? labels = null) =>
		Run(() => Markdown.TaskSummary(taskix.UpdateTask(Actors.Of(server), task, new TaskChanges
		{
			Title = title,
			Description = description,
			Status = status is null ? null : EnumText.Parse<Status>(status),
			Priority = priority is null ? null : EnumText.Parse<Priority>(priority),
			Parent = parent,
			Labels = labels
		})));

	[McpServerTool(Name = "claim_task")]
	[Description("Claims a task for this session so other agents know you are working on it. A backlog or ready task moves to in_progress.")]
	public string ClaimTask(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("Take the task over from another agent's claim. Only when the user asks.")] bool force = false) =>
		Run(() => Markdown.TaskSummary(taskix.Claim(Actors.Of(server), task, force)));

	[McpServerTool(Name = "release_task")]
	[Description("Releases the claim on a task without finishing it.")]
	public string ReleaseTask(McpServer server, [Description(TaskParameter)] string task) =>
		Run(() => Markdown.TaskSummary(taskix.Release(Actors.Of(server), task)));

	[McpServerTool(Name = "add_entry")]
	[Description("Records a note, finding, decision or question on a task or on the project. Give a task, a project, or only replyTo to answer an entry where it is.")]
	public string AddEntry(
		McpServer server,
		[Description("note, finding, decision or question.")] string kind,
		[Description("Markdown, written for a reader with no context.")] string body,
		[Description("Task to attach the entry to, like TSK-12.")] string? task = null,
		[Description("Project to attach the entry to, for knowledge not tied to one task.")] string? project = null,
		[Description("Entry this one replies to, like E7.")] string? replyTo = null) =>
		Run(() => Markdown.Entry(taskix.AddEntry(
			Actors.Of(server), EnumText.Parse<EntryKind>(kind), body, task, project, replyTo is null ? null : Refs.ParseEntry(replyTo))));

	[McpServerTool(Name = "retract_entry")]
	[Description("Marks an entry as no longer valid, with the reason. It stays in the history but drops out of briefs and lists.")]
	public string RetractEntry(
		McpServer server,
		[Description("Entry like E7.")] string entry,
		[Description("Why it no longer holds.")] string reason) =>
		Run(() => Markdown.Entry(taskix.RetractEntry(Actors.Of(server), Refs.ParseEntry(entry), reason)));

	[McpServerTool(Name = "link_tasks")]
	[Description("Links two tasks, or removes a link: task blocks target, task relates_to target, or task duplicates target.")]
	public string LinkTasks(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("The other task, like TSK-5.")] string target,
		[Description("blocks, relates_to or duplicates.")] string kind,
		[Description("Remove the link instead of adding it.")] bool remove = false) =>
		Run(() =>
		{
			var linkKind = EnumText.Parse<LinkKind>(kind);
			var actor = Actors.Of(server);
			var link = remove ? taskix.Unlink(actor, task, target, linkKind) : taskix.Link(actor, task, target, linkKind);
			return $"{(remove ? "Removed" : "Linked")}: {Markdown.Link(link)}";
		});

	[McpServerTool(Name = "history", ReadOnly = true)]
	[Description("A project's activity log: every change by every agent. Without after, the latest changes; with after, the changes since that sequence number.")]
	public string History(
		[Description(ProjectParameter)] string project,
		[Description("Sequence number (the # of a history line) to continue after.")] long? after = null,
		[Description("Maximum number of changes.")] int limit = 50) =>
		Run(() => Markdown.History(taskix.History(project, after, limit)));

	private static string Run(Func<string> action)
	{
		try
		{
			return action();
		}
		catch (TaskixException exception)
		{
			throw new McpException(exception.Message);
		}
	}
}
