using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace WpfDesigner.Core;

public sealed record Imported(string Title, double Width, double Height, Brush? Background, List<FrameworkElement> Elements);

public static class XamlImporter
{
    private static readonly Regex TagRx = new(@"<(?![/?!])[^<>]*>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex ClassRx = new(@"\sx:Class\s*=\s*""[^""]*""", RegexOptions.Compiled);
    private static readonly Regex EvRx = new(
        @"\s(" + string.Join("|", Events.All) + @")\s*=\s*""([A-Za-z_]\w*)""", RegexOptions.Compiled);

    /// <summary>
    /// Event attributes (Click="...") cannot be parsed without a code-behind class, so they are moved
    /// into Uid ("Click:Handler;...") before parsing. See <see cref="Events"/>.
    /// </summary>
    private static string ExtractEvents(string xaml) =>
        TagRx.Replace(xaml, m =>
        {
            var evs = new List<string>();
            var tag = EvRx.Replace(m.Value, e => { evs.Add(e.Groups[1].Value + ":" + e.Groups[2].Value); return ""; });
            if (evs.Count == 0) return m.Value;
            var end = tag.EndsWith("/>") ? tag.Length - 2 : tag.Length - 1;
            return tag[..end].TrimEnd() + $" Uid=\"{string.Join(";", evs)}\"" + (tag.EndsWith("/>") ? " />" : ">");
        });

    private static readonly Regex ImageTagRx = new(@"^<Image[\s/>]", RegexOptions.Compiled);
    private static readonly Regex SourceAttrRx = new(@"\sSource\s*=\s*""", RegexOptions.Compiled);

    /// <summary>
    /// Image sources are kept as text in Tag (so a missing file can never break parsing/undo) and
    /// loaded afterwards on a best-effort basis. The generator writes them back out as Source.
    /// </summary>
    private static string StashImageSources(string xaml) =>
        TagRx.Replace(xaml, m => ImageTagRx.IsMatch(m.Value) ? SourceAttrRx.Replace(m.Value, " Tag=\"") : m.Value);

    public static Imported Parse(string xaml)
    {
        xaml = ClassRx.Replace(xaml, "");
        xaml = StashImageSources(xaml);
        xaml = ExtractEvents(xaml);
        var root = XamlReader.Parse(xaml);

        string title = "MainWindow";
        Canvas canvas;
        double winW = double.NaN, winH = double.NaN;

        switch (root)
        {
            case Window w:
                title = w.Title ?? "MainWindow";
                canvas = w.Content as Canvas
                    ?? throw new NotSupportedException("The Window's content must be a Canvas (the designer uses absolute positioning).");
                w.Content = null;
                winW = double.IsNaN(w.Width) ? double.NaN : w.Width - 16;
                winH = double.IsNaN(w.Height) ? double.NaN : w.Height - 39;
                break;
            case Canvas c:
                canvas = c;
                if (c.Tag is string t) title = t;
                break;
            default:
                throw new NotSupportedException("Root element must be a Window or a Canvas.");
        }

        var width = !double.IsNaN(canvas.Width) ? canvas.Width : !double.IsNaN(winW) ? winW : 800;
        var height = !double.IsNaN(canvas.Height) ? canvas.Height : !double.IsNaN(winH) ? winH : 450;

        var kids = canvas.Children.OfType<FrameworkElement>().ToList();
        canvas.Children.Clear();
        foreach (var k in kids)
        {
            k.IsHitTestVisible = false;
            if (k is Image img && img.Tag is string src) ElementProps.TryLoadImage(img, src);
        }

        return new Imported(title, width, height, canvas.Background, kids);
    }
}
