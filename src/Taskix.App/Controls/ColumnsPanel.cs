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

	private static readonly (double Min, double Max) _cardsWidth = (220, 340);
	private static readonly (double Min, double Max) _emptyWidth = (140, 170);
	private const double CollapsedWidth = 40;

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
		var width = double.IsInfinity(availableSize.Width) ? viewer?.Viewport.Width ?? 0 : availableSize.Width;
		var kinds = Children.Select(GetKind).ToList();
		var collapsed = kinds.Count(kind => kind == ColumnKind.Collapsed);
		var weight = kinds.Sum(kind => kind == ColumnKind.Cards ? 2 : kind == ColumnKind.Empty ? 1 : 0);
		var unit = weight == 0 ? 0 : (width - Spacing * Math.Max(0, kinds.Count - 1) - collapsed * CollapsedWidth) / weight;
		_widths.Clear();
		_widths.AddRange(kinds.Select(kind => kind switch
		{
			ColumnKind.Cards => Math.Floor(Math.Clamp(2 * unit, _cardsWidth.Min, _cardsWidth.Max)),
			ColumnKind.Empty => Math.Floor(Math.Clamp(unit, _emptyWidth.Min, _emptyWidth.Max)),
			_ => CollapsedWidth
		}));

		var height = 0.0;
		for (var i = 0; i < Children.Count; i++)
		{
			Children[i].Measure(new Size(_widths[i], availableSize.Height));
			height = Math.Max(height, Children[i].DesiredSize.Height);
		}

		return new Size(_widths.Sum() + Spacing * Math.Max(0, Children.Count - 1), double.IsInfinity(availableSize.Height) ? height : availableSize.Height);
	}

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
