using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace WpfDesigner.Core;

/// <param name="Resources">The window's resources as a ResourceDictionary (applied to the design canvas).</param>
/// <param name="ResourcesXaml">The raw XAML inside Window.Resources, kept as text so it round-trips untouched.</param>
/// <param name="ExtraNamespaces">Additional xmlns:prefix declarations of the root element (one per line).</param>
public sealed record Imported(string Title, double Width, double Height, Brush? Background,
    List<FrameworkElement> Elements, ResourceDictionary Resources, string ResourcesXaml, string ExtraNamespaces);

public static class XamlImporter
{
    private static readonly Regex TagRx = new(@"<(?![/?!])[^<>]*>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex ClassRx = new(@"\sx:Class\s*=\s*""[^""]*""", RegexOptions.Compiled);
    private static readonly Regex EvRx = new(
        @"\s(" + string.Join("|", Events.All) + @")\s*=\s*""([A-Za-z_]\w*)""", RegexOptions.Compiled);

    private static readonly Regex ResRefRx = new(
        @"\s([A-Za-z_][\w:.]*)\s*=\s*""(\{\s*(?:StaticResource|DynamicResource)\s+[^{}""]+\})""", RegexOptions.Compiled);
    private static readonly Regex TagNameRx = new(@"^<([\w:.]+)", RegexOptions.Compiled);

    /// <summary>
    /// Event attributes (Click="...") cannot be parsed without a code-behind class, so they are moved
    /// into Uid ("Click:Handler;...") before parsing. {StaticResource}/{DynamicResource} attributes stay in the
    /// text (so the designer shows them) and are also remembered in Uid after a '|'. See <see cref="Events"/>
    /// and <see cref="ResourceRefs"/>.
    /// </summary>
    private static string ExtractEvents(string xaml) =>
        TagRx.Replace(xaml, m =>
        {
            var tag = m.Value;
            var name = TagNameRx.Match(tag).Groups[1].Value;
            var evs = new List<string>();
            tag = EvRx.Replace(tag, e => { evs.Add(e.Groups[1].Value + ":" + e.Groups[2].Value); return ""; });

            var refs = new List<KeyValuePair<string, string>>();
            if (name is not ("Window" or "Canvas") && !name.EndsWith(".Resources"))
                foreach (Match r in ResRefRx.Matches(tag))
                    if (!r.Groups[1].Value.StartsWith("xmlns") && r.Groups[1].Value != "Uid")
                        refs.Add(new(r.Groups[1].Value, r.Groups[2].Value));

            if (evs.Count == 0 && refs.Count == 0) return m.Value;
            var uid = ResourceRefs.Join(string.Join(";", evs), refs);
            var end = tag.EndsWith("/>") ? tag.Length - 2 : tag.Length - 1;
            return tag[..end].TrimEnd() + $" Uid=\"{uid}\"" + (tag.EndsWith("/>") ? " />" : ">");
        });

    // Window.Resources / Canvas.Resources (property element syntax)
    private static readonly Regex ResourcesRx = new(
        @"<(?<r>Window|Canvas)\.Resources\s*(?:/>|>(?<inner>[\s\S]*?)</\k<r>\.Resources\s*>)", RegexOptions.Compiled);
    private static readonly Regex XmlnsRx = new(
        @"\s(xmlns:(?!x\b)[\w.\-]+\s*=\s*""[^""]*"")", RegexOptions.Compiled);

    /// <summary>Applies <paramref name="f"/> to everything except the resources blocks.</summary>
    private static string OutsideResources(string xaml, Func<string, string> f)
    {
        var sb = new System.Text.StringBuilder();
        var pos = 0;
        foreach (Match m in ResourcesRx.Matches(xaml))
        {
            sb.Append(f(xaml[pos..m.Index])).Append(m.Value);
            pos = m.Index + m.Length;
        }
        return sb.Append(f(xaml[pos..])).ToString();
    }

    /// <summary>Removes the common leading whitespace so the block can be re-indented when written.</summary>
    private static string Dedent(string raw)
    {
        var lines = raw.Replace("\r\n", "\n").Split('\n').ToList();
        while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return "";
        var indent = lines.Where(l => l.Trim().Length > 0).Min(l => l.Length - l.TrimStart().Length);
        return string.Join("\n", lines.Select(l => l.Length >= indent ? l[indent..].TrimEnd() : l.Trim()));
    }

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

        // keep the window resources as text, plus extra xmlns declarations they may rely on (xmlns:sys=...)
        var inner = ResourcesRx.Matches(xaml).Select(m => Dedent(m.Groups["inner"].Value)).Where(t => t.Length > 0);
        var resourcesXaml = string.Join("\n", inner);
        var firstTag = TagRx.Match(xaml).Value;
        var extraNs = string.Join("\n", XmlnsRx.Matches(firstTag).Select(m => m.Groups[1].Value));

        xaml = OutsideResources(xaml, x => ExtractEvents(StashImageSources(x)));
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

        // A separate dictionary, parsed from the saved text, so it does not belong to the throw-away Window.
        var resources = BuildResources(resourcesXaml, extraNs);
        return new Imported(title, width, height, canvas.Background, kids, resources, resourcesXaml, extraNs);
    }

    /// <summary>Builds a ResourceDictionary from the inner XAML of Window.Resources.</summary>
    public static ResourceDictionary BuildResources(string resourcesXaml, string extraNamespaces)
    {
        if (string.IsNullOrWhiteSpace(resourcesXaml)) return new ResourceDictionary();
        var xml = "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                  "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                  extraNamespaces.Replace("\n", " ") + ">\n" + resourcesXaml + "\n</ResourceDictionary>";
        return (ResourceDictionary)XamlReader.Parse(xml);
    }
}
