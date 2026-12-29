using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Taskix.App;

public sealed partial class SingleInstance : IDisposable
{
	private const int AnyProcess = -1;

	private readonly Mutex _claim;
	private readonly EventWaitHandle _activate;
	private readonly RegisteredWaitHandle _listener;

	private SingleInstance(Mutex claim, EventWaitHandle activate, Action onActivate)
	{
		_claim = claim;
		_activate = activate;
		_listener = ThreadPool.RegisterWaitForSingleObject(activate, (_, _) => onActivate(), null, Timeout.Infinite, false);
	}

	public static SingleInstance? Acquire(string boardPath, Action onActivate)
	{
		var name = Name(boardPath);
		var claim = new Mutex(false, $@"Local\{name}", out var first);
		var activate = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.activate");
		if (first)
			return new SingleInstance(claim, activate, onActivate);
		if (OperatingSystem.IsWindows())
			AllowSetForegroundWindow(AnyProcess);
		activate.Set();
		activate.Dispose();
		claim.Dispose();
		return null;
	}

	public void Dispose()
	{
		_listener.Unregister(null);
		_activate.Dispose();
		_claim.Dispose();
	}

	private static string Name(string boardPath) =>
		"Taskix." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(boardPath).ToUpperInvariant())))[..16];

	[LibraryImport("user32.dll")]
	private static partial void AllowSetForegroundWindow(int processId);
}
