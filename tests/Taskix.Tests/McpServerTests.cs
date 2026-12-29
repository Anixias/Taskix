using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Taskix.Tests;

public sealed class McpServerTests : IDisposable
{
	public static readonly IReadOnlyList<string> ToolNames =
	[
		"add_entry", "brief", "claim_task", "create_project", "create_region", "create_task", "get_task", "history", "link_tasks",
		"list_entries", "list_projects", "list_tasks", "release_task", "retract_entry", "search", "submit_for_review", "update_project", "update_region", "update_task"
	];

	private static readonly HttpClient _http = new();

	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	public async Task ServesTheBoardOverStdio()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var client = await Connect(cancellation);

		var tools = (await client.ListToolsAsync(cancellationToken: cancellation)).Select(tool => tool.Name).Order();
		Assert.Equal(ToolNames, tools);
		Assert.Contains("brief", client.ServerInstructions);

		await Call(client, "create_project", new() { ["key"] = "demo", ["name"] = "Demo", ["paths"] = new[] { _home.Folder } });
		await Call(client, "create_task", new() { ["project"] = _home.Folder, ["title"] = "Wire the board", ["priority"] = "HIGH", ["labels"] = new[] { "ui" } });
		var claim = await Call(client, "claim_task", new() { ["task"] = "DEMO-1", ["session"] = "claude://claude.ai/epitaxy/local_test" });
		await Call(client, "add_entry", new() { ["kind"] = "finding", ["body"] = "Avalonia 12 needs the new theme.", ["task"] = "DEMO-1" });
		var brief = await Call(client, "brief", new() { ["project"] = "DEMO" });
		var task = await Call(client, "get_task", new() { ["task"] = "demo-1" });

		Assert.Contains("**DEMO-1** Wire the board · in_progress · high · claimed by taskix-tests#", claim);
		Assert.Contains("You are `taskix-tests#", brief);
		Assert.Contains("Avalonia 12 needs the new theme.", brief);
		Assert.Contains("changed status: backlog → in_progress", task);
		Assert.Contains("session: claude://claude.ai/epitaxy/local_test", task);

		var submitted = await Call(client, "submit_for_review", new() { ["task"] = "DEMO-1", ["summary"] = "Wired the board to `TaskixService`." });
		var reviewed = await Call(client, "get_task", new() { ["task"] = "DEMO-1" });
		Assert.Contains("**DEMO-1** Wire the board · review · high · [ui]", submitted);
		Assert.Contains("## Summary\nWired the board to `TaskixService`.", reviewed.ReplaceLineEndings("\n"));

		_home.Service.SendBack("user", "DEMO-1", "Wire the filter too.\nAnd the badge.");
		var returned = (await Call(client, "brief", new() { ["project"] = "DEMO" })).ReplaceLineEndings("\n");
		Assert.Contains("## Sent back\n- **DEMO-1** Wire the board · ready · high · [ui] · sent back by user, ", returned);
		Assert.Contains("\n  > Wire the filter too.\n  > And the badge.\n", returned);

		var region = await Call(client, "create_region", new() { ["project"] = "DEMO", ["name"] = "Metaprogramming", ["description"] = "Macros and **quotes**." });
		await Call(client, "create_task", new() { ["project"] = "DEMO", ["title"] = "Quote syntax", ["region"] = "metaprogramming", ["status"] = "ready" });
		await Call(client, "update_task", new() { ["task"] = "DEMO-1", ["region"] = "Metaprogramming" });
		var inRegion = await Call(client, "list_tasks", new() { ["project"] = "DEMO", ["region"] = "Metaprogramming" });
		var regionBrief = (await Call(client, "brief", new() { ["project"] = "DEMO" })).ReplaceLineEndings("\n");
		var deleted = await Call(client, "update_region", new() { ["project"] = "DEMO", ["region"] = "Metaprogramming", ["delete"] = true });
		Assert.Equal("**Metaprogramming**: Macros and **quotes**.", region);
		Assert.Contains("**DEMO-2** Quote syntax · ready · region Metaprogramming", inRegion);
		Assert.Contains("**DEMO-1** Wire the board", inRegion);
		Assert.Contains("## Regions\n- **Metaprogramming**: Macros and **quotes**.\n", regionBrief);
		Assert.Equal("Deleted region Metaprogramming.", deleted);
		Assert.Null(_home.Service.GetTaskItem("DEMO-2").Region);

		var missing = await client.CallToolAsync("get_task", new Dictionary<string, object?> { ["task"] = "DEMO-99" }, cancellationToken: cancellation);
		var badStatus = await client.CallToolAsync(
			"update_task", new Dictionary<string, object?> { ["task"] = "DEMO-1", ["status"] = "finished" }, cancellationToken: cancellation);

		Assert.True(missing.IsError);
		Assert.Contains("No task DEMO-99.", Text(missing));
		Assert.True(badStatus.IsError);
		Assert.Contains("Use one of: backlog, ready, in_progress", Text(badStatus));
	}

	[Fact]
	public async Task ServesTheBoardOverHttpToLocalClientsOnly()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var port = FreePort();
		using var server = StartServer("serve", "--port", port.ToString());
		var ready = await server.StandardOutput.ReadLineAsync(cancellation).AsTask().WaitAsync(TimeSpan.FromSeconds(30), cancellation);
		Assert.True(ready?.Contains($"127.0.0.1:{port}/mcp") == true, $"The server did not start: {ready} {await ReadErrors(server)}");
		try
		{
			var endpoint = new Uri($"http://127.0.0.1:{port}/mcp");
			await using var first = await ConnectHttp(endpoint, cancellation);
			await using var second = await ConnectHttp(endpoint, cancellation);

			Assert.Equal(ToolNames.Count, (await first.ListToolsAsync(cancellationToken: cancellation)).Count);
			await Call(first, "create_project", new() { ["key"] = "web", ["name"] = "Web" });
			var firstBrief = await Call(first, "brief", new() { ["project"] = "WEB" });
			var secondBrief = await Call(second, "brief", new() { ["project"] = "WEB" });
			Assert.Contains("You are `taskix-tests#", firstBrief);
			Assert.Contains("You are `taskix-tests#", secondBrief);

			var foreignOrigin = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent("{}") };
			foreignOrigin.Headers.Add("Origin", "https://example.com");
			var foreignHost = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent("{}") };
			foreignHost.Headers.Host = "example.com";
			Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await _http.SendAsync(foreignOrigin, cancellation)).StatusCode);
			Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await _http.SendAsync(foreignHost, cancellation)).StatusCode);
		}
		finally
		{
			server.Kill(true);
		}
	}

	[Fact]
	public async Task HttpAgentsAreNamedByTheEndpointUrl()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var port = FreePort();
		using var server = StartServer("serve", "--port", port.ToString());
		var ready = await server.StandardOutput.ReadLineAsync(cancellation).AsTask().WaitAsync(TimeSpan.FromSeconds(30), cancellation);
		Assert.True(ready?.Contains($"127.0.0.1:{port}/mcp") == true, $"The server did not start: {ready} {await ReadErrors(server)}");
		try
		{
			var endpoint = $"http://127.0.0.1:{port}/mcp";
			await using var alpha = await ConnectHttp(new Uri($"{endpoint}?agent=alpha"), cancellation);
			await using var beta = await ConnectHttp(new Uri($"{endpoint}?agent=beta.2"), cancellation);
			await using var anonymous = await ConnectHttp(new Uri(endpoint), cancellation);
			await Call(alpha, "create_project", new() { ["key"] = "web", ["name"] = "Web" });
			await Call(alpha, "create_task", new() { ["project"] = "WEB", ["title"] = "Shared work" });
			await Call(alpha, "claim_task", new() { ["task"] = "WEB-1" });

			Assert.Equal("alpha", Actor(await Call(alpha, "brief", new() { ["project"] = "WEB" })));
			Assert.Equal("beta.2", Actor(await Call(beta, "brief", new() { ["project"] = "WEB" })));
			Assert.Equal("taskix-tests#http", Actor(await Call(anonymous, "brief", new() { ["project"] = "WEB" })));
			var conflict = await beta.CallToolAsync("claim_task", new Dictionary<string, object?> { ["task"] = "WEB-1" }, cancellationToken: cancellation);
			Assert.True(conflict.IsError);
			Assert.Contains("claimed by alpha", Text(conflict));

			foreach (var name in new[] { "user", "two%20words", "", new string('a', 41) })
			{
				var response = await _http.PostAsync($"{endpoint}?agent={name}", new StringContent("{}"), cancellation);
				Assert.True(response.StatusCode == System.Net.HttpStatusCode.BadRequest, $"'{name}' gave {response.StatusCode}");
			}
		}
		finally
		{
			server.Kill(true);
		}
	}

	private System.Diagnostics.Process StartServer(params string[] arguments)
	{
		var server = ServerExecutable();
		Assert.True(File.Exists(server), $"The taskix server is not built at {server}.");
		var start = new System.Diagnostics.ProcessStartInfo(server) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
		foreach (var argument in arguments)
			start.ArgumentList.Add(argument);
		start.Environment["TASKIX_HOME"] = _home.Folder;
		return System.Diagnostics.Process.Start(start)!;
	}

	private static async Task<string> ReadErrors(System.Diagnostics.Process process)
	{
		if (!process.HasExited)
			return "";
		return await process.StandardError.ReadToEndAsync();
	}

	private static async Task<McpClient> ConnectHttp(Uri endpoint, CancellationToken cancellation) =>
		await McpClient.CreateAsync(
			new HttpClientTransport(new HttpClientTransportOptions { Endpoint = endpoint }),
			new McpClientOptions { ClientInfo = new Implementation { Name = "taskix-tests", Version = "1.0" } },
			cancellationToken: cancellation);

	private static string Actor(string brief) => brief.Split('`')[1];

	private static int FreePort()
	{
		var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		listener.Start();
		var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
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

	private static string ServerExecutable() => Path.Combine(BuildOutputs.Folder("Taskix.Mcp"), OperatingSystem.IsWindows() ? "taskix.exe" : "taskix");
}
