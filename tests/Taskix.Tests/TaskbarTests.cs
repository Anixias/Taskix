using System.Diagnostics;
using System.Runtime.Versioning;

namespace Taskix.Tests;

public sealed class TaskbarTests : IDisposable
{
	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	[SupportedOSPlatform("windows")]
	public async Task PinningTheWindowRelaunchesThroughTheLauncher()
	{
		var launcher = Path.Combine(BuildOutputs.Folder("Taskix.Launcher"), "Taskix.Launcher.exe");
		var app = Path.Combine(BuildOutputs.Folder("Taskix.App"), "Taskix.exe");
		Assert.True(File.Exists(launcher) && File.Exists(app), $"Build {launcher} and {app} first.");
		var start = new ProcessStartInfo(app) { UseShellExecute = false };
		start.Environment["TASKIX_HOME"] = _home.Folder;
		start.Environment[AppIdentity.LauncherVariable] = launcher;
		using var process = Process.Start(start)!;
		try
		{
			var window = await MainWindow(process);
			var store = AppIdentity.ForWindow(window);
			Assert.Equal(AppIdentity.Id, AppIdentity.ReadId(store));
			Assert.Equal($"\"{launcher}\"", AppIdentity.ReadRelaunchCommand(store));
		}
		finally
		{
			process.CloseMainWindow();
			if (!process.WaitForExit(TimeSpan.FromSeconds(10)))
				process.Kill();
		}
	}

	private static async Task<nint> MainWindow(Process process)
	{
		for (var waited = 0; waited < 200; waited++)
		{
			process.Refresh();
			Assert.False(process.HasExited, $"The app exited with {(process.HasExited ? process.ExitCode : 0)}.");
			if (process.MainWindowHandle != 0)
			{
				await Task.Delay(500, TestContext.Current.CancellationToken);
				return process.MainWindowHandle;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken);
		}

		Assert.Fail("The app showed no window within 20 seconds.");
		return 0;
	}
}
