using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Taskix.Core;
using Taskix.Mcp;

if (args is not ["mcp"])
{
	Console.Error.WriteLine("Usage: taskix mcp");
	return 1;
}

var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { Args = args });
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(new TaskixService(new Database(TaskixPaths.DatabasePath)));
builder.Services
	.AddMcpServer(options =>
	{
		options.ServerInfo = new Implementation { Name = "taskix", Version = "0.1.0" };
		options.ServerInstructions = Instructions.Text;
	})
	.WithStdioServerTransport()
	.WithTools<TaskixTools>();
await builder.Build().RunAsync();
return 0;
