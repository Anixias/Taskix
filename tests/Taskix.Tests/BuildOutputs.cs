namespace Taskix.Tests;

internal static class BuildOutputs
{
	public static string Folder(string project)
	{
		var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
		var configuration = output.Parent!.Name;
		var root = output;
		while (!File.Exists(Path.Combine(root.FullName, "Taskix.slnx")))
			root = root.Parent ?? throw new InvalidOperationException($"No Taskix.slnx above {AppContext.BaseDirectory}.");
		return Path.Combine(root.FullName, "src", project, "bin", configuration, output.Name);
	}
}
