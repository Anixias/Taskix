using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Taskix.App.Controls;

public enum ColumnKind
{
	Cards,
	Empty,
	Collapsed
}

public sealed class ColumnsPanel : Panel
{
	public static readonly AttachedProperty<ColumnKind> KindProperty = AvaloniaProperty.RegisterAttached<ColumnsPanel, Control, ColumnKind>("Kind");

	public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<ColumnsPanel, double>(nameof(Spacing), 10);

	private const double MinCardsWidth = 220.0;
	private const double MaxCardsWidth = 340.0;
	private const double EmptyWidth = 140.0;
	private const double CollapsedWidth = 56.0;

	private readonly List<double> _widths = [];
	private ScrollViewer? viewer;

	static ColumnsPanel() => AffectsParentMeasure<ColumnsPanel>(KindProperty);

	public double Spacing
	{
		get => GetValue(SpacingProperty);
		set => SetValue(SpacingProperty, value);
	}

	public static ColumnKind GetKind(Control control) => control.GetValue(KindProperty);

	public static void SetKind(Control control, ColumnKind value) => control.SetValue(KindProperty, value);

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		viewer = this.FindAncestorOfType<ScrollViewer>();
		if (viewer is not null)
			viewer.PropertyChanged += ViewerChanged;
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		if (viewer is not null)
			viewer.PropertyChanged -= ViewerChanged;
		viewer = null;
		base.OnDetachedFromVisualTree(e);
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		var width = double.IsInfinity(availableSize.Width) ? viewer?.Viewport.Width ?? 0.0 : availableSize.Width;
		var gaps = Spacing * Math.Max(0, Children.Count - 1);
		var cardsWidth = GetCardsWidth(width - gaps);
		var height = 0.0;
		_widths.Clear();
		foreach (var child in Children)
		{
			var childWidth = GetWidth(GetKind(child), cardsWidth);
			_widths.Add(childWidth);
			child.Measure(new Size(childWidth, availableSize.Height));
			height = Math.Max(height, child.DesiredSize.Height);
		}

		return new Size(_widths.Sum() + gaps, double.IsInfinity(availableSize.Height) ? height : availableSize.Height);
	}
	
	private double GetCardsWidth(double width)
	{
		var count = 0;
		foreach (var child in Children)
		{
			var kind = GetKind(child);
			if (kind == ColumnKind.Cards)
				count++;
			else
				width -= GetWidth(kind, 0.0);
		}

		return Math.Floor(Math.Clamp(width / Math.Max(1, count), MinCardsWidth, MaxCardsWidth));
	}

	private static double GetWidth(ColumnKind kind, double cardsWidth) => kind switch
	{
		ColumnKind.Cards => cardsWidth,
		ColumnKind.Empty => EmptyWidth,
		_ => CollapsedWidth
	};
	
	protected override Size ArrangeOverride(Size finalSize)
	{
		var x = 0.0;
		for (var i = 0; i < Children.Count && i < _widths.Count; i++)
		{
			Children[i].Arrange(new Rect(x, 0, _widths[i], finalSize.Height));
			x += _widths[i] + Spacing;
		}

		return finalSize;
	}

	private void ViewerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == ScrollViewer.ViewportProperty)
			InvalidateMeasure();
	}
}
