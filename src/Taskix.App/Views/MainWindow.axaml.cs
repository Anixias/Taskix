using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class MainWindow : Window
{
	private DispatcherTimer? poller;

	public MainWindow()
	{
		AvaloniaXamlLoader.Load(this);
		WindowAppearance.Initialize(this);
		Opened += (_, _) =>
		{
			Taskbar.RelaunchThroughLauncher(this);
			poller = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) => (DataContext as MainViewModel)?.Poll());
			poller.Start();
		};
		Closed += (_, _) => poller?.Stop();
	}

	private void CreateProjectClicked(object? sender, RoutedEventArgs e)
	{
		if ((DataContext as MainViewModel)?.CreateProject() == true)
			this.FindControl<Button>("NewProjectButton")?.Flyout?.Hide();
	}

	private void CreateRegionClicked(object? sender, RoutedEventArgs e)
	{
		if ((DataContext as MainViewModel)?.Board.CreateRegion() == true)
			this.FindControl<Button>("NewRegionButton")?.Flyout?.Hide();
	}

	private async void BrowseFolderClicked(object? sender, RoutedEventArgs e)
	{
		if (DataContext is not MainViewModel main)
			return;
		var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Project folder" });
		if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
			main.ProjectForm.Folder = path;
	}

	private void TitleBarPressed(object? sender, PointerPressedEventArgs e)
	{
		if (!ReferenceEquals(e.Source, sender) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
			return;
		if (e.ClickCount == 2)
		{
			WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
			e.Handled = true;
			return;
		}

		BeginMoveDrag(e);
	}
}
