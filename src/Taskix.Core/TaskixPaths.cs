namespace Taskix.Core;

public static class TaskixPaths
{
	public static string Home =>
		Environment.GetEnvironmentVariable("TASKIX_HOME") is { Length: > 0 } home
			? home
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".taskix");

	public static string DatabasePath => Path.Combine(Home, "taskix.db");
}
