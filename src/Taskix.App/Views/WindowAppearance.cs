using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Taskix.App.Views;

public static partial class WindowAppearance
{
	private static readonly IReadOnlyList<WindowTransparencyLevel> _acrylic =
		[WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None];

	public static FuncMultiValueConverter<object, IBrush> Background { get; } = new(values =>
	{
		var inputs = values.ToArray();
		var brush = inputs.ElementAtOrDefault(0) as IBrush ?? Brushes.White;
		return inputs.ElementAtOrDefault(1) is WindowTransparencyLevel level && IsBlurred(level) && brush is ISolidColorBrush solid
			? new SolidColorBrush(solid.Color, 0.8)
			: brush;
	});

	public static void Initialize(Window window)
	{
		window.TransparencyLevelHint = _acrylic;
		if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle)
			return;

		DisableNativeTransitions(handle.Handle);
		if (!ClientAreaAnimationsEnabled())
			return;

		window.Opacity = 0;
		window.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) }];
		window.Opened += (_, _) => window.Opacity = 1;
	}

	private static bool IsBlurred(WindowTransparencyLevel level) =>
		level == WindowTransparencyLevel.AcrylicBlur || level == WindowTransparencyLevel.Blur;

	private static void DisableNativeTransitions(nint hwnd)
	{
		const uint transitionsForceDisabled = 3;
		var disabled = 1;
		_ = DwmSetWindowAttribute(hwnd, transitionsForceDisabled, ref disabled, sizeof(int));
	}

	private static bool ClientAreaAnimationsEnabled()
	{
		const uint getClientAreaAnimation = 0x1042;
		return !SystemParametersInfoW(getClientAreaAnimation, 0, out var enabled, 0) || enabled != 0;
	}

	[LibraryImport("dwmapi.dll")]
	private static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, ref int value, int size);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SystemParametersInfoW(uint action, uint parameter, out int value, uint flags);
}
