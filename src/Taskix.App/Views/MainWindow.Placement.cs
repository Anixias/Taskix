using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class MainWindow
{
	private const int RestoreCommand = 9;

	private ScreenBounds? restoreBounds;
	private WindowMode restoreMode;

	public void BringToFront()
	{
		if (WindowState == WindowState.Minimized)
		{
			if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle)
				ShowWindow(handle.Handle, RestoreCommand);
			else
				WindowState = restoreMode == WindowMode.Maximized ? WindowState.Maximized : WindowState.Normal;
		}

		Show();
		Activate();
	}

	public void UsePlacement(AppState state, string path)
	{
		Restore(state.Window);
		Opened += (_, _) => RememberBounds();
		PositionChanged += (_, _) => RememberBoundsWhenSettled();
		PropertyChanged += (_, e) =>
		{
			if (e.Property == ClientSizeProperty)
				RememberBoundsWhenSettled();
			else if (e.Property == WindowStateProperty)
				RememberMode(e.GetOldValue<WindowState>(), e.GetNewValue<WindowState>());
		};
		Closing += (_, _) =>
		{
			if (WorkingAreas().Count > 0)
				state.Window = WindowPlacement.From(restoreBounds ?? CurrentBounds(), CurrentMode());
			if (DataContext is MainViewModel main)
			{
				state.Project = main.SelectedProject?.Key;
				state.CollapsedColumns = main.CollapsedColumns;
				state.CollapsedLanes = [.. main.Board.CollapsedLanes];
			}
			
			state.Save(path);
		};
	}

	private void Restore(WindowPlacement? placement)
	{
		restoreMode = WindowState == WindowState.Maximized ? WindowMode.Maximized : WindowMode.Normal;
		if (placement?.Fit(WorkingAreas()) is not { } bounds)
			return;
		var scaling = ScalingAt(bounds);
		WindowStartupLocation = WindowStartupLocation.Manual;
		Position = new PixelPoint(bounds.X, bounds.Y);
		Width = bounds.Width / scaling;
		Height = bounds.Height / scaling;
		restoreBounds = bounds;
		restoreMode = placement.Mode == WindowMode.Maximized ? WindowMode.Maximized : WindowMode.Normal;
		WindowState = placement.Mode switch
		{
			WindowMode.Maximized => WindowState.Maximized,
			WindowMode.FullScreen => WindowState.FullScreen,
			_ => WindowState.Normal
		};
	}

	private void RememberMode(WindowState previous, WindowState current)
	{
		if (previous == WindowState.FullScreen && current == WindowState.Normal && restoreMode == WindowMode.Maximized)
		{
			WindowState = WindowState.Maximized;
			return;
		}

		if (current is WindowState.Normal or WindowState.Maximized)
			restoreMode = current == WindowState.Maximized ? WindowMode.Maximized : WindowMode.Normal;
	}

	private WindowMode CurrentMode() => WindowState switch
	{
		WindowState.FullScreen => WindowMode.FullScreen,
		WindowState.Maximized => WindowMode.Maximized,
		WindowState.Minimized => restoreMode,
		_ => WindowMode.Normal
	};

	private void RememberBoundsWhenSettled() => Dispatcher.UIThread.Post(RememberBounds, DispatcherPriority.Background);

	private void RememberBounds()
	{
		if (WindowState == WindowState.Normal && IsVisible && CurrentBounds() is { Width: > 0, Height: > 0 } bounds)
			restoreBounds = bounds;
	}

	private ScreenBounds CurrentBounds()
	{
		var size = PixelSize.FromSize(ClientSize, DesktopScaling);
		return new ScreenBounds(Position.X, Position.Y, size.Width, size.Height);
	}

	private List<ScreenBounds> WorkingAreas() =>
	[
		.. Screens.All.Select(screen => new ScreenBounds(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height))
	];

	private double ScalingAt(ScreenBounds bounds) =>
		Screens.ScreenFromPoint(new PixelPoint(bounds.X, bounds.Y))?.Scaling is > 0 and var scaling ? scaling : Math.Max(DesktopScaling, 1);

	[System.Runtime.InteropServices.LibraryImport("user32.dll")]
	private static partial void ShowWindow(nint window, int command);
}
