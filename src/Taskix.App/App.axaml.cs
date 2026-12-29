using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.App;

public sealed class App : Application
{
	public override void Initialize() => AvaloniaXamlLoader.Load(this);

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			var state = AppState.Load(AppState.DefaultPath);
			var taskix = new TaskixService(new Database(TaskixPaths.DatabasePath));
			var main = new MainViewModel(taskix, state.Project, state.CollapsedColumns, state.CollapsedLanes);
			var window = new MainWindow { DataContext = main };
			window.UsePlacement(state, AppState.DefaultPath);
			desktop.MainWindow = window;
		}

		base.OnFrameworkInitializationCompleted();
	}
}
