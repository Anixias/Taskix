using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class BoardViewModel : ObservableObject
{
	private readonly TaskixService _taskix;
	private string? projectKey;
	private string? selectedRef;
	private IReadOnlyList<TaskItem> tasks = [];

	public BoardViewModel(TaskixService taskix)
	{
		_taskix = taskix;
		Filter = "";
	}

	public IReadOnlyList<ColumnViewModel> Columns { get; } = [.. Enum.GetValues<Status>().Select(status => new ColumnViewModel(status))];

	[ObservableProperty]
	public partial string Filter { get; set; }

	public void Load(string? key)
	{
		projectKey = key;
		Reload();
	}

	public void Reload()
	{
		tasks = projectKey is null ? [] : _taskix.ListTasks(projectKey, new TaskQuery { IncludeClosed = true, Limit = int.MaxValue });
		Apply(Filter);
	}

	public void Select(string? taskRef)
	{
		selectedRef = taskRef;
		foreach (var column in Columns)
			column.Select(taskRef);
	}

	partial void OnFilterChanged(string value) => Apply(value);

	private void Apply(string filter)
	{
		var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var visible = tasks.Where(task => terms.All(term => Matches(task, term))).ToLookup(task => task.Status);
		foreach (var column in Columns)
			column.Show([.. visible[column.Status]], selectedRef, terms.Length > 0);
	}

	private static bool Matches(TaskItem task, string term) =>
		task.Ref.Contains(term, StringComparison.OrdinalIgnoreCase) ||
		task.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
		task.Labels.Any(label => label.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
		task.ClaimedBy?.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
		task.ParentRef?.Equals(term, StringComparison.OrdinalIgnoreCase) == true;
}

public sealed partial class ColumnViewModel(Status status) : ObservableObject
{
	public const int ClosedLimit = 20;

	private IReadOnlyList<TaskItem> matches = [];
	private string? selectedRef;
	private bool filtering;

	public Status Status { get; } = status;

	public bool IsClosed => Status is Status.Done or Status.Dropped;

	public ObservableCollection<CardViewModel> Cards { get; } = [];

	[ObservableProperty]
	public partial int Count { get; set; }

	[ObservableProperty]
	public partial bool ShowsAll { get; set; }

	[ObservableProperty]
	public partial string? ToggleText { get; set; }

	public void Show(IReadOnlyList<TaskItem> tasks, string? taskRef, bool isFiltering)
	{
		matches = IsClosed ? [.. tasks.OrderByDescending(task => task.UpdatedAt)] : tasks;
		selectedRef = taskRef;
		filtering = isFiltering;
		Refresh();
	}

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
