using TelegramNotifier.Telegram;

namespace TelegramNotifier.Delivery;

internal sealed class TextDelivery : IDelivery
{
    /// <summary>Longer texts are sent as a file.</summary>
    public const int MaxLength = 2000;

    private readonly string _text;
    private readonly bool _isMarkdown;

    public TextDelivery(string text, bool isMarkdown) => (_text, _isMarkdown) = (text, isMarkdown);

    /// <summary>A message, or a file when the text is too long for one.</summary>
    public static IDelivery Create(string text, string? caption, bool isMarkdown)
        => text.Length > MaxLength ? new FileDelivery(text, caption) : new TextDelivery(text, isMarkdown);

    public async Task SendAsync(TelegramClient telegram, CancellationToken ct)
    {
        if (_isMarkdown)
        {
            var result = await telegram.SendAsync(new TelegramRequest("sendMessage")
            {
                Fields = { ["text"] = _text, ["parse_mode"] = "Markdown" },
                IsExpectedRefusal = r => r.IsBrokenMarkdown
            }, ct);

            // An unpaired "_", "*", "`" or "[": send the text as it is instead of losing it
            if (!result.IsBrokenMarkdown)
                return;
        }

        await telegram.SendAsync(new TelegramRequest("sendMessage") { Fields = { ["text"] = _text } }, ct);
    }
}
