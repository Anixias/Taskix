using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class ProjectEditorView : UserControl
{
	public ProjectEditorView() => AvaloniaXamlLoader.Load(this);

	private ProjectEditorViewModel? Editor => DataContext as ProjectEditorViewModel;

	private void EditLostFocus(object? sender, RoutedEventArgs e) => Editor?.CommitEdits();

	private void EditContextClicked(object? sender, RoutedEventArgs e)
	{
		if (Editor is not { } editor || this.FindControl<TextBox>("ContextBox") is not { } box)
			return;
		editor.IsEditingContext = true;
		Dispatcher.UIThread.Post(() =>
		{
			box.Focus();
			box.CaretIndex = box.Text?.Length ?? 0;
		}, DispatcherPriority.Input);
	}

	private async void AddFolderClicked(object? sender, RoutedEventArgs e)
	{
		if (Editor is not { } editor || TopLevel.GetTopLevel(this) is not { } top)
			return;
		var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Project folder" });
		if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
			editor.AddFolder(path);
	}
}
