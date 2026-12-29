using System.Runtime.Versioning;
using Taskix.Launcher;

namespace Taskix.Tests;

public sealed class InstallTests : IDisposable
{
	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	[SupportedOSPlatform("windows")]
	public void ShortcutPointsAtTheApp()
	{
		var folder = Path.Combine(_home.Folder, "Programs");
		var target = Path.Combine(AppContext.BaseDirectory, "Taskix.exe");

		var shortcut = StartMenu.Install(folder, target);

		Assert.Equal(StartMenu.ShortcutPath(folder), shortcut);
		Assert.True(File.Exists(shortcut));
		Assert.Equal(target, StartMenu.ReadTarget(shortcut), ignoreCase: true);
		Assert.Equal(StartMenu.AppId, StartMenu.ReadAppId(shortcut));

		StartMenu.Install(folder, target);
		Assert.Single(Directory.GetFiles(folder));
	}

	[Fact]
	[SupportedOSPlatform("windows")]
	public void TheShortcutHasNoHotkeyUnlessTheUserSetsOne()
	{
		var folder = Path.Combine(_home.Folder, "Programs");
		var target = Path.Combine(AppContext.BaseDirectory, "Taskix.exe");
		var shortcut = StartMenu.Install(folder, target);

		Assert.Equal(0, StartMenu.ReadHotkey(shortcut));

		const short chosen = (0x06 << 8) | 'K';
		StartMenu.SetHotkey(shortcut, chosen);
		StartMenu.Install(folder, target);

		Assert.Equal(chosen, StartMenu.ReadHotkey(shortcut));
	}
}
