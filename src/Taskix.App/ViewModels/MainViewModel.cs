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
	private string? loadedKey;

	public MainViewModel(
		TaskixService taskix,
		string? projectKey = null,
		IEnumerable<string>? collapsedColumns = null,
		IEnumerable<LaneKey>? collapsedLanes = null)
	{
		_taskix = taskix;
		Board = new BoardViewModel(this, taskix, collapsedLanes ?? []);
		var collapsed = collapsedColumns?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
		foreach (var state in Board.States)
			state.IsCollapsed = collapsed.Contains(EnumText.Name(state.Status));
		Review = new ReviewViewModel(this, taskix);
		History = new HistoryViewModel(taskix);
		Questions = new QuestionsViewModel(this, taskix);
		Knowledge = new KnowledgeViewModel(this, taskix);
		NewTaskTitle = "";
		seenSeq = taskix.LatestSeq();
		ReloadProjects();
		ReloadQuestionCounts();
		SelectedProject = Projects.FirstOrDefault(project => projectKey is not null && project.Project.Answers(projectKey)) ?? Projects.FirstOrDefault();
	}

	public ObservableCollection<ProjectItem> Projects { get; } = [];

	public BoardViewModel Board { get; }

	public ReviewViewModel Review { get; }

	public HistoryViewModel History { get; }

	public QuestionsViewModel Questions { get; }

	public KnowledgeViewModel Knowledge { get; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsBoardPage), nameof(IsReviewPage), nameof(IsQuestionsPage), nameof(IsHistoryPage), nameof(IsKnowledgePage))]
	public partial int PageIndex { get; set; }

	public bool IsBoardPage => PageIndex == 0;

	public bool IsReviewPage => PageIndex == 1;

	public bool IsQuestionsPage => PageIndex == 2;

	public bool IsHistoryPage => PageIndex == 3;

	public bool IsKnowledgePage => PageIndex == 4;

	[ObservableProperty]
	public partial ProjectItem? SelectedProject { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsSidePaneOpen))]
	public partial TaskDetailViewModel? Detail { get; set; }

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsSidePaneOpen))]
	public partial ProjectEditorViewModel? ProjectEditor { get; set; }

	public bool IsSidePaneOpen => Detail is not null || ProjectEditor is not null;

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
		{
			ReloadProjects();
			if (ProjectEditor is { } editor && Projects.FirstOrDefault(project => project.Project.Id == editor.Id) is { } edited)
				editor.Load(edited.Project);
			if (SelectedProject is { } renamed && renamed.Key != loadedKey)
			{
				LoadPages(renamed.Key);
				if (Detail is { } open)
					open.Load(_taskix.GetTask(open.Ref));
				return;
			}
		}

		var entriesChanged = changes.Any(change => change.Kind is ActivityKind.EntryAdded or ActivityKind.EntryRetracted or ActivityKind.ProjectCreated);
		if (entriesChanged)
			ReloadQuestionCounts();
		if (SelectedProject is { } project && changes.Any(change => change.ProjectKey == project.Key))
		{
			Board.Reload();
			Review.Load(project.Key);
			History.Apply(changes);
			if (entriesChanged)
			{
				Questions.Load(project.Key);
				Knowledge.Load(project.Key);
			}
		}

		if (Detail is { } detail && changes.Any(change => change.TaskRef is { } taskRef ? detail.Shows(taskRef) : change.Kind == ActivityKind.ProjectChanged && detail.Ref.StartsWith(change.ProjectKey + "-", StringComparison.Ordinal)))
			detail.Load(_taskix.GetTask(detail.Ref));
	}

	public void Move(string taskRef, Status status, string? region = null)
	{
		Board.KeepShown(taskRef);
		Write(taskix => taskix.UpdateTask(Actor, taskRef, new TaskChanges { Status = status, Region = region ?? "" }));
	}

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

	public List<string> CollapsedColumns => [.. Board.States.Where(state => state.IsCollapsed).Select(state => EnumText.Name(state.Status))];

	public IReadOnlyList<Region> RegionsOf(string projectKey) => _taskix.ListRegions(projectKey);

	public bool IsProjectKey(string key) => Projects.Any(project => project.Project.Answers(key));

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
	private void CloseDetail()
	{
		Detail = null;
		ProjectEditor = null;
	}

	[RelayCommand]
	private void EditProject()
	{
		if (SelectedProject is not { } project)
			return;
		Detail = null;
		ProjectEditor = new ProjectEditorViewModel(this, project.Project);
	}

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
		if (oldValue?.Project.Id == newValue?.Project.Id)
			return;
		Detail = null;
		ProjectEditor = null;
		LoadPages(newValue?.Key);
	}

	partial void OnDetailChanged(TaskDetailViewModel? value)
	{
		if (value is not null)
			ProjectEditor = null;
		Board.Select(value?.Ref);
	}

	private void LoadPages(string? key)
	{
		loadedKey = key;
		Board.Load(key);
		Review.Load(key);
		History.Load(key);
		Questions.Load(key);
		Knowledge.Load(key);
	}

	private void ReloadQuestionCounts()
	{
		var counts = _taskix.OpenQuestionCounts();
		foreach (var project in Projects)
			project.OpenQuestions = counts.GetValueOrDefault(project.Key);
	}

	private void ReloadProjects() =>
		CollectionSync.Sync(
			Projects,
			_taskix.ListProjects(),
			(item, project) => item.Project.Id == project.Id,
			project => new ProjectItem(project),
			(item, project) =>
			{
				item.Project = project;
				return item;
			});
}
