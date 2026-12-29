using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;

namespace Taskix.Mcp;

public sealed partial class Actors(IHttpContextAccessor? http = null)
{
	public const string AgentParameter = "agent";

	private const string ReservedName = "user";

	private static readonly string _processTag = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));

	public string Of(McpServer server)
	{
		var client = server.ClientInfo?.Name is { Length: > 0 } name ? name : "agent";
		if (http?.HttpContext is not { } context)
			return $"{client}#{_processTag}";
		return context.Request.Query[AgentParameter] is [{ Length: > 0 } agent] ? agent : $"{client}#http";
	}

	public static bool IsValidName(string name) => AgentName().IsMatch(name) && !name.Equals(ReservedName, StringComparison.OrdinalIgnoreCase);

	[GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$")]
	private static partial Regex AgentName();
}
