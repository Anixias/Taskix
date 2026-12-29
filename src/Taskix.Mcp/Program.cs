using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Taskix.Core;
using Taskix.Mcp;

const int defaultPort = 7311;

return args switch
{
	["mcp"] => await RunStdio(),
	["serve"] => await RunHttp(defaultPort),
	["serve", "--port", var text] when int.TryParse(text, out var port) && port is > 0 and < 65536 => await RunHttp(port),
	_ => Usage()
};

static int Usage()
{
	Console.Error.WriteLine("Usage: taskix mcp | taskix serve [--port <port>]");
	return 1;
}

static async Task<int> RunStdio()
{
	var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
	builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
	builder.Logging.SetMinimumLevel(LogLevel.Warning);
	AddTaskix(builder.Services).WithStdioServerTransport();
	await builder.Build().RunAsync();
	return 0;
}

static async Task<int> RunHttp(int port)
{
	var builder = WebApplication.CreateSlimBuilder();
	builder.Logging.SetMinimumLevel(LogLevel.Warning);
	builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));
	builder.Services.AddHttpContextAccessor();
	AddTaskix(builder.Services).WithHttpTransport();
	var app = builder.Build();
	app.Use(async (context, next) =>
	{
		if (!IsLoopback(context.Request.Host.Host) || context.Request.Headers.Origin is [{ } origin] && !IsLoopbackOrigin(origin))
		{
			context.Response.StatusCode = StatusCodes.Status403Forbidden;
			return;
		}

		if (context.Request.Query[Actors.AgentParameter] is [{ } agent] && !Actors.IsValidName(agent))
		{
			context.Response.StatusCode = StatusCodes.Status400BadRequest;
			await context.Response.WriteAsync($"'{agent}' is not a valid agent name: use up to 40 letters, digits, '.', '_' or '-', not 'user'.");
			return;
		}

		await next(context);
	});
	app.MapMcp("/mcp");
	await app.StartAsync();
	Console.WriteLine($"Taskix MCP listening on http://127.0.0.1:{port}/mcp");
	await app.WaitForShutdownAsync();
	return 0;
}

static IMcpServerBuilder AddTaskix(IServiceCollection services) =>
	services
		.AddSingleton(new TaskixService(new Database(TaskixPaths.DatabasePath)))
		.AddSingleton<Actors>()
		.AddMcpServer(options =>
		{
			options.ServerInfo = new Implementation { Name = "taskix", Version = "0.3.0" };
			options.ServerInstructions = Instructions.Text;
		})
		.WithTools<TaskixTools>();

static bool IsLoopback(string host) => host is "localhost" or "127.0.0.1" or "[::1]" or "::1";

static bool IsLoopbackOrigin(string origin) => Uri.TryCreate(origin, UriKind.Absolute, out var uri) && IsLoopback(uri.Host);
