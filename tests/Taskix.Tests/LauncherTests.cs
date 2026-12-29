using System.Runtime.Versioning;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Taskix.Launcher;

namespace Taskix.Tests;

[SupportedOSPlatform("windows")]
public sealed class LauncherTests : IDisposable
{
	private readonly TestHome _home = new();

	private string Root => Path.Combine(_home.Folder, "install");

	private string Shortcuts => Path.Combine(_home.Folder, "Programs");

	public void Dispose() => _home.Dispose();

	[Fact]
	public void InstallsKeepVersionsInUseAndRemoveTheRest()
	{
		Directory.CreateDirectory(Path.Combine(Root, "bin"));
		var launcher = FakeLauncher("v1");
		var first = Install(launcher, new DateTime(2026, 12, 21, 18, 0, 0), "one");

		Assert.Equal("20261221-180000", Path.GetFileName(first));
		Assert.False(Directory.Exists(Path.Combine(Root, "bin")));
		Assert.Equal(File.ReadAllBytes(launcher), File.ReadAllBytes(Path.Combine(Root, Installer.LauncherName)));
		Assert.Equal(Path.Combine(Root, Installer.LauncherName), StartMenu.ReadTarget(StartMenu.ShortcutPath(Shortcuts)), ignoreCase: true);
		Assert.Equal(Path.Combine(first, Versions.ServerExe), Versions.Find(Root, Versions.ServerExe));

		string second;
		using (new FileStream(Path.Combine(first, Versions.ServerExe), FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			second = Install(launcher, new DateTime(2026, 12, 21, 18, 0, 0), "two");
			Assert.Equal("20261221-180000-2", Path.GetFileName(second));
			Assert.Equal([first, second], Versions.All(Root));
			Assert.Equal(Path.Combine(second, Versions.AppExe), Versions.Find(Root, Versions.AppExe));
		}

		var third = Install(launcher, new DateTime(2026, 12, 22, 9, 30, 0), "three");

		Assert.Equal([third], Versions.All(Root));
		Assert.Equal("three", File.ReadAllText(Path.Combine(third, Versions.ServerExe)));
		Assert.Empty(Directory.GetDirectories(Path.Combine(Root, "retired")));
	}

	[Fact]
	public void TheLauncherReplacesItselfOnlyWhenChanged()
	{
		var installed = Path.Combine(Root, Installer.LauncherName);
		Install(FakeLauncher("v1"), new DateTime(2026, 12, 21, 18, 0, 0), "one");
		var written = File.GetLastWriteTimeUtc(installed);

		Install(FakeLauncher("v1"), new DateTime(2026, 12, 21, 18, 5, 0), "two");
		Assert.Equal(written, File.GetLastWriteTimeUtc(installed));

		Copy(BuildOutputs.Folder("Taskix.Mcp"), Root, overwrite: true);
		var start = new System.Diagnostics.ProcessStartInfo(installed, "mcp") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
		start.Environment["TASKIX_HOME"] = _home.Folder;
		using (var running = System.Diagnostics.Process.Start(start)!)
		{
			try
			{
				Assert.False(running.WaitForExit(500), "The stand-in launcher exited instead of running.");
				Install(FakeLauncher("v2"), new DateTime(2026, 12, 21, 18, 10, 0), "three");
				Assert.Equal("v2", File.ReadAllText(installed));
				Assert.Single(Directory.GetFiles(Root, "taskix.exe.*.old"));
			}
			finally
			{
				running.Kill();
				running.WaitForExit();
			}
		}

		Install(FakeLauncher("v2"), new DateTime(2026, 12, 21, 18, 15, 0), "four");
		Assert.Empty(Directory.GetFiles(Root, "taskix.exe.*.old"));
	}

	[Fact]
	public void AnIncompleteBuildIsNotInstalled()
	{
		Directory.CreateDirectory(Path.Combine(Installer.StagedVersion(Root), "app"));

		Assert.Equal(1, Installer.Run(Root, FakeLauncher("v1"), Shortcuts));
		Assert.Contains("does not hold a complete build", File.ReadAllText(Path.Combine(Root, Installer.LogName)));
		Assert.Empty(Versions.All(Root));
	}

	[Fact]
	public async Task AgentsReachTheNewestServerThroughTheLauncher()
	{
		var cancellation = TestContext.Current.CancellationToken;
		Copy(BuildOutputs.Folder("Taskix.Launcher"), Root);
		Copy(BuildOutputs.Folder("Taskix.Mcp"), Path.Combine(Root, Versions.Folder, "20261221-180000", "server"));
		Directory.CreateDirectory(Path.Combine(Root, Versions.Folder, "20261221-170000", "server"));
		var launcher = Path.Combine(Root, "Taskix.Launcher.exe");
		Assert.True(File.Exists(launcher), $"The launcher is not built at {launcher}.");

		var transport = new StdioClientTransport(new StdioClientTransportOptions
		{
			Name = "taskix",
			Command = launcher,
			Arguments = ["mcp"],
			EnvironmentVariables = new Dictionary<string, string?> { ["TASKIX_HOME"] = _home.Folder }
		});
		await using var client = await McpClient.CreateAsync(
			transport,
			new McpClientOptions { ClientInfo = new Implementation { Name = "taskix-tests", Version = "1.0" } },
			cancellationToken: cancellation);

		Assert.Equal(McpServerTests.ToolNames.Count, (await client.ListToolsAsync(cancellationToken: cancellation)).Count);
		var created = await client.CallToolAsync(
			"create_project", new Dictionary<string, object?> { ["key"] = "VIA", ["name"] = "Through the launcher" }, cancellationToken: cancellation);
		Assert.True(created.IsError is not true);
		Assert.Equal("Through the launcher", _home.Service.GetProject("VIA").Name);
	}

	private string Install(string launcher, DateTime now, string marker)
	{
		var staged = Installer.StagedVersion(Root);
		Directory.CreateDirectory(Path.Combine(staged, "app"));
		Directory.CreateDirectory(Path.Combine(staged, "server"));
		File.WriteAllText(Path.Combine(staged, Versions.AppExe), marker);
		File.WriteAllText(Path.Combine(staged, Versions.ServerExe), marker);
		return Installer.Install(Root, launcher, Shortcuts, now, TextWriter.Null);
	}

	private string FakeLauncher(string content)
	{
		var path = Path.Combine(_home.Folder, $"launcher-{content}.exe");
		File.WriteAllText(path, content);
		return path;
	}

	private static void Copy(string source, string target, bool overwrite = false)
	{
		Directory.CreateDirectory(target);
		foreach (var file in Directory.GetFiles(source))
			File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite);
		foreach (var folder in Directory.GetDirectories(source))
			Copy(folder, Path.Combine(target, Path.GetFileName(folder)), overwrite);
	}
}
