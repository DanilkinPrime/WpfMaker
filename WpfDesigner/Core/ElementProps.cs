using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WpfDesigner.Core;

/// <summary>Reflection-based property access used by the property grid and the XAML generator.</summary>
public static class ElementProps
{
    /// <summary>Properties offered in the grid, in display order. Left/Top/Items are handled specially.</summary>
    public static readonly string[] Names =
    {
        "Name", "Content", "Text", "Header", "Width", "Height",
        "Background", "Foreground", "Fill", "Stroke", "StrokeThickness",
        "BorderBrush", "BorderThickness", "CornerRadius", "Padding",
        "FontSize", "FontFamily", "FontWeight", "FontStyle",
        "TextWrapping", "TextAlignment", "HorizontalContentAlignment", "VerticalContentAlignment",
        "AcceptsReturn", "IsReadOnly", "IsEditable", "IsExpanded", "Orientation", "Stretch",
        "IsChecked", "IsEnabled", "Visibility", "Opacity",
        "Minimum", "Maximum", "Value", "Style"
    };

    private static readonly Regex Identifier = new(@"^[A-Za-z_]\w*$", RegexOptions.Compiled);

    public static bool IsIdentifier(string s) => Identifier.IsMatch(s);

    public static DependencyProperty? FindDp(Type type, string name)
    {
        var f = type.GetField(name + "Property",
            BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        return f?.GetValue(null) as DependencyProperty;
    }

    public static bool HasItems(FrameworkElement el) =>
        el is ComboBox || el is ListBox || el is TabControl || el is TreeView;

    /// <summary>Item element name and the attribute that carries its text, for XAML output.</summary>
    public static (string Tag, string Attr) ItemTag(FrameworkElement el) => el switch
    {
        ComboBox => ("ComboBoxItem", "Content"),
        ListView => ("ListViewItem", "Content"),
        TabControl => ("TabItem", "Header"),
        TreeView => ("TreeViewItem", "Header"),
        _ => ("ListBoxItem", "Content")
    };

    /// <summary>Loads an image for display. Never throws: a bad path just shows nothing.</summary>
    public static void TryLoadImage(System.Windows.Controls.Image img, string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) { img.Source = null; return; }
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit();
            bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bi.UriSource = new Uri(path, UriKind.RelativeOrAbsolute);
            bi.EndInit();
            img.Source = bi;
        }
        catch { img.Source = null; }
    }

    // ---------- formatting / parsing ----------

    public static string Fmt(double d) =>
        double.IsNaN(d) ? "0" : d.ToString("0.##", CultureInfo.InvariantCulture);

    public static double ParseDouble(string s)
    {
        s = s.Trim();
        if (s.Equals("auto", StringComparison.OrdinalIgnoreCase) || s.Equals("nan", StringComparison.OrdinalIgnoreCase))
            return double.NaN;
        return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    public static string BrushText(Brush? b) => b is SolidColorBrush s ? s.Color.ToString() : "";

    public static Brush? ParseBrush(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return null;
        return (Brush?)new BrushConverter().ConvertFromInvariantString(s);
    }

    public static string ToText(object? v)
    {
        switch (v)
        {
            case null: return "";
            case string s: return s;
            case double d: return double.IsNaN(d) ? "Auto" : d.ToString("0.####", CultureInfo.InvariantCulture);
            case Brush b: return BrushText(b);
        }
        try { return TypeDescriptor.GetConverter(v.GetType()).ConvertToInvariantString(v) ?? ""; }
        catch { return Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""; }
    }

    private static object? FromText(Type t, string text)
    {
        if (t == typeof(double)) return ParseDouble(text);
        if (typeof(Brush).IsAssignableFrom(t)) return ParseBrush(text);
        if (t == typeof(object) || t == typeof(string)) return text;
        return TypeDescriptor.GetConverter(t).ConvertFromInvariantString(text);
    }

    // ---------- items (ComboBox / ListBox) ----------

    public static List<string> GetItems(FrameworkElement el)
    {
        var list = new List<string>();
        if (el is ItemsControl ic)
            foreach (var i in ic.Items)
                list.Add(i switch
                {
                    TabItem t => t.Header?.ToString() ?? "",
                    TreeViewItem tv => tv.Header?.ToString() ?? "",
                    ContentControl c => c.Content?.ToString() ?? "",
                    _ => i?.ToString() ?? ""
                });
        return list;
    }

    public static void SetItems(FrameworkElement el, string text)
    {
        if (el is not ItemsControl ic) return;
        ic.Items.Clear();
        foreach (var part in text.Split(','))
        {
            var p = part.Trim();
            if (p.Length == 0) continue;
            object item = el switch
            {
                TabControl => new TabItem { Header = p },
                TreeView => new TreeViewItem { Header = p },
                _ => p
            };
            ic.Items.Add(item);
        }
    }

    // ---------- rows for the property grid ----------

    public static IEnumerable<string> RowNames(FrameworkElement el)
    {
        yield return "Name";
        yield return "Left";
        yield return "Top";
        yield return "Width";
        yield return "Height";
        if (el is System.Windows.Controls.Image) yield return "Source";
        foreach (var n in Names)
        {
            if (n is "Name" or "Width" or "Height") continue;
            if (Get(el, n) != null) yield return n;
        }
        if (HasItems(el)) yield return "Items";
    }

    /// <summary>Current (effective) value as text, or null if the property does not apply to this element.</summary>
    public static string? Get(FrameworkElement el, string name)
    {
        switch (name)
        {
            case "Left": return Fmt(Canvas.GetLeft(el));
            case "Top": return Fmt(Canvas.GetTop(el));
            case "Items": return HasItems(el) ? string.Join(", ", GetItems(el)) : null;
            case "Source": return el is System.Windows.Controls.Image im ? im.Tag as string ?? "" : null;
        }
        if (ResourceRefs.Get(el).TryGetValue(name, out var refText)) return refText;
        if (name == "Style") return "";
        var dp = FindDp(el.GetType(), name);
        if (dp == null) return null;
        var v = el.GetValue(dp);
        if (name == "Content" && v != null && v is not string) return null;
        return ToText(v);
    }

    /// <summary>Only properties that were explicitly set (used when writing XAML).</summary>
    public static string? GetLocal(FrameworkElement el, string name)
    {
        if (name == "Style") return null; // written only through a resource reference
        var dp = FindDp(el.GetType(), name);
        if (dp == null) return null;
        var lv = el.ReadLocalValue(dp);
        if (lv == DependencyProperty.UnsetValue || lv is Expression) return null;
        if (name == "Content" && lv is not string) return null;
        var s = ToText(lv);
        return string.IsNullOrEmpty(s) ? null : s;
    }

    public static void Set(FrameworkElement el, string name, string text)
    {
        switch (name)
        {
            case "Left": Canvas.SetLeft(el, ParseDouble(text)); return;
            case "Top": Canvas.SetTop(el, ParseDouble(text)); return;
            case "Items": SetItems(el, text); return;
            case "Source":
                if (el is System.Windows.Controls.Image img)
                {
                    img.Tag = text.Trim();
                    TryLoadImage(img, text.Trim());
                }
                return;
            case "Name":
                text = text.Trim();
                if (text.Length > 0 && !IsIdentifier(text))
                    throw new FormatException("Name must be a valid identifier (letters, digits, _).");
                if (text.Length > 0 && el.Parent is Panel p &&
                    p.Children.OfType<FrameworkElement>().Any(o => o != el && o.Name == text))
                    throw new InvalidOperationException($"Another element is already named '{text}'.");
                el.Name = text;
                return;
        }

        var dp = FindDp(el.GetType(), name) ?? throw new InvalidOperationException($"{name} is not supported here.");
        var t = dp.PropertyType;
        var trimmed = text.Trim();

        // {StaticResource Key} / {DynamicResource Key}: look the resource up and remember the reference
        if (ResourceRefs.TryParse(trimmed, out var key))
        {
            var res = el.TryFindResource(key)
                ?? throw new InvalidOperationException($"Resource '{key}' was not found in the window resources.");
            el.SetValue(dp, res);
            ResourceRefs.Set(el, name, trimmed);
            return;
        }
        if (name == "Style")
        {
            if (trimmed.Length == 0) { el.ClearValue(dp); ResourceRefs.Set(el, name, null); return; }
            throw new FormatException("Style must be a resource reference, e.g. {StaticResource MyStyle}.");
        }

        ResourceRefs.Set(el, name, null);
        if (text.Length == 0 && t != typeof(string)) { el.ClearValue(dp); return; }
        el.SetValue(dp, FromText(t, text));
    }
}
