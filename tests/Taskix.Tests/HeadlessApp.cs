using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

namespace Taskix.Tests;

public static class HeadlessApp
{
	private static readonly Lazy<HeadlessUnitTestSession> _session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<Taskix.App.App>()
			.UseSkia()
			.WithInterFont()
			.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

	public static Task Run(Action action) => _session.Value.Dispatch(action, TestContext.Current.CancellationToken);

	public static void Settle(Window window)
	{
		for (var i = 0; i < 3; i++)
		{
			Dispatcher.UIThread.RunJobs();
			AvaloniaHeadlessPlatform.ForceRenderTimerTick();
			window.UpdateLayout();
		}
	}
}
