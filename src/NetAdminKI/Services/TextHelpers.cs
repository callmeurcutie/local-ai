using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NetAdminKI.Services;

/// <summary>Sehr kleiner Markdown-Renderer für Berichte und Chat-Antworten (HTML wird escaped).</summary>
public static class MarkdownLite
{
    private static readonly Regex Bold = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex Code = new(@"`([^`]+)`", RegexOptions.Compiled);
    private static readonly Regex Ordered = new(@"^\d+[.)]\s+", RegexOptions.Compiled);

    public static string ToHtml(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown)) return "";
        var sb = new StringBuilder();
        string? list = null;
        var inCode = false;

        void CloseList()
        {
            if (list is null) return;
            sb.Append($"</{list}>");
            list = null;
        }

        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();

            if (line.TrimStart().StartsWith("```"))
            {
                CloseList();
                sb.Append(inCode ? "</pre>" : "<pre class=\"log\">");
                inCode = !inCode;
                continue;
            }
            if (inCode)
            {
                sb.Append(WebUtility.HtmlEncode(raw)).Append('\n');
                continue;
            }

            var t = line.Trim();
            if (t.Length == 0) { CloseList(); continue; }

            if (t.StartsWith("### ")) { CloseList(); sb.Append($"<h4>{Inline(t[4..])}</h4>"); continue; }
            if (t.StartsWith("## ")) { CloseList(); sb.Append($"<h3>{Inline(t[3..])}</h3>"); continue; }
            if (t.StartsWith("# ")) { CloseList(); sb.Append($"<h2>{Inline(t[2..])}</h2>"); continue; }

            if (t.StartsWith("- ") || t.StartsWith("* "))
            {
                if (list != "ul") { CloseList(); sb.Append("<ul>"); list = "ul"; }
                sb.Append($"<li>{Inline(t[2..])}</li>");
                continue;
            }
            var om = Ordered.Match(t);
            if (om.Success)
            {
                if (list != "ol") { CloseList(); sb.Append("<ol>"); list = "ol"; }
                sb.Append($"<li>{Inline(t[om.Length..])}</li>");
                continue;
            }

            CloseList();
            sb.Append($"<p>{Inline(t)}</p>");
        }

        CloseList();
        if (inCode) sb.Append("</pre>");
        return sb.ToString();
    }

    private static string Inline(string s)
    {
        var e = WebUtility.HtmlEncode(s);
        e = Bold.Replace(e, "<strong>$1</strong>");
        e = Code.Replace(e, "<code>$1</code>");
        return e;
    }
}
