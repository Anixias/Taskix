using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Taskix.App.Views;

public sealed partial class HistoryView : UserControl
{
	public HistoryView() => AvaloniaXamlLoader.Load(this);
}
