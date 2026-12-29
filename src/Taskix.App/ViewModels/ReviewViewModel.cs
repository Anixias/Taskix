using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed class ReviewViewModel(MainViewModel main, TaskixService taskix)
{
	public ObservableCollection<ReviewCard> Cards { get; } = [];

	public void Load(string? key)
	{
		var details = key is null
			? []
			: taskix.ListTasks(key, new TaskQuery { Statuses = [Status.Review], Limit = int.MaxValue }).Select(task => taskix.GetTask(task.Ref)).ToList();
		CollectionSync.Sync(
			Cards,
			details,
			(card, detail) => card.Task.Ref == detail.Task.Ref,
			detail => new ReviewCard(main, detail),
			(card, detail) =>
			{
				card.Load(detail);
				return card;
			});
	}
}

public sealed partial class ReviewCard : ObservableObject
{
	private readonly MainViewModel _main;

	public ReviewCard(MainViewModel main, TaskDetail detail)
	{
		_main = main;
		Comment = "";
		Load(detail);
	}

	[ObservableProperty]
	public partial TaskItem Task { get; set; }

	[ObservableProperty]
	public partial DateTimeOffset Since { get; set; }

	[ObservableProperty]
	public partial string? SubmittedBy { get; set; }

	[ObservableProperty]
	public partial string Comment { get; set; }

	[MemberNotNull(nameof(Task))]
	public void Load(TaskDetail detail)
	{
		Task = detail.Task;
		Since = detail.StatusSince;
		SubmittedBy = detail.History.LastOrDefault(item => item is { Kind: ActivityKind.TaskChanged, Field: "status" })?.Actor;
	}

	public bool SendBack()
	{
		if (string.IsNullOrWhiteSpace(Comment))
			return false;
		var sent = _main.Write(taskix => taskix.SendBack(MainViewModel.Actor, Task.Ref, Comment));
		if (sent)
			Comment = "";
		return sent;
	}

	[RelayCommand]
	private void Approve() => _main.Write(taskix => taskix.UpdateTask(MainViewModel.Actor, Task.Ref, new TaskChanges { Status = Status.Done }));
}
