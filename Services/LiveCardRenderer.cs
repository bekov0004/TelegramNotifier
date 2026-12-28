using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TelegramNotifier.Services;

/// <summary>Turns a card into what Telegram accepts. All text of the exception is untrusted and is encoded here.</summary>
internal static class LiveCardRenderer
{
    // Telegram allows 4096 bytes after zlib level 9; zlib builds differ by a few dozen bytes
    private const int MaxCompressedWidget = 3900;
    private const int MaxRichReport = 20000;
    private const int MaxFrames = 5;

    private static readonly Lazy<string> WidgetTemplate = new(() =>
    {
        using var stream = typeof(LiveCardRenderer).Assembly.GetManifestResourceStream("live-card.html")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    });

    // "   at Namespace.Type.Method(args) in C:\path\File.cs:line 42"; the words depend on the system language
    private static readonly Regex Frame = new(
        @"^\s+\S+\s+(?<method>[^(]+)\(.*?\)(?:\s+\S+\s+(?:.*[\\/])?(?<file>[^\\/:]+):\S+\s+(?<line>\d+))?\s*$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>Short frames, the application's own first: "OrderService.Create  OrderService.cs:42".</summary>
    public static IReadOnlyList<string> ShortFrames(string? stackTrace)
    {
        var all = new List<(bool IsFramework, string Text)>();
        foreach (var line in (stackTrace ?? "").Split('\n').Take(100))
        {
            Match match;
            try { match = Frame.Match(line.TrimEnd('\r')); }
            catch (RegexMatchTimeoutException) { continue; }
            if (!match.Success) continue;

            var method = match.Groups["method"].Value;
            var isFramework = method.StartsWith("System.", StringComparison.Ordinal)
                              || method.StartsWith("Microsoft.", StringComparison.Ordinal);
            var name = string.Join('.', method.Split('.').TakeLast(2));
            var place = match.Groups["file"].Success ? $"  {match.Groups["file"].Value}:{match.Groups["line"].Value}" : "";
            all.Add((isFramework, Cut(name + place, 90)));
        }

        var own = all.Where(f => !f.IsFramework).ToList();
        return (own.Count > 0 ? own : all).Select(f => f.Text).Take(MaxFrames).ToList();
    }

    /// <summary>Null when the card does not fit into a widget.</summary>
    public static string? Widget(LiveCard card)
    {
        var copy = Cut($"{card.Type}: {card.Message}", 180);
        if (card.Frames.Count > 0)
            copy = Cut($"{copy} | {card.Frames[0]}", 256);

        // Telegram cuts a widget at 600 px and nothing scrolls inside, so the texts are short
        var values = new Dictionary<string, string>
        {
            ["type"] = Encode(Cut(card.Type, 50)),
            ["message"] = Encode(Cut(card.Message, 150)),
            ["source"] = Encode(Cut(card.Source, 100)),
            ["stack"] = Encode(string.Join("\n", card.Frames)),
            ["copy"] = Encode(copy),
            ["hide"] = card.Frames.Count == 0 ? " hidden" : ""
        };

        // One pass, so that "{{...}}" inside an exception message stays text
        var html = Regex.Replace(WidgetTemplate.Value, @"\{\{(\w+)\}\}", m => values[m.Groups[1].Value]);
        return CompressedSize(html) <= MaxCompressedWidget ? html : null;
    }

    public static string WidgetData(LiveCardState state) => JsonSerializer.Serialize(new
    {
        n = state.Count,
        f = state.FirstAt.ToUnixTimeSeconds(),
        l = state.LastAt.ToUnixTimeSeconds(),
        b = state.Buckets
    });

    public static string RichMessage(LiveCard card, LiveCardState state)
    {
        var html = new StringBuilder();
        html.Append("<h4>🔴 ").Append(Encode(Cut(card.Type, 80))).Append(" ×").Append(state.Count).Append("</h4>");
        html.Append("<p>").Append(Encode(Cut(card.Message, 500))).Append("</p>");

        if (state.Count > 1)
        {
            html.Append("<p><code>").Append(Sparkline(state.Buckets)).Append("</code></p>");
            html.Append("<p>First ").Append(Time(state.FirstAt)).Append(", last ").Append(Time(state.LastAt)).Append("</p>");
        }

        html.Append("<details><summary>Details</summary><pre>").Append(Encode(Cut(card.Report, MaxRichReport))).Append("</pre></details>");
        html.Append("<footer>").Append(Encode(Cut(card.Source, 160))).Append("</footer>");

        return JsonSerializer.Serialize(new { html = html.ToString(), skip_entity_detection = true });
    }

    public static bool RichMessageHasFullReport(LiveCard card) => card.Report.Length <= MaxRichReport;

    public static string Cut(string text, int max)
    {
        if (text.Length <= max) return text;
        var end = max - 1;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end] + "…";
    }

    private static string Sparkline(int[] buckets)
    {
        const string bars = "▁▂▃▄▅▆▇█";
        var max = Math.Max(1, buckets.Max());
        return string.Concat(buckets.Select(b => b == 0 ? '·' : bars[(int)Math.Ceiling((double)b / max * bars.Length) - 1]));
    }

    private static string Time(DateTimeOffset time)
        => $"<tg-time unix=\"{time.ToUnixTimeSeconds()}\" format=\"T\">{time.UtcDateTime:HH:mm:ss} UTC</tg-time>";

    private static string Encode(string text)
        => WebUtility.HtmlEncode(new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray()));

    private static int CompressedSize(string html)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(Encoding.UTF8.GetBytes(html));
        return (int)output.Length;
    }
}
