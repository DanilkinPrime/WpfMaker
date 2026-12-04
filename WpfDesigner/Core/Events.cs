using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WpfDesigner.Core;

/// <summary>
/// Event handler names are stored on each design element in its Uid ("Click:OnSave;Loaded:Init"),
/// so they survive duplication and undo snapshots without any side table.
/// </summary>
public static class Events
{
    public static readonly string[] All =
    {
        "Click", "Checked", "Unchecked", "TextChanged", "SelectionChanged", "ValueChanged",
        "SelectedItemChanged", "Expanded", "Collapsed",
        "MouseLeftButtonDown", "GotFocus", "LostFocus", "Loaded"
    };

    public static IEnumerable<string> For(FrameworkElement el)
    {
        if (el is ButtonBase) yield return "Click";
        if (el is ToggleButton) { yield return "Checked"; yield return "Unchecked"; }
        if (el is TextBox) yield return "TextChanged";
        if (el is Selector) yield return "SelectionChanged";
        if (el is RangeBase) yield return "ValueChanged";
        if (el is TreeView) yield return "SelectedItemChanged";
        if (el is Expander) { yield return "Expanded"; yield return "Collapsed"; }
        yield return "MouseLeftButtonDown";
        yield return "GotFocus";
        yield return "LostFocus";
        yield return "Loaded";
    }

    public static string ArgsType(string ev) => ev switch
    {
        "TextChanged" => "TextChangedEventArgs",
        "SelectionChanged" => "SelectionChangedEventArgs",
        "ValueChanged" => "RoutedPropertyChangedEventArgs<double>",
        "SelectedItemChanged" => "RoutedPropertyChangedEventArgs<object>",
        "MouseLeftButtonDown" => "MouseButtonEventArgs",
        _ => "RoutedEventArgs"
    };

    public static Dictionary<string, string> Get(FrameworkElement el)
    {
        var d = new Dictionary<string, string>();
        var evs = ResourceRefs.Split(el.Uid).Events;
        if (evs.Length == 0) return d;
        foreach (var part in evs.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf(':');
            if (i > 0) d[part[..i]] = part[(i + 1)..];
        }
        return d;
    }

    public static void Set(FrameworkElement el, string ev, string handler)
    {
        var d = Get(el);
        if (string.IsNullOrWhiteSpace(handler)) d.Remove(ev); else d[ev] = handler.Trim();
        el.Uid = ResourceRefs.Join(string.Join(";", d.Select(kv => kv.Key + ":" + kv.Value)), ResourceRefs.Get(el));
    }
}
