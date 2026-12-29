using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Taskix.App.ViewModels;

public sealed partial class ProjectFormViewModel : ObservableObject
{
	public ProjectFormViewModel() => Reset();

	[ObservableProperty]
	public partial string Key { get; set; }

	[ObservableProperty]
	public partial string Name { get; set; }

	[ObservableProperty]
	public partial string Description { get; set; }

	[ObservableProperty]
	public partial string Folder { get; set; }

	[ObservableProperty]
	public partial string? Error { get; set; }

	[MemberNotNull(nameof(Key), nameof(Name), nameof(Description), nameof(Folder))]
	public void Reset()
	{
		Key = "";
		Name = "";
		Description = "";
		Folder = "";
		Error = null;
	}
}
