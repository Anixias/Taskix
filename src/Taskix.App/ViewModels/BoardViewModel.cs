using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.App.Controls;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class BoardViewModel : ObservableObject
{
	private readonly MainViewModel _main;
	private readonly TaskixService _taskix;
	private string? projectKey;
	private string? selectedRef;
	private IReadOnlyList<TaskItem> tasks = [];
	private IReadOnlyList<Region> regions = [];

	public BoardViewModel(MainViewModel main, TaskixService taskix)
	{
		_main = main;
		_taskix = taskix;
		Filter = "";
		NewRegionName = "";
		NewRegionDescription = "";
	}

	public IReadOnlyList<ColumnState> States { get; } = [.. Enum.GetValues<Status>().Select(status => new ColumnState(status))];

	public ObservableCollection<LaneViewModel> Lanes { get; } = [];

	public IEnumerable<ColumnViewModel> Cells => Lanes.SelectMany(lane => lane.Columns);

	public string ProjectKey => projectKey ?? "";

	[ObservableProperty]
	public partial string Filter { get; set; }

	[ObservableProperty]
	public partial string NewRegionName { get; set; }

	[ObservableProperty]
	public partial string NewRegionDescription { get; set; }

	[ObservableProperty]
	public partial string? NewRegionError { get; set; }

	public void Load(string? key)
	{
		projectKey = key;
		Reload();
	}

	public void Reload()
	{
		tasks = projectKey is null ? [] : _taskix.ListTasks(projectKey, new TaskQuery { IncludeClosed = true, Limit = int.MaxValue });
		regions = projectKey is null ? [] : _taskix.ListRegions(projectKey);
		Apply(Filter);
	}

	public void Select(string? taskRef)
	{
		selectedRef = taskRef;
		foreach (var cell in Cells)
			cell.Select(taskRef);
	}

	public bool Write(Action<TaskixService> action, Action<string> onError) => _main.Write(action, onError);

	public bool CreateTask(string title, string? region)
	{
		if (projectKey is not { } key || string.IsNullOrWhiteSpace(title))
			return false;
		TaskItem? created = null;
		if (!_main.Write(taskix => created = taskix.CreateTask(MainViewModel.Actor, key, title, region: region)))
			return false;
		_main.Open(created!.Ref);
		return true;
	}

	public bool CreateRegion()
	{
		if (projectKey is not { } key)
			return false;
		if (!_main.Write(taskix => taskix.CreateRegion(MainViewModel.Actor, key, NewRegionName, NewRegionDescription), message => NewRegionError = message))
			return false;
		NewRegionName = "";
		NewRegionDescription = "";
		NewRegionError = null;
		return true;
	}

	partial void OnFilterChanged(string value) => Apply(value);

	private void Apply(string filter)
	{
		var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var visible = tasks.Where(task => terms.All(term => Matches(task, term))).ToList();
		var unassigned = visible.Where(task => task.Region is null).ToList();
		var lanes = new List<(Region? Region, List<TaskItem> Tasks)>();
		if (regions.Count == 0 || tasks.Any(task => task.Region is null))
			lanes.Add((null, unassigned));
		lanes.AddRange(regions.Select(region => ((Region?)region, visible.Where(task => task.Region == region.Name).ToList())));
		CollectionSync.Sync(
			Lanes,
			lanes,
			(lane, source) => lane.RegionId == source.Region?.Id,
			_ => new LaneViewModel(this, States),
			(lane, _) => lane);
		for (var i = 0; i < lanes.Count; i++)
			Lanes[i].Show(lanes[i].Region, regions.Count > 0, lanes[i].Tasks, selectedRef, terms.Length > 0);
		foreach (var state in States)
			state.Total = lanes.Sum(lane => lane.Tasks.Count(task => task.Status == state.Status));
	}

	private static bool Matches(TaskItem task, string term) =>
		task.Ref.Contains(term, StringComparison.OrdinalIgnoreCase) ||
		task.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
		task.Labels.Any(label => label.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
		task.Region?.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
		task.ClaimedBy?.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
		task.ParentRef?.Equals(term, StringComparison.OrdinalIgnoreCase) == true;
}

public sealed partial class ColumnState(Status status) : ObservableObject
{
	public Status Status { get; } = status;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(Kind))]
	public partial int Total { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(Kind))]
	public partial bool IsCollapsed { get; set; }

	public ColumnKind Kind
	{
		get
		{
			if (IsCollapsed)
				return ColumnKind.Collapsed;
			return Total == 0 ? ColumnKind.Empty : ColumnKind.Cards;
		}
	}
}

public sealed partial class LaneViewModel : ObservableObject
{
	private readonly BoardViewModel _board;

	public LaneViewModel(BoardViewModel board, IReadOnlyList<ColumnState> states)
	{
		_board = board;
		Columns = [.. states.Select(state => new ColumnViewModel(this, state))];
		Name = "";
		Description = "";
		EditName = "";
		EditDescription = "";
		NewTaskTitle = "";
	}

	public IReadOnlyList<ColumnViewModel> Columns { get; }

	public long? RegionId { get; private set; }

	public bool IsRegion => RegionId is not null;

	[ObservableProperty]
	public partial string Name { get; set; }

	[ObservableProperty]
	public partial string Description { get; set; }

	[ObservableProperty]
	public partial bool ShowsHeader { get; set; }

	[ObservableProperty]
	public partial int Count { get; set; }

	[ObservableProperty]
	public partial bool IsCollapsed { get; set; }

	[ObservableProperty]
	public partial string EditName { get; set; }

	[ObservableProperty]
	public partial string EditDescription { get; set; }

	[ObservableProperty]
	public partial string NewTaskTitle { get; set; }

	[ObservableProperty]
	public partial string? Error { get; set; }

	public string? RegionName => IsRegion ? Name : null;

	public void Show(Region? region, bool hasRegions, IReadOnlyList<TaskItem> tasks, string? selectedRef, bool filtering)
	{
		RegionId = region?.Id;
		Name = region?.Name ?? "Unassigned";
		Description = region?.Description ?? "";
		ShowsHeader = hasRegions;
		Count = tasks.Count;
		var byStatus = tasks.ToLookup(task => task.Status);
		foreach (var column in Columns)
			column.Show([.. byStatus[column.Status]], selectedRef, filtering);
	}

	public void StartEditing()
	{
		EditName = Name;
		EditDescription = Description;
		Error = null;
	}

	[RelayCommand]
	private void ToggleCollapsed() => IsCollapsed = !IsCollapsed;

	[RelayCommand]
	private void CreateTask()
	{
		if (_board.CreateTask(NewTaskTitle, RegionName))
			NewTaskTitle = "";
	}

	[RelayCommand]
	private void Save() => Update(name: EditName, description: EditDescription);

	[RelayCommand]
	private void MoveUp() => Move(-1);

	[RelayCommand]
	private void MoveDown() => Move(1);

	[RelayCommand]
	private void Delete()
	{
		if (RegionName is { } region)
			_board.Write(taskix => taskix.DeleteRegion(MainViewModel.Actor, _board.ProjectKey, region), message => Error = message);
	}

	private void Move(int offset)
	{
		var position = _board.Lanes.Where(lane => lane.IsRegion).ToList().IndexOf(this) + 1 + offset;
		if (position >= 1)
			Update(position: position);
	}

	private void Update(string? name = null, string? description = null, int? position = null)
	{
		if (RegionName is { } region && _board.Write(taskix => taskix.UpdateRegion(MainViewModel.Actor, _board.ProjectKey, region, name, description, position), message => Error = message))
			Error = null;
	}
}

public sealed partial class ColumnViewModel : ObservableObject
{
	public const int ClosedLimit = 20;

	private readonly ColumnState _state;
	private IReadOnlyList<TaskItem> matches = [];
	private string? selectedRef;
	private bool filtering;

	public ColumnViewModel(LaneViewModel lane, ColumnState state)
	{
		Lane = lane;
		_state = state;
		state.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(ColumnState.IsCollapsed) or nameof(ColumnState.Kind))
				OnPropertyChanged(e.PropertyName);
		};
	}

	public LaneViewModel Lane { get; }

	public Status Status => _state.Status;

	public bool IsClosed => Status is Status.Done or Status.Dropped;

	public ObservableCollection<CardViewModel> Cards { get; } = [];

	[ObservableProperty]
	public partial int Count { get; set; }

	[ObservableProperty]
	public partial bool ShowsAll { get; set; }

	[ObservableProperty]
	public partial string? ToggleText { get; set; }

	public bool IsCollapsed => _state.IsCollapsed;

	public ColumnKind Kind => _state.Kind;

	public void Show(IReadOnlyList<TaskItem> tasks, string? taskRef, bool isFiltering)
	{
		matches = IsClosed ? [.. tasks.OrderByDescending(task => task.UpdatedAt)] : tasks;
		selectedRef = taskRef;
		filtering = isFiltering;
		Refresh();
	}

	[RelayCommand]
	private void ToggleCollapsed() => _state.IsCollapsed = !_state.IsCollapsed;

	[RelayCommand]
	private void ToggleAll()
	{
		ShowsAll = !ShowsAll;
		Refresh();
	}

	private void Refresh()
	{
		var capped = IsClosed && !filtering && matches.Count > ClosedLimit;
		var shown = capped && !ShowsAll ? matches.Take(ClosedLimit).ToList() : matches;
		CollectionSync.Sync(
			Cards,
			shown,
			(card, task) => card.Task.Ref == task.Ref,
			task => new CardViewModel(task),
			(card, task) =>
			{
				card.Task = task;
				return card;
			});
		Select(selectedRef);
		Count = matches.Count;
		ToggleText = capped ? ShowsAll ? "Show fewer" : $"Show all ({matches.Count})" : null;
	}

	public void Select(string? taskRef)
	{
		foreach (var card in Cards)
			card.IsSelected = card.Task.Ref == taskRef;
	}
}

public sealed partial class CardViewModel : ObservableObject
{
	public CardViewModel(TaskItem task) => Task = task;

	[ObservableProperty]
	public partial TaskItem Task { get; set; }

	[ObservableProperty]
	public partial bool IsSelected { get; set; }
}
