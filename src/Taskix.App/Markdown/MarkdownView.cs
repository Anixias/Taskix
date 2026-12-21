using Avalonia;
using Avalonia.Controls;

namespace Taskix.App.Markdown;

public sealed class MarkdownView : Decorator
{
	public static readonly StyledProperty<string?> MarkdownProperty = AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

	public static readonly AttachedProperty<ITaskLinks?> TaskLinksProperty =
		AvaloniaProperty.RegisterAttached<MarkdownView, Control, ITaskLinks?>("TaskLinks", inherits: true);

	static MarkdownView()
	{
		MarkdownProperty.Changed.AddClassHandler<MarkdownView>((view, _) => view.Rebuild());
		TaskLinksProperty.Changed.AddClassHandler<MarkdownView>((view, _) => view.Rebuild());
	}

	public string? Markdown
	{
		get => GetValue(MarkdownProperty);
		set => SetValue(MarkdownProperty, value);
	}

	public static ITaskLinks? GetTaskLinks(Control control) => control.GetValue(TaskLinksProperty);

	public static void SetTaskLinks(Control control, ITaskLinks? value) => control.SetValue(TaskLinksProperty, value);

	private void Rebuild() => Child = string.IsNullOrWhiteSpace(Markdown) ? null : MarkdownRenderer.Render(Markdown, GetTaskLinks(this));
}

public sealed class MarkdownText : TextBlock
{
	public static readonly StyledProperty<string?> MarkdownProperty = AvaloniaProperty.Register<MarkdownText, string?>(nameof(Markdown));

	static MarkdownText()
	{
		MarkdownProperty.Changed.AddClassHandler<MarkdownText>((text, _) => MarkdownRenderer.RenderInline(text.Inlines!, text.Markdown ?? ""));
	}

	public string? Markdown
	{
		get => GetValue(MarkdownProperty);
		set => SetValue(MarkdownProperty, value);
	}

	protected override Type StyleKeyOverride => typeof(TextBlock);
}
