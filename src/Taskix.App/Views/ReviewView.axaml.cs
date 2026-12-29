using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class ReviewView : UserControl
{
	public ReviewView() => AvaloniaXamlLoader.Load(this);

	private void SendBackClicked(object? sender, RoutedEventArgs e)
	{
		if (sender is not Button { DataContext: ReviewCard card } button || !card.SendBack())
			return;
		button.FindLogicalAncestorOfType<Popup>()?.Close();
	}
}
