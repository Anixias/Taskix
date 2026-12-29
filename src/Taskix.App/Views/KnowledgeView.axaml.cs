using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class KnowledgeView : UserControl
{
	public KnowledgeView() => AvaloniaXamlLoader.Load(this);

	private void RetractClicked(object? sender, RoutedEventArgs e)
	{
		if (sender is not Button { DataContext: KnowledgeCard card } button || !card.Retract())
			return;
		button.FindLogicalAncestorOfType<Popup>()?.Close();
	}
}
