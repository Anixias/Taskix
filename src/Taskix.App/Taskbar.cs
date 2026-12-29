using Avalonia.Controls;

namespace Taskix.App;

public static class Taskbar
{
	public static string? Launcher =>
		OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(AppIdentity.LauncherVariable) is { Length: > 0 } path && File.Exists(path) ? path : null;

	public static void IdentifyProcess()
	{
		if (OperatingSystem.IsWindows() && Launcher is not null)
			AppIdentity.UseForProcess();
	}

	public static void RelaunchThroughLauncher(Window window)
	{
		if (!OperatingSystem.IsWindows() || Launcher is not { } launcher || window.TryGetPlatformHandle()?.Handle is not { } handle || handle == 0)
			return;
		AppIdentity.SetRelaunch(AppIdentity.ForWindow(handle), launcher);
	}
}
