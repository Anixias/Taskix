namespace Taskix.Core;

public enum Status
{
	Backlog,
	Ready,
	InProgress,
	Blocked,
	Review,
	Done,
	Dropped
}

public enum Priority
{
	Low,
	Normal,
	High,
	Urgent
}

public enum EntryKind
{
	Note,
	Finding,
	Decision,
	Question
}

public enum LinkKind
{
	Blocks,
	RelatesTo,
	Duplicates
}

public enum ActivityKind
{
	ProjectCreated,
	ProjectChanged,
	TaskCreated,
	TaskChanged,
	Claimed,
	Released,
	EntryAdded,
	EntryRetracted,
	Linked,
	Unlinked
}

public sealed record Project(long Id, string Key, string Name, string Description, IReadOnlyList<string> Paths, DateTimeOffset CreatedAt, IReadOnlyList<string> Aliases)
{
	public bool Answers(string key) => Key.Equals(key, StringComparison.OrdinalIgnoreCase) || Aliases.Contains(key, StringComparer.OrdinalIgnoreCase);
}

public sealed record TaskItem(
	string ProjectKey,
	long Number,
	string Title,
	string Description,
	Status Status,
	Priority Priority,
	string? ParentRef,
	IReadOnlyList<string> Labels,
	string? ClaimedBy,
	DateTimeOffset? ClaimedAt,
	DateTimeOffset CreatedAt,
	DateTimeOffset UpdatedAt,
	string Design,
	string Summary,
	string Session,
	string? Region)
{
	public string Ref => Refs.Task(ProjectKey, Number);
	public bool IsClosed => Status is Status.Done or Status.Dropped;
}

public sealed record Entry(
	long Id,
	string ProjectKey,
	string? TaskRef,
	EntryKind Kind,
	string Body,
	string Author,
	DateTimeOffset CreatedAt,
	long? ReplyTo,
	DateTimeOffset? RetractedAt,
	string? RetractedReason)
{
	public string Ref => Refs.Entry(Id);
	public bool IsRetracted => RetractedAt is not null;
}

public sealed record TaskLink(string FromRef, string ToRef, LinkKind Kind);

public sealed record ActivityItem(
	long Seq,
	string ProjectKey,
	string? TaskRef,
	long? EntryId,
	string Actor,
	DateTimeOffset At,
	ActivityKind Kind,
	string? Field,
	string? OldValue,
	string? NewValue);

public sealed record TaskDetail(
	TaskItem Task,
	IReadOnlyList<TaskItem> Subtasks,
	IReadOnlyList<TaskLink> Links,
	IReadOnlyList<Entry> Entries,
	IReadOnlyList<ActivityItem> History)
{
	public DateTimeOffset StatusSince =>
		History.LastOrDefault(item => item.Kind == ActivityKind.TaskChanged && item.Field == "status")?.At ?? Task.CreatedAt;
}

public sealed record ProjectBrief(
	Project Project,
	IReadOnlyDictionary<Status, int> Counts,
	IReadOnlyList<TaskItem> Active,
	IReadOnlyList<TaskItem> Ready,
	IReadOnlyList<TaskItem> RecentlyDone,
	IReadOnlyList<Entry> OpenQuestions,
	IReadOnlyList<Entry> RecentKnowledge,
	IReadOnlyList<ReturnedTask> Returned,
	IReadOnlyList<Region> Regions);

public sealed record Region(long Id, string Name, string Description);

public sealed record ReturnedTask(TaskItem Task, string By, DateTimeOffset At, Entry? Comment);

public sealed record SearchHit(TaskItem? Task, Entry? Entry, string Snippet);

public sealed record TaskChanges
{
	public string? Title { get; init; }
	public string? Description { get; init; }

	public string? Design { get; init; }

	public string? Summary { get; init; }

	public string? Session { get; init; }

	public string? Region { get; init; }
	public Status? Status { get; init; }
	public Priority? Priority { get; init; }
	public string? Parent { get; init; }
	public IReadOnlyList<string>? Labels { get; init; }
}

public sealed record TaskQuery
{
	public IReadOnlyCollection<Status>? Statuses { get; init; }
	public bool IncludeClosed { get; init; }
	public string? Label { get; init; }
	public string? ClaimedBy { get; init; }
	public string? Parent { get; init; }
	public string? Region { get; init; }
	public int Limit { get; init; } = 100;
}

public sealed record EntryQuery
{
	public IReadOnlyCollection<EntryKind>? Kinds { get; init; }
	public bool IncludeRetracted { get; init; }
	public int Limit { get; init; } = 50;
}
