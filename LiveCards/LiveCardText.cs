using System.Net;

namespace TelegramNotifier.LiveCards;

/// <summary>All text of an exception is untrusted: whatever goes into HTML passes through <see cref="Encode"/>.</summary>
internal static class LiveCardText
{
    public static string Cut(string text, int max)
    {
        if (text.Length <= max) return text;
        var end = max - 1;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end] + "…";
    }

    public static string Encode(string text)
        => WebUtility.HtmlEncode(new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray()));
}
