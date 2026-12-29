using CommunityToolkit.Mvvm.ComponentModel;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class ProjectItem : ObservableObject
{
	public ProjectItem(Project project) => Project = project;

	public string Key => Project.Key;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(Key))]
	public partial Project Project { get; set; }

	[ObservableProperty]
	public partial int OpenQuestions { get; set; }

	public override string ToString() => $"{Project.Key} {Project.Name}";
}
