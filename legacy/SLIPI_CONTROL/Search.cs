using System.Windows;
using System.Windows.Controls;
namespace SlipiControl;

public partial class MainWindow
{
    record Hit(string Title, TabItem Tab, FrameworkElement Element)
    {
        public override string ToString() => $"{Title}  ·  {Tab.Header}";
    }
    List<Hit> index;

    void Walk(object node, TabItem tab)
    {
        var text = node is TextBlock block ? block.Text : node is Button button ? button.Content as string : null;
        if (text is { Length: > 3 and < 60 }) index.Add(new Hit(text, tab, (FrameworkElement)node));
        if (node is DependencyObject parent)
            foreach (var child in LogicalTreeHelper.GetChildren(parent)) Walk(child, tab);
    }

    TabItem FindTab(string header)
    {
        foreach (TabItem root in Tabs.Items)
        {
            if ((root.Header as string) == header || (root.Header as string) == Tr.T(header)) return root;
            var found = FindNested(root.Content, header);
            if (found != null) return root;
        }
        return null;
    }

    static TabItem FindNested(object node, string header)
    {
        if (node is not TabControl control) return null;
        foreach (TabItem item in control.Items)
        {
            if ((item.Header as string) == header || (item.Header as string) == Tr.T(header)) return item;
            var nested = FindNested(item.Content, header);
            if (nested != null) return nested;
        }
        return null;
    }

    void Find(object s, TextChangedEventArgs e)
    {
        if (index == null)
        {
            index = new();
            foreach (TabItem tab in Tabs.Items) Walk(tab.Content, tab);
            var vm = (MainViewModel)DataContext;
            foreach (var (list, header) in new[] { (vm.Tweaks, "Оптимизация"), (vm.Customs, "Персонализация") })
            {
                var tab = FindTab(header);
                if (tab != null) index.AddRange(list.Select(t => new Hit(t.Title, tab, null)));
            }
        }
        var query = ((TextBox)s).Text.Trim();
        var found = query.Length < 2 ? new List<Hit>() : index.Where(h => h.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        Results.ItemsSource = found;
        Popup.IsOpen = found.Count > 0;
    }

    void Pick(object s, SelectionChangedEventArgs e)
    {
        if (Results.SelectedItem is not Hit hit) return;
        Popup.IsOpen = false;
        Tabs.SelectedItem = hit.Tab;
        for (DependencyObject d = hit.Element; d != null; d = LogicalTreeHelper.GetParent(d))
            if (d is TabItem item) item.IsSelected = true;
        Dispatcher.BeginInvoke(() => hit.Element?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    async void Tool(object s, RoutedEventArgs e) => await ((MainViewModel)DataContext).Tool((string)((FrameworkElement)s).Tag);
}
