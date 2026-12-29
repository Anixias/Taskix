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
		Design = "";
		Summary = "";
		Session = "";
		Labels = "";
		NewEntryBody = "";
		NewEntryKind = EntryKind.Note;
		Load(detail);
	}

	public string Ref => task.Ref;

	public IReadOnlyList<Status> Statuses => _statuses;

	public IReadOnlyList<Priority> Priorities => _priorities;

	public IReadOnlyList<EntryKind> EntryKinds => _entryKinds;

	public ObservableCollection<RegionChoice> Regions { get; } = [];

	public ObservableCollection<TaskItem> Subtasks { get; } = [];

	public ObservableCollection<LinkRow> Links { get; } = [];

	public ObservableCollection<TimelineItem> Discussion { get; } = [];

	public ObservableCollection<TimelineItem> History { get; } = [];

	[ObservableProperty]
	public partial string Title { get; set; }

	[ObservableProperty]
	public partial string Description { get; set; }

	[ObservableProperty]
	public partial string Design { get; set; }

	[ObservableProperty]
	public partial string Summary { get; set; }

	[ObservableProperty]
	public partial DateTimeOffset StatusSince { get; set; }

	[ObservableProperty]
	public partial string Session { get; set; }

	[ObservableProperty]
	public partial string Labels { get; set; }

	[ObservableProperty]
	public partial Status Status { get; set; }

	[ObservableProperty]
	public partial Priority Priority { get; set; }

	[ObservableProperty]
	public partial string? ParentRef { get; set; }

	[ObservableProperty]
	public partial RegionChoice? Region { get; set; }

	[ObservableProperty]
	public partial bool HasRegions { get; set; }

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

	[ObservableProperty]
	public partial bool IsEditingDesign { get; set; }

	[ObservableProperty]
	public partial bool IsEditingSummary { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsDiscussionTab))]
	public partial int ActivityTab { get; set; }

	public bool IsDiscussionTab => ActivityTab == 0;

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
			if (!IsEditingDesign)
				Design = task.Design;
			if (!IsEditingSummary)
				Summary = task.Summary;
			StatusSince = detail.StatusSince;
			Session = task.Session;
			Labels = string.Join(", ", task.Labels);
			Status = task.Status;
			Priority = task.Priority;
			ParentRef = task.ParentRef;
			var regions = _main.RegionsOf(task.ProjectKey);
			CollectionSync.Sync(Regions, [RegionChoice.None, .. regions.Select(region => new RegionChoice(region.Name))], (item, choice) => item == choice, choice => choice, (item, _) => item);
			HasRegions = regions.Count > 0 || task.Region is not null;
			Region = Regions.FirstOrDefault(choice => choice.Name == task.Region) ?? RegionChoice.None;
			ClaimedBy = task.ClaimedBy;
			CreatedAt = task.CreatedAt;
			UpdatedAt = task.UpdatedAt;
			Replace(Subtasks, detail.Subtasks);
			Replace(Links, [.. detail.Links.Select(link => LinkRow.From(link, task.Ref))]);
			var timeline = TimelineItem.Build(detail);
			CollectionSync.Sync(Discussion, [.. timeline.Where(item => item.IsEntry)], (item, source) => item == source, source => source, (item, _) => item);
			CollectionSync.Sync(History, [.. timeline.Where(item => !item.IsEntry)], (item, source) => item == source, source => source, (item, _) => item);
		}
		finally
		{
			loading = false;
		}
	}

	public void StartEditing(string field)
	{
		IsEditingDescription = field == nameof(Description);
		IsEditingDesign = field == nameof(Design);
		IsEditingSummary = field == nameof(Summary);
	}

	[RelayCommand]
	private void CancelEdits()
	{
		Title = task.Title;
		Description = task.Description;
		Design = task.Design;
		Summary = task.Summary;
		StopEditing();
	}

	[RelayCommand]
	public void CommitEdits()
	{
		StopEditing();
		var labels = Labels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var changes = new TaskChanges
		{
			Title = Title.Trim() == task.Title ? null : Title,
			Description = Description.Trim() == task.Description ? null : Description,
			Design = Design.Trim() == task.Design ? null : Design,
			Summary = Summary.Trim() == task.Summary ? null : Summary,
			Labels = labels.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(task.Labels, StringComparer.OrdinalIgnoreCase) ? null : labels
		};
		if (changes != new TaskChanges())
			Update(changes);
	}

	private void StopEditing()
	{
		IsEditingTitle = false;
		IsEditingDescription = false;
		IsEditingDesign = false;
		IsEditingSummary = false;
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

	partial void OnRegionChanged(RegionChoice? value)
	{
		if (!loading && value is not null)
			Update(new TaskChanges { Region = value.Name ?? "" });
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

public sealed record RegionChoice(string? Name)
{
	public static RegionChoice None { get; } = new((string?)null);

	public override string ToString() => Name ?? "Unassigned";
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
