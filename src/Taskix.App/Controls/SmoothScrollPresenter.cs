using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;

namespace Taskix.App.Controls;

public sealed class SmoothScrollPresenter : ScrollContentPresenter
{
	private const double NotchDistance = 100.0;
	private const double GlideSeconds = 0.07;
	private const double FirstStepSeconds = 0.01;
	private const double MinDistance = 1.0;
	
	private Vector target;
	private Vector position;
	private Vector lastOffset;
	private long? lastFrame;
	private bool isGliding;
	
	protected override Type StyleKeyOverride => typeof(ScrollContentPresenter);
	
	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		if (!isGliding || Offset != lastOffset)
			target = position = lastOffset = Offset;
		
		var notches = GetNotches(e);
		target = ClampToContent(target - notches * NotchDistance);
		e.Handled = !IsScrollChainingEnabled || HasDistance(Offset);
		if (IsWhole(notches))
			StartGliding();
		else
			JumpToTarget();
	}
	
	private static Vector GetNotches(PointerWheelEventArgs e)
	{
		var isSideways = e.KeyModifiers == KeyModifiers.Shift && e.Delta.X == 0.0;
		return isSideways ? new Vector(e.Delta.Y, 0.0) : e.Delta;
	}
	
	private Vector ClampToContent(Vector offset)
	{
		var maxX = Math.Max(0.0, Extent.Width - Viewport.Width);
		var maxY = Math.Max(0.0, Extent.Height - Viewport.Height);
		return new Vector(Math.Clamp(offset.X, 0.0, maxX), Math.Clamp(offset.Y, 0.0, maxY));
	}
	
	private bool HasDistance(Vector from) => (target - from).Length >= MinDistance;
	
	private static bool IsWhole(Vector notches) => double.IsInteger(notches.X) && double.IsInteger(notches.Y);
	
	private void JumpToTarget()
	{
		position = target;
		ScrollTo(target);
	}
	
	private void StartGliding()
	{
		if (isGliding || !HasDistance(position))
			return;
		
		isGliding = true;
		lastFrame = null;
		RequestFrame();
	}
	
	private void RequestFrame()
	{
		if (TopLevel.GetTopLevel(this) is { } topLevel)
			topLevel.RequestAnimationFrame(Glide);
		else
			isGliding = false;
	}
	
	private void Glide(TimeSpan _)
	{
		if (Offset != lastOffset)
		{
			isGliding = false;
			return;
		}
		
		var elapsed = lastFrame is { } last ? Stopwatch.GetElapsedTime(last).TotalSeconds : FirstStepSeconds;
		lastFrame = Stopwatch.GetTimestamp();
		position += (target - position) * (1.0 - Math.Exp(-elapsed / GlideSeconds));
		if (!HasDistance(position))
		{
			isGliding = false;
			JumpToTarget();
			return;
		}
		
		ScrollTo(position);
		RequestFrame();
	}
	
	private void ScrollTo(Vector offset)
	{
		var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
		var x = Math.Round(offset.X * scaling) / scaling;
		var y = Math.Round(offset.Y * scaling) / scaling;
		SetCurrentValue(OffsetProperty, new Vector(x, y));
		lastOffset = Offset;
	}
}
