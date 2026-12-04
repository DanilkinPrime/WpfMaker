using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace WpfDesigner.Core;

public static class XamlGenerator
{
    private const string Ns =
        "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n" +
        "        xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    /// <summary>Full Window XAML, as used by the exported project.</summary>
    public static string WindowXaml(Canvas form, string title, string rootNamespace,
        string resources = "", string extraNamespaces = "")
    {
        var sb = new StringBuilder();
        sb.Append($"<Window x:Class=\"{rootNamespace}.MainWindow\"\n        {Ns}\n");
        foreach (var ns in SplitLines(extraNamespaces)) sb.Append("        ").Append(ns).Append('\n');
        sb.Append($"        Title=\"{Esc(title)}\" SizeToContent=\"WidthAndHeight\" ResizeMode=\"CanMinimize\"\n");
        sb.Append("        WindowStartupLocation=\"CenterScreen\">\n");
        if (!string.IsNullOrWhiteSpace(resources))
        {
            sb.Append("    <Window.Resources>\n");
            AppendIndented(sb, resources, 2);
            sb.Append("    </Window.Resources>\n");
        }
        WriteCanvas(sb, form, 1, null);
        sb.Append("</Window>\n");
        return sb.ToString();
    }

    private static IEnumerable<string> SplitLines(string s) =>
        s.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static void AppendIndented(StringBuilder sb, string text, int indent)
    {
        var pad = new string(' ', indent * 4);
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            sb.Append(line.Length == 0 ? "" : pad + line).Append('\n');
    }

    /// <summary>Canvas-rooted snapshot used by undo/redo (title kept in Tag).</summary>
    public static string DesignXaml(Canvas form, string title, string resources = "", string extraNamespaces = "")
    {
        var sb = new StringBuilder();
        WriteCanvas(sb, form, 0, title, withNamespaces: true, resources, extraNamespaces);
        return sb.ToString();
    }

    /// <summary>A single element wrapped in a Canvas, used to clone elements.</summary>
    public static string SingleXaml(FrameworkElement el, string resources = "", string extraNamespaces = "")
    {
        var sb = new StringBuilder();
        sb.Append($"<Canvas {Ns}");
        foreach (var ns in SplitLines(extraNamespaces)) sb.Append(' ').Append(ns);
        sb.Append(">\n");
        if (!string.IsNullOrWhiteSpace(resources))
        {
            sb.Append("    <Canvas.Resources>\n");
            AppendIndented(sb, resources, 2);
            sb.Append("    </Canvas.Resources>\n");
        }
        WriteElement(sb, el, 1);
        sb.Append("</Canvas>\n");
        return sb.ToString();
    }

    private static void WriteCanvas(StringBuilder sb, Canvas form, int indent, string? tagTitle,
        bool withNamespaces = false, string resources = "", string extraNamespaces = "")
    {
        var pad = new string(' ', indent * 4);
        sb.Append(pad).Append("<Canvas");
        if (withNamespaces)
        {
            sb.Append(' ').Append(Ns);
            foreach (var ns in SplitLines(extraNamespaces)) sb.Append(' ').Append(ns);
        }
        sb.Append($" Width=\"{ElementProps.Fmt(form.Width)}\" Height=\"{ElementProps.Fmt(form.Height)}\"");
        var bg = ElementProps.BrushText(form.Background);
        if (bg.Length > 0) sb.Append($" Background=\"{bg}\"");
        if (tagTitle != null) sb.Append($" Tag=\"{Esc(tagTitle)}\"");

        var kids = form.Children.OfType<FrameworkElement>().ToList();
        var canvasRes = !string.IsNullOrWhiteSpace(resources);
        if (kids.Count == 0 && !canvasRes) { sb.Append(" />\n"); return; }
        sb.Append(">\n");
        if (canvasRes)
        {
            sb.Append(pad).Append("    <Canvas.Resources>\n");
            AppendIndented(sb, resources, indent + 2);
            sb.Append(pad).Append("    </Canvas.Resources>\n");
        }
        foreach (var k in kids) WriteElement(sb, k, indent + 1);
        sb.Append(pad).Append("</Canvas>\n");
    }

    private static void WriteElement(StringBuilder sb, FrameworkElement el, int indent)
    {
        var pad = new string(' ', indent * 4);
        var tag = el.GetType().Name;
        var attrs = new List<(string N, string V)>();
        void A(string n, string v) => attrs.Add((n, $"{n}=\"{Esc(v)}\""));

        if (!string.IsNullOrEmpty(el.Name)) A("x:Name", el.Name);
        A("Canvas.Left", ElementProps.Fmt(Canvas.GetLeft(el)));
        A("Canvas.Top", ElementProps.Fmt(Canvas.GetTop(el)));
        foreach (var n in ElementProps.Names)
        {
            if (n == "Name") continue;
            var v = ElementProps.GetLocal(el, n);
            if (v != null) A(n, v);
        }
        if (el is Image img && img.Tag is string src && src.Length > 0) A("Source", src);
        foreach (var kv in Events.Get(el)) A(kv.Key, kv.Value);

        // {StaticResource X} / {DynamicResource X} are written back as references, not as the resolved value
        foreach (var kv in ResourceRefs.Get(el))
        {
            var text = $"{kv.Key}=\"{kv.Value}\"";
            var i = attrs.FindIndex(a => a.N == kv.Key);
            if (i >= 0) attrs[i] = (kv.Key, text); else attrs.Add((kv.Key, text));
        }

        sb.Append(pad).Append('<').Append(tag);
        foreach (var a in attrs) sb.Append(' ').Append(a.V);

        var items = ElementProps.HasItems(el) ? ElementProps.GetItems(el) : new List<string>();
        if (items.Count == 0) { sb.Append(" />\n"); return; }

        var (itemTag, itemAttr) = ElementProps.ItemTag(el);
        sb.Append(">\n");
        foreach (var i in items) sb.Append(pad).Append($"    <{itemTag} {itemAttr}=\"{Esc(i)}\" />\n");
        sb.Append(pad).Append($"</{tag}>\n");
    }

    private static string Esc(string v)
    {
        var s = SecurityElement.Escape(v) ?? "";
        s = s.Replace("\r\n", "&#10;").Replace("\n", "&#10;");
        return s.StartsWith('{') ? "{}" + s : s;
    }
}
