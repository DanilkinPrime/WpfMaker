using System.Text.RegularExpressions;
using System.Windows;

namespace WpfDesigner.Core;

/// <summary>
/// Remembers which attributes of a design element were written as {StaticResource X} / {DynamicResource X},
/// so they are written back as references instead of the resolved value.
/// Stored in <see cref="UIElement.Uid"/> after a '|':  "Click:OnSave|Background={StaticResource Accent}|Style={StaticResource Btn}".
/// </summary>
public static class ResourceRefs
{
    private static readonly Regex RefRx = new(
        @"^\{\s*(StaticResource|DynamicResource)\s+([^{}\s]+)\s*\}$", RegexOptions.Compiled);

    /// <summary>Splits a Uid into its events part and its references part.</summary>
    public static (string Events, string Refs) Split(string? uid)
    {
        if (string.IsNullOrEmpty(uid)) return ("", "");
        var i = uid.IndexOf('|');
        return i < 0 ? (uid, "") : (uid[..i], uid[(i + 1)..]);
    }

    public static string Join(string events, IEnumerable<KeyValuePair<string, string>> refs)
    {
        var r = string.Join("|", refs.Select(kv => kv.Key + "=" + kv.Value));
        return r.Length == 0 ? events : events + "|" + r;
    }

    public static Dictionary<string, string> Get(FrameworkElement el)
    {
        var d = new Dictionary<string, string>();
        foreach (var part in Split(el.Uid).Refs.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf('=');
            if (i > 0) d[part[..i]] = part[(i + 1)..];
        }
        return d;
    }

    private static void Save(FrameworkElement el, Dictionary<string, string> refs) =>
        el.Uid = Join(Split(el.Uid).Events, refs);

    public static void Set(FrameworkElement el, string name, string? value)
    {
        var d = Get(el);
        if (string.IsNullOrEmpty(value)) d.Remove(name); else d[name] = value;
        Save(el, d);
    }

    /// <summary>True when the text is {StaticResource Key} or {DynamicResource Key}.</summary>
    public static bool TryParse(string text, out string key)
    {
        var m = RefRx.Match(text.Trim());
        key = m.Success ? m.Groups[2].Value : "";
        return m.Success;
    }
}
