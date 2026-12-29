using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Taskix;

internal static partial class AppIdentity
{
	public const string Id = "Taskix.Desktop";
	public const string LauncherVariable = "TASKIX_LAUNCHER";

	private const ushort WideString = 31;
	private const uint RelaunchCommand = 2;
	private const uint RelaunchIcon = 3;
	private const uint RelaunchName = 4;
	private const uint AppId = 5;

	private static readonly Guid _appUserModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
	private static readonly Guid _propertyStoreId = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

	[SupportedOSPlatform("windows")]
	public static void SetId(object propertyStore) => Write(propertyStore, (AppId, Id));

	[SupportedOSPlatform("windows")]
	public static void SetRelaunch(object propertyStore, string launcher) =>
		Write(propertyStore, (AppId, Id), (RelaunchCommand, $"\"{launcher}\""), (RelaunchName, "Taskix"), (RelaunchIcon, $"{launcher},0"));

	[SupportedOSPlatform("windows")]
	public static string? ReadId(object propertyStore) => Read(propertyStore, AppId);

	[SupportedOSPlatform("windows")]
	public static string? ReadRelaunchCommand(object propertyStore) => Read(propertyStore, RelaunchCommand);

	[SupportedOSPlatform("windows")]
	public static object ForWindow(nint window)
	{
		var iid = _propertyStoreId;
		Marshal.ThrowExceptionForHR(GetPropertyStoreForWindow(window, ref iid, out var store));
		try
		{
			return Marshal.GetObjectForIUnknown(store);
		}
		finally
		{
			Marshal.Release(store);
		}
	}

	[SupportedOSPlatform("windows")]
	public static void UseForProcess() => Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(Id));

	[SupportedOSPlatform("windows")]
	private static void Write(object propertyStore, params (uint Property, string Value)[] values)
	{
		var store = (IPropertyStore)propertyStore;
		foreach (var (property, value) in values)
		{
			var key = new PropertyKey(_appUserModel, property);
			var variant = new PropVariant { Type = WideString, Value = Marshal.StringToCoTaskMemUni(value) };
			try
			{
				store.SetValue(ref key, ref variant);
			}
			finally
			{
				Marshal.FreeCoTaskMem(variant.Value);
			}
		}

		store.Commit();
	}

	[SupportedOSPlatform("windows")]
	private static string? Read(object propertyStore, uint property)
	{
		var key = new PropertyKey(_appUserModel, property);
		((IPropertyStore)propertyStore).GetValue(ref key, out var variant);
		if (variant.Type != WideString)
			return null;
		try
		{
			return Marshal.PtrToStringUni(variant.Value);
		}
		finally
		{
			Marshal.FreeCoTaskMem(variant.Value);
		}
	}

	[LibraryImport("shell32.dll", EntryPoint = "SHGetPropertyStoreForWindow")]
	private static partial int GetPropertyStoreForWindow(nint window, ref Guid iid, out nint store);

	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial int SetCurrentProcessExplicitAppUserModelID(string id);

	[StructLayout(LayoutKind.Sequential)]
	private struct PropertyKey(Guid formatId, uint propertyId)
	{
		public Guid FormatId = formatId;
		public uint PropertyId = propertyId;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct PropVariant
	{
		public ushort Type;
		public ushort Reserved1;
		public ushort Reserved2;
		public ushort Reserved3;
		public nint Value;
		public nint Extra;
	}

	[ComImport]
	[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IPropertyStore
	{
		void GetCount(out uint count);

		void GetAt(uint index, out PropertyKey key);

		void GetValue(ref PropertyKey key, out PropVariant value);

		void SetValue(ref PropertyKey key, ref PropVariant value);

		void Commit();
	}
}
