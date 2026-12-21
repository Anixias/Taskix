using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.App.Markdown;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, ITaskLinks
{
	public const string Actor = "user";

	private readonly TaskixService _taskix;
	private long seenSeq;

	public MainViewModel(TaskixService taskix, string? projectKey = null)
	{
		_taskix = taskix;
		Board = new BoardViewModel(taskix);
		NewTaskTitle = "";
		seenSeq = taskix.LatestSeq();
		ReloadProjects();
		SelectedProject = Projects.FirstOrDefault(project => project.Key == projectKey) ?? Projects.FirstOrDefault();
	}

	public ObservableCollection<ProjectItem> Projects { get; } = [];

	public BoardViewModel Board { get; }

	[ObservableProperty]
	public partial ProjectItem? SelectedProject { get; set; }

	[ObservableProperty]
	public partial TaskDetailViewModel? Detail { get; set; }

	[ObservableProperty]
	public partial string? Error { get; set; }

	[ObservableProperty]
	public partial string NewTaskTitle { get; set; }

	public void Poll()
	{
		var changes = _taskix.History(null, seenSeq, int.MaxValue);
		if (changes.Count == 0)
			return;
		seenSeq = changes[^1].Seq;
		if (changes.Any(change => change.Kind is ActivityKind.ProjectCreated or ActivityKind.ProjectChanged))
			ReloadProjects();
		if (SelectedProject is { } project && changes.Any(change => change.ProjectKey == project.Key))
			Board.Reload();
		if (Detail is { } detail && changes.Any(change => change.TaskRef is { } taskRef && detail.Shows(taskRef)))
			detail.Load(_taskix.GetTask(detail.Ref));
	}

	public void Move(string taskRef, Status status) =>
		Write(taskix => taskix.UpdateTask(Actor, taskRef, new TaskChanges { Status = status }));

	public ProjectFormViewModel ProjectForm { get; } = new();

	public bool Write(Action<TaskixService> action, Action<string>? onError = null)
	{
		try
		{
			action(_taskix);
			Error = null;
			Poll();
			return true;
		}
		catch (TaskixException exception)
		{
			if (onError is null)
				Error = exception.Message;
			else
				onError(exception.Message);
			return false;
		}
	}

	public bool CreateProject()
	{
		var form = ProjectForm;
		Project? created = null;
		var folders = string.IsNullOrWhiteSpace(form.Folder) ? [] : new[] { form.Folder };
		if (!Write(taskix => created = taskix.CreateProject(Actor, form.Key, form.Name, form.Description, folders), message => form.Error = message))
			return false;
		form.Reset();
		SelectedProject = Projects.FirstOrDefault(project => project.Key == created!.Key);
		return true;
	}

	public bool IsProjectKey(string key) => Projects.Any(project => project.Key == key);

	public void OpenTask(string taskRef) => Open(taskRef);

	[RelayCommand]
	public void Open(string taskRef)
	{
		TaskDetail detail;
		try
		{
			detail = _taskix.GetTask(taskRef);
		}
		catch (TaskixException exception)
		{
			Error = exception.Message;
			return;
		}

		if (SelectedProject?.Key != detail.Task.ProjectKey)
			SelectedProject = Projects.FirstOrDefault(project => project.Key == detail.Task.ProjectKey);
		if (Detail is { } open && open.Ref == detail.Task.Ref)
			open.Load(detail);
		else
			Detail = new TaskDetailViewModel(this, detail);
	}

	[RelayCommand]
	private void CloseDetail() => Detail = null;

	[RelayCommand]
	private void DismissError() => Error = null;

	[RelayCommand]
	private void CreateTask()
	{
		if (SelectedProject is not { } project || string.IsNullOrWhiteSpace(NewTaskTitle))
			return;
		TaskItem? created = null;
		if (!Write(taskix => created = taskix.CreateTask(Actor, project.Key, NewTaskTitle)))
			return;
		NewTaskTitle = "";
		Open(created!.Ref);
	}

	partial void OnSelectedProjectChanged(ProjectItem? oldValue, ProjectItem? newValue)
	{
		if (oldValue?.Key == newValue?.Key)
			return;
		Detail = null;
		Board.Load(newValue?.Key);
	}

	partial void OnDetailChanged(TaskDetailViewModel? value) => Board.Select(value?.Ref);

	private void ReloadProjects() =>
		CollectionSync.Sync(
			Projects,
			_taskix.ListProjects(),
			(item, project) => item.Key == project.Key,
			project => new ProjectItem(project),
			(item, project) =>
			{
				item.Project = project;
				return item;
			});
}
