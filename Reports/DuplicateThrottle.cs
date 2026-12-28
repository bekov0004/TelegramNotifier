using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Reports;

/// <summary>Lets one exception of a type through per <see cref="TelegramNotifierOptions.DuplicateThrottleWindow"/>.</summary>
internal sealed class DuplicateThrottle
{
    private readonly TelegramNotifierOptions _options;
    private readonly ConcurrentDictionary<string, DateTime> _lastSent = new();

    public DuplicateThrottle(IOptions<TelegramNotifierOptions> options)
    {
        _options = options.Value;
    }

    public bool IsDuplicate(Exception ex)
    {
        if (_options.DuplicateThrottleWindow <= TimeSpan.Zero)
            return false;

        var key = ex.GetType().FullName ?? ex.GetType().Name;
        var now = DateTime.UtcNow;

        if (_lastSent.TryGetValue(key, out var last) && now - last < _options.DuplicateThrottleWindow)
            return true;

        _lastSent[key] = now;
        RemoveStaleEntries(now);
        return false;
    }

    private void RemoveStaleEntries(DateTime now)
    {
        foreach (var key in _lastSent.Keys)
        {
            if (_lastSent.TryGetValue(key, out var last) && now - last >= _options.DuplicateThrottleWindow)
                _lastSent.TryRemove(key, out _);
        }
    }
}
