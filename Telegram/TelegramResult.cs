using System.Text.Json;

namespace TelegramNotifier.Telegram;

/// <summary>Telegram's answer. The status code is 0 when there was none.</summary>
internal readonly record struct TelegramResult(int StatusCode, string Body)
{
    public static readonly TelegramResult NoAnswer = new(0, "");

    public bool IsSuccess => StatusCode is >= 200 and < 300;

    /// <summary>Telegram understood the request and refused it: the same request would fail again.</summary>
    public bool IsRejected => StatusCode is >= 400 and < 500 and not 429;

    public bool IsTemporaryFailure => StatusCode is 429 or >= 500;

    public bool IsBrokenMarkdown => StatusCode == 400 && Says("can't parse entities");
    public bool IsNotModified => Says("message is not modified");
    public bool IsMessageMissing => Says("not found");

    public long? MessageId
    {
        get
        {
            try
            {
                using var json = JsonDocument.Parse(Body);
                return json.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return null;
            }
        }
    }

    private bool Says(string text) => Body.Contains(text, StringComparison.OrdinalIgnoreCase);
}
