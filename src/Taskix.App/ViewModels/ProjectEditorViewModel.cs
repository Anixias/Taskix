using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class ProjectEditorViewModel : ObservableObject
{
	private readonly MainViewModel _main;
	private Project project;

	public ProjectEditorViewModel(MainViewModel main, Project project)
	{
		_main = main;
		this.project = project;
		Key = "";
		Name = "";
		Context = "";
		Formerly = "";
		Load(project);
	}

	public long Id => project.Id;

	public ObservableCollection<string> Folders { get; } = [];

	[ObservableProperty]
	public partial string Key { get; set; }

	[ObservableProperty]
	public partial string Name { get; set; }

	[ObservableProperty]
	public partial string Context { get; set; }

	[ObservableProperty]
	public partial string Formerly { get; set; }

	[ObservableProperty]
	public partial bool IsEditingContext { get; set; }

	[ObservableProperty]
	public partial string? Error { get; set; }

	public void Load(Project loaded)
	{
		project = loaded;
		Key = loaded.Key;
		Name = loaded.Name;
		if (!IsEditingContext)
			Context = loaded.Description;
		CollectionSync.Sync(Folders, loaded.Paths, (item, path) => item == path, path => path, (item, _) => item);
		Formerly = loaded.Aliases.Count == 0 ? "" : $"Formerly {string.Join(", ", loaded.Aliases)}";
	}

	public void AddFolder(string path) => Update(taskix => taskix.UpdateProject(MainViewModel.Actor, project.Key, addPaths: [path]));

	[RelayCommand]
	public void CommitEdits()
	{
		IsEditingContext = false;
		var key = Key.Trim().Equals(project.Key, StringComparison.OrdinalIgnoreCase) ? null : Key;
		var name = Name.Trim() == project.Name ? null : Name;
		var context = Context.Trim() == project.Description ? null : Context;
		if (key is not null || name is not null || context is not null)
			Update(taskix => taskix.UpdateProject(MainViewModel.Actor, project.Key, name, context, key: key));
	}

	[RelayCommand]
	private void CancelEdits()
	{
		IsEditingContext = false;
		Load(project);
	}

	[RelayCommand]
	private void RemoveFolder(string path) => Update(taskix => taskix.UpdateProject(MainViewModel.Actor, project.Key, removePaths: [path]));

	private void Update(Action<TaskixService> action)
	{
		if (_main.Write(action, message => Error = message))
			Error = null;
		else
			Load(project);
	}
}
