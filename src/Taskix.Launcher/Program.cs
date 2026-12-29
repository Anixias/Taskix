namespace Taskix.Launcher;

internal static class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		var root = AppContext.BaseDirectory;
		return args switch
		{
			[Installer.Argument, var target] => Installer.Run(target, Environment.ProcessPath!, StartMenu.DefaultFolder),
			[Installer.Argument, var target, var shortcuts] => Installer.Run(target, Environment.ProcessPath!, shortcuts),
			["mcp", ..] or ["serve", ..] => Launch.Server(root, args),
			_ => Launch.App(root, args)
		};
	}
}
