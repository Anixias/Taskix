using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;

namespace Taskix.Launcher;

public static class StartMenu
{
	private const int ReadWrite = 2;

	public static string DefaultFolder => Environment.GetFolderPath(Environment.SpecialFolder.Programs);

	public static string ShortcutPath(string folder) => Path.Combine(folder, "Taskix.lnk");

	[SupportedOSPlatform("windows")]
	public static string Install(string folder, string target)
	{
		Directory.CreateDirectory(folder);
		var path = ShortcutPath(folder);
		var shell = CreateShellLink();
		try
		{
			var link = (IShellLinkW)shell;
			if (File.Exists(path))
				((IPersistFile)shell).Load(path, ReadWrite);
			link.SetPath(target);
			link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
			link.SetIconLocation(target, 0);
			link.SetDescription("Taskix");
			AppIdentity.SetId(shell);
			((IPersistFile)shell).Save(path, true);
			return path;
		}
		finally
		{
			Marshal.ReleaseComObject(shell);
		}
	}

	[SupportedOSPlatform("windows")]
	public static string ReadTarget(string shortcut)
	{
		var shell = CreateShellLink();
		try
		{
			((IPersistFile)shell).Load(shortcut, 0);
			var target = new StringBuilder(1024);
			((IShellLinkW)shell).GetPath(target, target.Capacity, 0, 0);
			return target.ToString();
		}
		finally
		{
			Marshal.ReleaseComObject(shell);
		}
	}

	public static string AppId => AppIdentity.Id;

	[SupportedOSPlatform("windows")]
	public static string? ReadAppId(string shortcut)
	{
		var shell = CreateShellLink();
		try
		{
			((IPersistFile)shell).Load(shortcut, 0);
			return AppIdentity.ReadId(shell);
		}
		finally
		{
			Marshal.ReleaseComObject(shell);
		}
	}

	[SupportedOSPlatform("windows")]
	public static short ReadHotkey(string shortcut)
	{
		var shell = CreateShellLink();
		try
		{
			((IPersistFile)shell).Load(shortcut, 0);
			((IShellLinkW)shell).GetHotkey(out var hotkey);
			return hotkey;
		}
		finally
		{
			Marshal.ReleaseComObject(shell);
		}
	}

	[SupportedOSPlatform("windows")]
	public static void SetHotkey(string shortcut, short hotkey)
	{
		var shell = CreateShellLink();
		try
		{
			((IPersistFile)shell).Load(shortcut, 0);
			((IShellLinkW)shell).SetHotkey(hotkey);
			((IPersistFile)shell).Save(shortcut, true);
		}
		finally
		{
			Marshal.ReleaseComObject(shell);
		}
	}

	[SupportedOSPlatform("windows")]
	private static object CreateShellLink() =>
		Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!)!;

	[ComImport]
	[Guid("000214F9-0000-0000-C000-000000000046")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "COM vtable slots must be declared in order even when unused.")]
	private interface IShellLinkW
	{
		void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, nint data, uint flags);

		void GetIDList(out nint list);

		void SetIDList(nint list);

		void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int length);

		void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

		void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int length);

		void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

		void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int length);

		void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

		void GetHotkey(out short hotkey);

		void SetHotkey(short hotkey);

		void GetShowCmd(out int command);

		void SetShowCmd(int command);

		void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, out int index);

		void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);

		void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);

		void Resolve(nint window, int flags);

		void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
	}
}
