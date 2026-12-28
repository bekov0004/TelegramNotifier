using System.Text.RegularExpressions;

namespace TelegramNotifier.LiveCards;

/// <summary>Reads a stack trace and keeps what fits into a card.</summary>
internal static class StackFrames
{
    private const int MaxFrames = 5;

    // "   at Namespace.Type.Method(args) in C:\path\File.cs:line 42"; the words depend on the system language
    private static readonly Regex Frame = new(
        @"^\s+\S+\s+(?<method>[^(]+)\(.*?\)(?:\s+\S+\s+(?:.*[\\/])?(?<file>[^\\/:]+):\S+\s+(?<line>\d+))?\s*$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>Short frames, the application's own first: "OrderService.Create  OrderService.cs:42".</summary>
    public static IReadOnlyList<string> Shorten(string? stackTrace)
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
            all.Add((isFramework, LiveCardText.Cut(name + place, 90)));
        }

        var own = all.Where(f => !f.IsFramework).ToList();
        return (own.Count > 0 ? own : all).Select(f => f.Text).Take(MaxFrames).ToList();
    }
}
