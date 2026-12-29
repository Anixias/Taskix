using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Taskix.Core;

namespace Taskix.Mcp;

[McpServerToolType]
public sealed class TaskixTools(TaskixService taskix, Actors actors)
{
	private const string ProjectParameter = "Project key (like TSK) or a folder inside one of the project's registered paths.";
	private const string TaskParameter = "Task reference like TSK-12.";
	private const string RegionParameter = "Region name.";
	private const string SessionParameter = "Link to your own session so the user can open it from the task. In the Claude app: the `link` from get_session with \"self\".";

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
		Run(() => Markdown.Project(taskix.CreateProject(actors.Of(server), key, name, description, paths)));

	[McpServerTool(Name = "update_project")]
	[Description("Renames a project, changes its key, replaces its description, or adds and removes its folders.")]
	public string UpdateProject(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description("New display name.")] string? name = null,
		[Description("New description, replacing the old one.")] string? description = null,
		[Description("Absolute folders to add.")] string[]? addPaths = null,
		[Description("Folders to remove.")] string[]? removePaths = null,
		[Description("New key. Its tasks are renumbered under it; the old key keeps working as an alias. Only when the user asks.")] string? key = null) =>
		Run(() => Markdown.Project(taskix.UpdateProject(actors.Of(server), project, name, description, addPaths, removePaths, key)));

	[McpServerTool(Name = "create_region")]
	[Description("Creates a region in a project: a named lane grouping the tasks of one larger feature or area.")]
	public string CreateRegion(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description("Short name, unique in the project.")] string name,
		[Description("Markdown: what the region covers, for agents working in it.")] string description = "") =>
		Run(() => Markdown.RegionSummary(taskix.CreateRegion(actors.Of(server), project, name, description)));

	[McpServerTool(Name = "update_region")]
	[Description("Renames a region, replaces its description, moves it in the project's order, or deletes it (its tasks become unassigned).")]
	public string UpdateRegion(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description(RegionParameter)] string region,
		[Description("New name.")] string? name = null,
		[Description("New description, replacing the old one.")] string? description = null,
		[Description("New place in the project's order, starting at 1.")] int? position = null,
		[Description("Delete the region. Only when the user asks.")] bool delete = false) =>
		Run(() =>
		{
			var actor = actors.Of(server);
			if (!delete)
				return Markdown.RegionSummary(taskix.UpdateRegion(actor, project, region, name, description, position));
			taskix.DeleteRegion(actor, project, region);
			return $"Deleted region {region}.";
		});

	[McpServerTool(Name = "brief", ReadOnly = true)]
	[Description("Summary of a project to start work from: active and ready tasks with their claims, open questions, recent findings and decisions, recently finished tasks.")]
	public string Brief(McpServer server, [Description(ProjectParameter)] string project) =>
		Run(() => Markdown.Brief(taskix.Brief(project), actors.Of(server)));

	[McpServerTool(Name = "list_tasks", ReadOnly = true)]
	[Description("Lists tasks of a project, highest priority first. Without statuses, lists every task that is not done or dropped.")]
	public string ListTasks(
		[Description(ProjectParameter)] string project,
		[Description("Only these statuses: backlog, ready, in_progress, blocked, review, done, dropped.")] string[]? statuses = null,
		[Description("Include done and dropped tasks when no statuses are given.")] bool includeClosed = false,
		[Description("Only tasks with this label.")] string? label = null,
		[Description("Only tasks claimed by this agent.")] string? claimedBy = null,
		[Description("Only subtasks of this task, like TSK-3.")] string? parent = null,
		[Description("Only tasks in this region; an empty string for tasks in no region.")] string? region = null,
		[Description("Maximum number of tasks.")] int limit = 100) =>
		Run(() => Markdown.Tasks(taskix.ListTasks(project, new TaskQuery
		{
			Statuses = statuses?.Select(EnumText.Parse<Status>).ToList(),
			IncludeClosed = includeClosed,
			Label = label,
			ClaimedBy = claimedBy,
			Parent = parent,
			Region = region,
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
	[Description("Creates a task. Put the problem and what done looks like in the description, and the planned approach in the design.")]
	public string CreateTask(
		McpServer server,
		[Description(ProjectParameter)] string project,
		[Description("Short imperative title.")] string title,
		[Description("Markdown: the problem, what is known, what done looks like.")] string description = "",
		[Description("backlog, ready, in_progress, blocked, review, done or dropped.")] string status = "backlog",
		[Description("low, normal, high or urgent.")] string priority = "normal",
		[Description("Parent task, like TSK-3, to make this a subtask.")] string? parent = null,
		[Description("Labels.")] string[]? labels = null,
		[Description("Markdown: what will be built and how, the invariants it keeps and what it leaves out.")] string design = "",
		[Description("Region to put the task in. A subtask defaults to its parent's region.")] string? region = null) =>
		Run(() => Markdown.TaskSummary(taskix.CreateTask(
			actors.Of(server), project, title, description, EnumText.Parse<Status>(status), EnumText.Parse<Priority>(priority), parent, labels, design, region)));

	[McpServerTool(Name = "update_task")]
	[Description("Changes a task's fields. Only the fields given change; every change is recorded in the task's history.")]
	public string UpdateTask(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("New title.")] string? title = null,
		[Description("New description, replacing the old one.")] string? description = null,
		[Description("backlog, ready, in_progress, blocked, review, done or dropped. Review, done and dropped release the claim.")] string? status = null,
		[Description("low, normal, high or urgent.")] string? priority = null,
		[Description("New parent task like TSK-3, or an empty string to make it top-level.")] string? parent = null,
		[Description("The full new set of labels, replacing the old ones.")] string[]? labels = null,
		[Description("New design, replacing the old one: what will be built and how.")] string? design = null,
		[Description("New summary, replacing the old one: what was done.")] string? summary = null,
		[Description(SessionParameter)] string? session = null,
		[Description("Region to move the task to, or an empty string to take it out of its region.")] string? region = null) =>
		Run(() => Markdown.TaskSummary(taskix.UpdateTask(actors.Of(server), task, new TaskChanges
		{
			Title = title,
			Description = description,
			Design = design,
			Summary = summary,
			Session = session,
			Status = status is null ? null : EnumText.Parse<Status>(status),
			Priority = priority is null ? null : EnumText.Parse<Priority>(priority),
			Parent = parent,
			Labels = labels,
			Region = region
		})));

	[McpServerTool(Name = "submit_for_review")]
	[Description("Hands a finished task to the user for review: records the summary, moves the task to review and releases the claim.")]
	public string SubmitForReview(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("Markdown for the reviewer: what changed (files and behavior), how it was verified, and anything left open.")] string summary,
		[Description(SessionParameter)] string? session = null) =>
		Run(() => Markdown.TaskSummary(taskix.SubmitForReview(actors.Of(server), task, summary, session)));

	[McpServerTool(Name = "claim_task")]
	[Description("Claims a task for this session so other agents know you are working on it. A backlog or ready task moves to in_progress.")]
	public string ClaimTask(
		McpServer server,
		[Description(TaskParameter)] string task,
		[Description("Take the task over from another agent's claim. Only when the user asks.")] bool force = false,
		[Description(SessionParameter)] string? session = null) =>
		Run(() => Markdown.TaskSummary(taskix.Claim(actors.Of(server), task, force, session)));

	[McpServerTool(Name = "release_task")]
	[Description("Releases the claim on a task without finishing it.")]
	public string ReleaseTask(McpServer server, [Description(TaskParameter)] string task) =>
		Run(() => Markdown.TaskSummary(taskix.Release(actors.Of(server), task)));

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
			actors.Of(server), EnumText.Parse<EntryKind>(kind), body, task, project, replyTo is null ? null : Refs.ParseEntry(replyTo))));

	[McpServerTool(Name = "retract_entry")]
	[Description("Marks an entry as no longer valid, with the reason. It stays in the history but drops out of briefs and lists.")]
	public string RetractEntry(
		McpServer server,
		[Description("Entry like E7.")] string entry,
		[Description("Why it no longer holds.")] string reason) =>
		Run(() => Markdown.Entry(taskix.RetractEntry(actors.Of(server), Refs.ParseEntry(entry), reason)));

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
			var actor = actors.Of(server);
			var link = remove ? taskix.Unlink(actor, task, target, linkKind) : taskix.Link(actor, task, target, linkKind);
			return $"{(remove ? "Removed" : "Linked")}: {Markdown.Link(link)}";
		});

	[McpServerTool(Name = "history", ReadOnly = true)]
	[Description("A project's activity log: every change by every agent. Without after, the latest changes; with after, the changes since that sequence number; with before, the page of older changes ending just before it.")]
	public string History(
		[Description(ProjectParameter)] string project,
		[Description("Sequence number (the # of a history line) to continue after.")] long? after = null,
		[Description("Maximum number of changes.")] int limit = 50,
		[Description("Sequence number to page back from: returns the changes before it.")] long? before = null) =>
		Run(() => Markdown.History(taskix.History(project, after, limit, before)));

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
