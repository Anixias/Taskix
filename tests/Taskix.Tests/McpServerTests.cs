using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Taskix.Tests;

public sealed class McpServerTests : IDisposable
{
	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	public async Task ServesTheBoardOverStdio()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var client = await Connect(cancellation);

		var tools = (await client.ListToolsAsync(cancellationToken: cancellation)).Select(tool => tool.Name).Order();
		Assert.Equal(
			[
				"add_entry", "brief", "claim_task", "create_project", "create_task", "get_task", "history", "link_tasks",
				"list_entries", "list_projects", "list_tasks", "release_task", "retract_entry", "search", "update_project", "update_task"
			],
			tools);
		Assert.Contains("brief", client.ServerInstructions);

		await Call(client, "create_project", new() { ["key"] = "demo", ["name"] = "Demo", ["paths"] = new[] { _home.Folder } });
		await Call(client, "create_task", new() { ["project"] = _home.Folder, ["title"] = "Wire the board", ["priority"] = "HIGH", ["labels"] = new[] { "ui" } });
		var claim = await Call(client, "claim_task", new() { ["task"] = "DEMO-1" });
		await Call(client, "add_entry", new() { ["kind"] = "finding", ["body"] = "Avalonia 12 needs the new theme.", ["task"] = "DEMO-1" });
		var brief = await Call(client, "brief", new() { ["project"] = "DEMO" });
		var task = await Call(client, "get_task", new() { ["task"] = "demo-1" });

		Assert.Contains("**DEMO-1** Wire the board · in_progress · high · claimed by taskix-tests#", claim);
		Assert.Contains("You are `taskix-tests#", brief);
		Assert.Contains("Avalonia 12 needs the new theme.", brief);
		Assert.Contains("changed status: backlog → in_progress", task);

		var missing = await client.CallToolAsync("get_task", new Dictionary<string, object?> { ["task"] = "DEMO-99" }, cancellationToken: cancellation);
		var badStatus = await client.CallToolAsync(
			"update_task", new Dictionary<string, object?> { ["task"] = "DEMO-1", ["status"] = "finished" }, cancellationToken: cancellation);

		Assert.True(missing.IsError);
		Assert.Contains("No task DEMO-99.", Text(missing));
		Assert.True(badStatus.IsError);
		Assert.Contains("Use one of: backlog, ready, in_progress", Text(badStatus));
	}

	private async Task<McpClient> Connect(CancellationToken cancellation)
	{
		var server = ServerExecutable();
		Assert.True(File.Exists(server), $"The taskix server is not built at {server}.");
		var transport = new StdioClientTransport(new StdioClientTransportOptions
		{
			Name = "taskix",
			Command = server,
			Arguments = ["mcp"],
			EnvironmentVariables = new Dictionary<string, string?> { ["TASKIX_HOME"] = _home.Folder }
		});
		return await McpClient.CreateAsync(
			transport,
			new McpClientOptions { ClientInfo = new Implementation { Name = "taskix-tests", Version = "1.0" } },
			cancellationToken: cancellation);
	}

	private static async Task<string> Call(McpClient client, string tool, Dictionary<string, object?> arguments)
	{
		var result = await client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
		var text = Text(result);
		Assert.True(result.IsError is not true, $"{tool} failed: {text}");
		return text;
	}

	private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

	private static string ServerExecutable()
	{
		var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
		var configuration = output.Parent!.Name;
		var root = output;
		while (!File.Exists(Path.Combine(root.FullName, "Taskix.slnx")))
			root = root.Parent ?? throw new InvalidOperationException($"No Taskix.slnx above {AppContext.BaseDirectory}.");
		var name = OperatingSystem.IsWindows() ? "taskix.exe" : "taskix";
		return Path.Combine(root.FullName, "src", "Taskix.Mcp", "bin", configuration, output.Name, name);
	}
}
