using System.Security.Cryptography;
using System.Text;
using ModelContextProtocol.Server;

namespace Taskix.Mcp;

internal static class Actors
{
	private static readonly string _processTag = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));

	public static string Of(McpServer server)
	{
		var client = server.ClientInfo?.Name is { Length: > 0 } name ? name : "agent";
		var tag = server.SessionId is { Length: > 0 } session
			? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(session)))[..6]
			: _processTag;
		return $"{client}#{tag}";
	}
}
