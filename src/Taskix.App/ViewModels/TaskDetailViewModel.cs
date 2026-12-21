using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class TaskDetailViewModel : ObservableObject
{
	private static readonly IReadOnlyList<Status> _statuses = Enum.GetValues<Status>();
	private static readonly IReadOnlyList<Priority> _priorities = Enum.GetValues<Priority>();
	private static readonly IReadOnlyList<EntryKind> _entryKinds = Enum.GetValues<EntryKind>();

	private readonly MainViewModel _main;
	private TaskItem task;
	private bool loading;

	public TaskDetailViewModel(MainViewModel main, TaskDetail detail)
	{
		_main = main;
		task = detail.Task;
		Title = "";
		Description = "";
		Labels = "";
		NewEntryBody = "";
		NewEntryKind = EntryKind.Note;
		Load(detail);
	}

	public string Ref => task.Ref;

	public IReadOnlyList<Status> Statuses => _statuses;

	public IReadOnlyList<Priority> Priorities => _priorities;

	public IReadOnlyList<EntryKind> EntryKinds => _entryKinds;

	public ObservableCollection<TaskItem> Subtasks { get; } = [];

	public ObservableCollection<LinkRow> Links { get; } = [];

	public ObservableCollection<TimelineItem> Timeline { get; } = [];

	[ObservableProperty]
	public partial string Title { get; set; }

	[ObservableProperty]
	public partial string Description { get; set; }

	[ObservableProperty]
	public partial string Labels { get; set; }

	[ObservableProperty]
	public partial Status Status { get; set; }

	[ObservableProperty]
	public partial Priority Priority { get; set; }

	[ObservableProperty]
	public partial string? ParentRef { get; set; }

	[ObservableProperty]
	public partial string? ClaimedBy { get; set; }

	[ObservableProperty]
	public partial DateTimeOffset CreatedAt { get; set; }

	[ObservableProperty]
	public partial DateTimeOffset UpdatedAt { get; set; }

	[ObservableProperty]
	public partial EntryKind NewEntryKind { get; set; }

	[ObservableProperty]
	public partial string NewEntryBody { get; set; }

	[ObservableProperty]
	public partial Entry? ReplyTo { get; set; }

	[ObservableProperty]
	public partial bool IsEditingTitle { get; set; }

	[ObservableProperty]
	public partial bool IsEditingDescription { get; set; }

	public bool Shows(string taskRef) =>
		taskRef == Ref || taskRef == ParentRef || Subtasks.Any(subtask => subtask.Ref == taskRef) ||
		Links.Any(link => link.TargetRef == taskRef);

	public void Load(TaskDetail detail)
	{
		loading = true;
		try
		{
			task = detail.Task;
			if (!IsEditingTitle)
				Title = task.Title;
			if (!IsEditingDescription)
				Description = task.Description;
			Labels = string.Join(", ", task.Labels);
			Status = task.Status;
			Priority = task.Priority;
			ParentRef = task.ParentRef;
			ClaimedBy = task.ClaimedBy;
			CreatedAt = task.CreatedAt;
			UpdatedAt = task.UpdatedAt;
			Replace(Subtasks, detail.Subtasks);
			Replace(Links, [.. detail.Links.Select(link => LinkRow.From(link, task.Ref))]);
			CollectionSync.Sync(Timeline, TimelineItem.Build(detail), (item, source) => item == source, source => source, (item, _) => item);
		}
		finally
		{
			loading = false;
		}
	}

	[RelayCommand]
	private void CancelEdits()
	{
		Title = task.Title;
		Description = task.Description;
		IsEditingTitle = false;
		IsEditingDescription = false;
	}

	[RelayCommand]
	public void CommitEdits()
	{
		IsEditingTitle = false;
		IsEditingDescription = false;
		var labels = Labels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var changes = new TaskChanges
		{
			Title = Title.Trim() == task.Title ? null : Title,
			Description = Description.Trim() == task.Description ? null : Description,
			Labels = labels.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(task.Labels, StringComparer.OrdinalIgnoreCase) ? null : labels
		};
		if (changes != new TaskChanges())
			Update(changes);
	}

	[RelayCommand]
	private void Release() => _main.Write(taskix => taskix.Release(MainViewModel.Actor, Ref));

	[RelayCommand]
	private void Reply(Entry entry)
	{
		ReplyTo = entry;
		NewEntryKind = entry.Kind == EntryKind.Question ? EntryKind.Decision : EntryKind.Note;
	}

	[RelayCommand]
	private void CancelReply() => ReplyTo = null;

	[RelayCommand]
	private void AddEntry()
	{
		if (string.IsNullOrWhiteSpace(NewEntryBody))
			return;
		var replyTo = ReplyTo?.Id;
		if (!_main.Write(taskix => taskix.AddEntry(MainViewModel.Actor, NewEntryKind, NewEntryBody, Ref, replyTo: replyTo)))
			return;
		NewEntryBody = "";
		ReplyTo = null;
	}

	partial void OnStatusChanged(Status value)
	{
		if (!loading)
			Update(new TaskChanges { Status = value });
	}

	partial void OnPriorityChanged(Priority value)
	{
		if (!loading)
			Update(new TaskChanges { Priority = value });
	}

	private void Update(TaskChanges changes)
	{
		if (!_main.Write(taskix => taskix.UpdateTask(MainViewModel.Actor, Ref, changes)))
			_main.Open(Ref);
	}

	private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
	{
		target.Clear();
		foreach (var item in items)
			target.Add(item);
	}
}

public sealed record LinkRow(string Relation, string TargetRef)
{
	public static LinkRow From(TaskLink link, string taskRef)
	{
		if (link.FromRef == taskRef)
			return new LinkRow(DisplayNames.Of(link.Kind), link.ToRef);
		var relation = link.Kind switch
		{
			LinkKind.Blocks => "Blocked by",
			LinkKind.Duplicates => "Duplicated by",
			_ => DisplayNames.Of(link.Kind)
		};
		return new LinkRow(relation, link.FromRef);
	}
}

public sealed record TimelineItem(string Key, DateTimeOffset At, string Actor, Entry? Entry, string? Change)
{
	public bool IsEntry => Entry is not null;

	public static List<TimelineItem> Build(TaskDetail detail) =>
	[
		.. detail.Entries.Select(entry => (Order: 0L, Item: new TimelineItem(entry.Ref, entry.CreatedAt, entry.Author, entry, null)))
			.Concat(detail.History
				.Where(activity => activity.Kind != ActivityKind.EntryAdded)
				.Select(activity => (Order: activity.Seq, Item: new TimelineItem($"#{activity.Seq}", activity.At, activity.Actor, null, ActivityText.Describe(activity, withinTask: true, readable: true)))))
			.OrderBy(pair => pair.Item.At)
			.ThenBy(pair => pair.Order)
			.Select(pair => pair.Item)
	];
}
