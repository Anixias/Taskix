using System.Diagnostics;

namespace Taskix.Launcher;

public static class Launch
{
	public const int NoVersion = 2;

	public static int App(string root, IEnumerable<string> arguments)
	{
		if (Versions.Find(root, Versions.AppExe) is not { } app)
			return NoVersion;
		var start = new ProcessStartInfo(app) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app)! };
		if (Environment.ProcessPath is { } launcher)
			start.Environment[AppIdentity.LauncherVariable] = launcher;
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		Process.Start(start)?.Dispose();
		return 0;
	}

	public static int Server(string root, IEnumerable<string> arguments)
	{
		if (Versions.Find(root, Versions.ServerExe) is not { } server)
			return NoVersion;
		var start = new ProcessStartInfo(server)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		};
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		var process = Process.Start(start)!;
		_ = ForwardInput(Console.OpenStandardInput(), process.StandardInput);
		using var output = Console.OpenStandardOutput();
		using var error = Console.OpenStandardError();
		var outputs = Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(output), process.StandardError.BaseStream.CopyToAsync(error));
		process.WaitForExit();
		outputs.Wait();
		return process.ExitCode;
	}

	private static async Task ForwardInput(Stream input, StreamWriter server)
	{
		await input.CopyToAsync(server.BaseStream);
		server.Close();
	}
}
