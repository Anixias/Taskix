using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Inline = Markdig.Syntax.Inlines.Inline;

namespace Taskix.App.Markdown;

public interface ITaskLinks
{
	bool IsProjectKey(string key);

	void OpenTask(string taskRef);
}

public static partial class MarkdownRenderer
{
	private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
		.UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
		.UseAutoLinks()
		.UsePipeTables()
		.UseTaskLists()
		.Build();

	public static Control Render(string markdown, ITaskLinks? links)
	{
		var document = Markdig.Markdown.Parse(markdown, _pipeline);
		return Blocks(document, links);
	}

	public static string Escape(string text) => MarkdownSpecial().Replace(text, @"\$0");

	public static void RenderInline(InlineCollection target, string markdown)
	{
		target.Clear();
		var document = Markdig.Markdown.Parse(markdown, _pipeline);
		if (document.Count == 1 && document[0] is LeafBlock { Inline: { } inline } and (ParagraphBlock or HeadingBlock))
			AddInlines(target, inline, null);
		else
			target.Add(new Run(markdown));
	}

	private static StackPanel Blocks(ContainerBlock container, ITaskLinks? links)
	{
		var panel = new StackPanel { Spacing = 8 };
		foreach (var block in container)
			panel.Children.Add(Block(block, links));
		return panel;
	}

	private static Control Block(Block block, ITaskLinks? links) => block switch
	{
		HeadingBlock heading => Text(heading, links, $"h{Math.Min(heading.Level, 3)}"),
		ParagraphBlock paragraph => Text(paragraph, links),
		ListBlock list => List(list, links),
		QuoteBlock quote => new Border { Classes = { "quote" }, Child = Blocks(quote, links) },
		Table table => Table(table, links),
		CodeBlock code => CodeBlock(code),
		ThematicBreakBlock => new Separator(),
		ContainerBlock container => Blocks(container, links),
		LeafBlock leaf => new SelectableTextBlock { Text = leaf.Lines.ToString(), TextWrapping = TextWrapping.Wrap },
		_ => new Panel()
	};

	private static SelectableTextBlock Text(LeafBlock block, ITaskLinks? links, string? style = null)
	{
		var text = new SelectableTextBlock { Classes = { "markdown" } };
		if (style is not null)
			text.Classes.Add(style);
		if (block.Inline is { } inline)
			AddInlines(text.Inlines!, inline, links);
		return text;
	}

	private static StackPanel List(ListBlock list, ITaskLinks? links)
	{
		var panel = new StackPanel { Spacing = 4 };
		var number = list.IsOrdered && int.TryParse(list.OrderedStart, out var start) ? start : 1;
		foreach (var item in list.OfType<ListItemBlock>())
		{
			var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
			row.Children.Add(new TextBlock { Classes = { "listMarker" }, Text = list.IsOrdered ? $"{number++}." : "•" });
			var body = Blocks(item, links);
			body.Spacing = 4;
			Grid.SetColumn(body, 1);
			row.Children.Add(body);
			panel.Children.Add(row);
		}

		return panel;
	}

	private static Control Table(Table table, ITaskLinks? links)
	{
		var grid = new Grid();
		var rows = table.OfType<TableRow>().ToList();
		var columns = rows.Count == 0 ? 0 : rows.Max(row => row.Count);
		for (var c = 0; c < columns; c++)
			grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
		for (var r = 0; r < rows.Count; r++)
		{
			grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			for (var c = 0; c < rows[r].Count; c++)
			{
				var cell = new Border { Classes = { "tableCell" }, Child = Blocks((TableCell)rows[r][c], links) };
				if (rows[r].IsHeader)
					cell.Classes.Add("header");
				Grid.SetRow(cell, r);
				Grid.SetColumn(cell, c);
				grid.Children.Add(cell);
			}
		}

		return new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = grid };
	}

	private static Border CodeBlock(CodeBlock code) =>
		new()
		{
			Classes = { "codeBlock" },
			Child = new ScrollViewer
			{
				HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
				Content = new SelectableTextBlock { Classes = { "code" }, Text = code.Lines.ToString().TrimEnd() }
			}
		};

	private static void AddInlines(InlineCollection target, ContainerInline container, ITaskLinks? links)
	{
		foreach (var inline in container)
			AddInline(target, inline, links);
	}

	private static void AddInline(InlineCollection target, Inline inline, ITaskLinks? links)
	{
		switch (inline)
		{
			case LiteralInline literal:
				AddText(target, literal.Content.ToString(), links);
				break;
			case CodeInline code:
				target.Add(new Run(code.Content) { Classes = { "code" } });
				break;
			case EmphasisInline emphasis:
				var span = new Span { Classes = { Emphasis(emphasis) } };
				AddInlines(span.Inlines, emphasis, links);
				target.Add(span);
				break;
			case LinkInline { IsImage: false } link:
				target.Add(Link(link.FirstChild is null ? link.Url ?? "" : Plain(link), link.Url, links));
				break;
			case AutolinkInline autolink:
				target.Add(Link(autolink.Url, autolink.IsEmail ? $"mailto:{autolink.Url}" : autolink.Url, links));
				break;
			case TaskList task:
				target.Add(new Run(task.Checked ? "☑ " : "☐ "));
				break;
			case LineBreakInline lineBreak:
				target.Add(lineBreak.IsHard ? new LineBreak() : new Run(" "));
				break;
			case HtmlEntityInline entity:
				target.Add(new Run(entity.Transcoded.ToString()));
				break;
			case HtmlInline html:
				target.Add(new Run(html.Tag));
				break;
			case ContainerInline nested:
				AddInlines(target, nested, links);
				break;
		}
	}

	private static string Emphasis(EmphasisInline emphasis) => emphasis.DelimiterChar switch
	{
		'~' => "strike",
		_ => emphasis.DelimiterCount >= 2 ? "strong" : "em"
	};

	private static void AddText(InlineCollection target, string text, ITaskLinks? links)
	{
		var position = 0;
		if (links is not null)
		{
			foreach (Match match in TaskRef().Matches(text))
			{
				if (!links.IsProjectKey(match.Groups[1].Value))
					continue;
				if (match.Index > position)
					target.Add(new Run(text[position..match.Index]));
				target.Add(TaskLink(match.Value, links));
				position = match.Index + match.Length;
			}
		}

		if (position < text.Length)
			target.Add(new Run(text[position..]));
	}

	private static InlineUIContainer Link(string text, string? url, ITaskLinks? links)
	{
		if (url is not null && links is not null && TaskRef().Match(url) is { Success: true } match && match.Value == url && links.IsProjectKey(match.Groups[1].Value))
			return TaskLink(url, links);
		var button = new HyperlinkButton { Classes = { "markdownLink" }, Content = text };
		if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
		{
			button.NavigateUri = uri;
			ToolTip.SetTip(button, url);
		}

		return Inline(button);
	}

	private static InlineUIContainer TaskLink(string taskRef, ITaskLinks links) =>
		Inline(new HyperlinkButton
		{
			Classes = { "markdownLink" },
			Content = taskRef,
			Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => links.OpenTask(taskRef))
		});

	private static InlineUIContainer Inline(Control control) => new(control) { BaselineAlignment = BaselineAlignment.TextBottom };

	private static string Plain(ContainerInline container) =>
		string.Concat(container.Descendants<Inline>().Select(inline => inline switch
		{
			LiteralInline literal => literal.Content.ToString(),
			CodeInline code => code.Content,
			_ => ""
		}));

	[GeneratedRegex(@"[\\`*_{}\[\]()#+\-.!|<>~]")]
	private static partial Regex MarkdownSpecial();

	[GeneratedRegex(@"\b([A-Z][A-Z0-9]{1,9})-(\d+)\b")]
	private static partial Regex TaskRef();
}
