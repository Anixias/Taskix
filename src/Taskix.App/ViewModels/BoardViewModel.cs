using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.App.Controls;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class BoardViewModel : ObservableObject
{
	public const int CellLimitWithRegions = 5;
	public const int CellLimitWithoutRegions = 20;
	
	private readonly MainViewModel _main;
	private readonly TaskixService _taskix;
	private readonly HashSet<LaneKey> _collapsedLanes;
	private string? projectKey;
	private long projectId;
	private string? selectedRef;
	private string? movedRef;
	private IReadOnlyList<TaskItem> tasks = [];
	private IReadOnlyList<Region> regions = [];

	public BoardViewModel(MainViewModel main, TaskixService taskix, IEnumerable<LaneKey> collapsedLanes)
	{
		_main = main;
		_taskix = taskix;
		_collapsedLanes = [.. collapsedLanes];
		Filter = "";
		NewRegionName = "";
		NewRegionDescription = "";
	}

	public IReadOnlyList<ColumnState> States { get; } = [.. Enum.GetValues<Status>().Select(status => new ColumnState(status))];

	public ObservableCollection<LaneViewModel> Lanes { get; } = [];

	public IEnumerable<ColumnViewModel> Cells => Lanes.SelectMany(lane => lane.Columns);

	public IReadOnlyCollection<LaneKey> CollapsedLanes => _collapsedLanes;
	
	public string ProjectKey => projectKey ?? "";

	public int CellLimit { get; private set; }
	
	[ObservableProperty]
	public partial bool HasRegions { get; private set; }
	
	[ObservableProperty]
	public partial bool IsAllCollapsed { get; private set; }
	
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
		projectId = key is null ? 0 : _taskix.GetProject(key).Id;
		movedRef = null;
		Reload();
	}

	public void Reload()
	{
		tasks = projectKey is null ? [] : _taskix.ListTasks(projectKey, new TaskQuery { IncludeClosed = true, Limit = int.MaxValue });
		regions = projectKey is null ? [] : _taskix.ListRegions(projectKey);
		_collapsedLanes.RemoveWhere(IsDeleted);
		Apply(Filter);
	}

	public void Select(string? taskRef)
	{
		selectedRef = taskRef;
		foreach (var cell in Cells)
			cell.Refresh();
	}
	
	public bool IsSelected(TaskItem task) => task.Ref == selectedRef;
	
	public void KeepShown(string taskRef) => movedRef = taskRef;
	
	public bool IsKeptShown(TaskItem task) => IsSelected(task) || task.Ref == movedRef;
	
	public void SetCollapsed(LaneKey lane, bool isCollapsed)
	{
		if (isCollapsed)
			_collapsedLanes.Add(lane);
		else
			_collapsedLanes.Remove(lane);
		
		UpdateIsAllCollapsed();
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

	[RelayCommand]
	private void ToggleAllLanes()
	{
		var isCollapsed = !IsAllCollapsed;
		foreach (var lane in Lanes)
			lane.IsCollapsed = isCollapsed;
	}
	
	partial void OnFilterChanged(string value) => Apply(value);

	private bool IsDeleted(LaneKey lane)
	{
		if (lane.ProjectId != projectId || lane.RegionId is null)
			return false;
		
		return regions.All(region => region.Id != lane.RegionId);
	}
	
	private void Apply(string filter)
	{
		var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var visible = tasks.Where(task => terms.All(term => Matches(task, term))).ToList();
		var unassigned = visible.Where(task => task.Region is null).ToList();
		var lanes = new List<(Region? Region, List<TaskItem> Tasks)>();
		if (regions.Count == 0 || tasks.Any(task => task.Region is null))
			lanes.Add((null, unassigned));
		lanes.AddRange(regions.Select(region => ((Region?)region, visible.Where(task => task.Region == region.Name).ToList())));
		HasRegions = regions.Count > 0;
		CellLimit = GetCellLimit(terms.Length > 0);
		var hidesEmptyLanes = HasRegions && terms.Length > 0;
		CollectionSync.Sync(
			Lanes,
			lanes,
			(lane, source) => lane.Key == GetKey(source.Region),
			source => CreateLane(source.Region),
			(lane, _) => lane);
		for (var i = 0; i < lanes.Count; i++)
		{
			Lanes[i].Show(lanes[i].Region, HasRegions, lanes[i].Tasks);
			Lanes[i].IsVisible = !hidesEmptyLanes || lanes[i].Tasks.Count > 0;
		}
		
		UpdateIsAllCollapsed();
		foreach (var state in States)
			state.Total = lanes.Sum(lane => lane.Tasks.Count(task => task.Status == state.Status));
	}

	private int GetCellLimit(bool isFiltering)
	{
		if (isFiltering)
			return int.MaxValue;
		
		return HasRegions ? CellLimitWithRegions : CellLimitWithoutRegions;
	}
	
	private LaneViewModel CreateLane(Region? region)
	{
		var key = GetKey(region);
		return new LaneViewModel(this, key, _collapsedLanes.Contains(key));
	}
	
	private LaneKey GetKey(Region? region) => new(projectId, region?.Id);
	
	private void UpdateIsAllCollapsed() => IsAllCollapsed = Lanes.All(static lane => lane.IsCollapsed);
	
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
	[NotifyPropertyChangedFor(nameof(Kind), nameof(Tip))]
	public partial bool IsCollapsed { get; set; }

	public string Tip => IsCollapsed ? DisplayNames.Of(Status) : "Collapse";
	
	public ColumnKind Kind
	{
		get
		{
			if (IsCollapsed)
				return ColumnKind.Collapsed;
			return Total == 0 ? ColumnKind.Empty : ColumnKind.Cards;
		}
	}
	
	[RelayCommand]
	private void ToggleCollapsed() => IsCollapsed = !IsCollapsed;
}

public sealed partial class LaneViewModel : ObservableObject
{
	private readonly BoardViewModel _board;

	public LaneViewModel(BoardViewModel board, LaneKey key, bool isCollapsed)
	{
		_board = board;
		Key = key;
		IsCollapsed = isCollapsed;
		IsVisible = true;
		Columns = [.. board.States.Select(state => new ColumnViewModel(board, this, state))];
		Name = "";
		Description = "";
		EditName = "";
		EditDescription = "";
		NewTaskTitle = "";
	}

	public IReadOnlyList<ColumnViewModel> Columns { get; }

	public LaneKey Key { get; }

	public bool IsRegion => Key.RegionId is not null;

	[ObservableProperty]
	public partial string Name { get; set; }

	[ObservableProperty]
	public partial string Description { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowsCells))]
	public partial bool ShowsHeader { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ShowsCells))]
	public partial bool IsCollapsed { get; set; }
	
	public bool ShowsCells => !ShowsHeader || !IsCollapsed;

	[ObservableProperty]
	public partial bool IsVisible { get; set; }

	[ObservableProperty]
	public partial string EditName { get; set; }

	[ObservableProperty]
	public partial string EditDescription { get; set; }

	[ObservableProperty]
	public partial string NewTaskTitle { get; set; }

	[ObservableProperty]
	public partial string? Error { get; set; }

	public string? RegionName => IsRegion ? Name : null;

	public void Show(Region? region, bool hasRegions, IReadOnlyList<TaskItem> tasks)
	{
		Name = region?.Name ?? "Unassigned";
		Description = region?.Description ?? "";
		ShowsHeader = hasRegions;
		var byStatus = tasks.ToLookup(task => task.Status);
		foreach (var column in Columns)
			column.Show([.. byStatus[column.Status]]);
	}

	public void StartEditing()
	{
		EditName = Name;
		EditDescription = Description;
		Error = null;
	}

	[RelayCommand]
	private void ToggleCollapsed() => IsCollapsed = !IsCollapsed;

	partial void OnIsCollapsedChanged(bool value) => _board.SetCollapsed(Key, value);
	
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
	private readonly BoardViewModel _board;
	private IReadOnlyList<TaskItem> matches = [];
	private bool showsAll;

	public LaneViewModel Lane { get; }

	public ColumnState State { get; }

	public Status Status => State.Status;

	public ObservableCollection<CardViewModel> Cards { get; } = [];

	[ObservableProperty]
	public partial int Count { get; private set; }

	[ObservableProperty]
	public partial string? ToggleText { get; private set; }

	public ColumnViewModel(BoardViewModel board, LaneViewModel lane, ColumnState state)
	{
		_board = board;
		Lane = lane;
		State = state;
	}

	public void Show(IReadOnlyList<TaskItem> tasks)
	{
		var isClosed = Status is Status.Done or Status.Dropped;
		matches = isClosed ? [.. tasks.OrderByDescending(static task => task.UpdatedAt)] : tasks;
		Count = tasks.Count;
		Refresh();
	}

	public void Refresh()
	{
		var shown = matches.Where((task, index) => showsAll || index < _board.CellLimit || _board.IsKeptShown(task)).ToList();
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
		
		foreach (var card in Cards)
			card.IsSelected = _board.IsSelected(card.Task);
		
		ToggleText = GetToggleText();
	}

	private string? GetToggleText()
	{
		if (Count > Cards.Count)
			return $"{Count - Cards.Count} more";
		
		return showsAll && Count > _board.CellLimit ? "Show fewer" : null;
	}
	
	[RelayCommand]
	private void ToggleAll()
	{
		showsAll = !showsAll;
		Refresh();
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
