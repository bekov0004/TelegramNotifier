using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static TelegramNotifier.LiveCards.LiveCardText;

namespace TelegramNotifier.LiveCards;

/// <summary>The card as an HTML widget (Assets/live-card.html), for private chats.</summary>
internal static class LiveCardWidget
{
    // Telegram allows 4096 bytes after zlib level 9; zlib builds differ by a few dozen bytes
    private const int MaxCompressedSize = 3900;

    private static readonly Lazy<string> Template = new(() =>
    {
        using var stream = typeof(LiveCardWidget).Assembly.GetManifestResourceStream("live-card.html")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    });

    /// <summary>Null when the card does not fit into a widget.</summary>
    public static string? Html(LiveCard card)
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
        var html = Regex.Replace(Template.Value, @"\{\{(\w+)\}\}", m => values[m.Groups[1].Value]);
        return CompressedSize(html) <= MaxCompressedSize ? html : null;
    }

    /// <summary>The counters. Changing them updates a widget that is already in the chat.</summary>
    public static string Data(LiveCardState state) => JsonSerializer.Serialize(new
    {
        n = state.Count,
        f = state.FirstAt.ToUnixTimeSeconds(),
        l = state.LastAt.ToUnixTimeSeconds(),
        b = state.Buckets
    });

    private static int CompressedSize(string html)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(Encoding.UTF8.GetBytes(html));
        return (int)output.Length;
    }
}
