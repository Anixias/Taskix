using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.App;

internal static class Program
{
	[STAThread]
	public static void Main(string[] args)
	{
		using var instance = SingleInstance.Acquire(TaskixPaths.DatabasePath, () => Dispatcher.UIThread.Post(BringToFront));
		if (instance is null)
			return;
		Taskbar.IdentifyProcess();
		BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();

	private static void BringToFront()
	{
		if ((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is MainWindow window)
			window.BringToFront();
	}
}
