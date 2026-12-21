using Microsoft.Data.Sqlite;
using Taskix.Core;

namespace Taskix.Tests;

internal sealed class TestHome : IDisposable
{
	public TestHome()
	{
		Folder = Path.Combine(Path.GetTempPath(), "taskix-tests", Guid.NewGuid().ToString("N"));
		Service = OpenService();
	}

	public string Folder { get; }

	public string DatabasePath => Path.Combine(Folder, "taskix.db");

	public TaskixService Service { get; }

	public TaskixService OpenService() => new(new Database(DatabasePath));

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();
		try
		{
			Directory.Delete(Folder, true);
		}
		catch (IOException)
		{
		}
	}
}
