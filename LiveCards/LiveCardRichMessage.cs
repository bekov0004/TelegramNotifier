using System.Text;
using System.Text.Json;
using static TelegramNotifier.LiveCards.LiveCardText;

namespace TelegramNotifier.LiveCards;

/// <summary>The card as a rich message, for groups and channels.</summary>
internal static class LiveCardRichMessage
{
    private const int MaxReport = 20000;

    public static string Json(LiveCard card, LiveCardState state)
    {
        var html = new StringBuilder();
        html.Append("<h4>🔴 ").Append(Encode(Cut(card.Type, 80))).Append(" ×").Append(state.Count).Append("</h4>");
        html.Append("<p>").Append(Encode(Cut(card.Message, 500))).Append("</p>");

        if (state.Count > 1)
        {
            html.Append("<p><code>").Append(Sparkline(state.Buckets)).Append("</code></p>");
            html.Append("<p>First ").Append(Time(state.FirstAt)).Append(", last ").Append(Time(state.LastAt)).Append("</p>");
        }

        html.Append("<details><summary>Details</summary><pre>").Append(Encode(Cut(card.Report, MaxReport))).Append("</pre></details>");
        html.Append("<footer>").Append(Encode(Cut(card.Source, 160))).Append("</footer>");

        return JsonSerializer.Serialize(new { html = html.ToString(), skip_entity_detection = true });
    }

    public static bool HasFullReport(LiveCard card) => card.Report.Length <= MaxReport;

    private static string Sparkline(int[] buckets)
    {
        const string bars = "▁▂▃▄▅▆▇█";
        var max = Math.Max(1, buckets.Max());
        return string.Concat(buckets.Select(b => b == 0 ? '·' : bars[(int)Math.Ceiling((double)b / max * bars.Length) - 1]));
    }

    private static string Time(DateTimeOffset time)
        => $"<tg-time unix=\"{time.ToUnixTimeSeconds()}\" format=\"T\">{time.UtcDateTime:HH:mm:ss} UTC</tg-time>";
}
