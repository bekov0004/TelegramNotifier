using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace TelegramNotifier.Models;

/// <summary>
/// Stops the application at startup, when the worker first reads the options, instead of losing every message later.
/// The messages never contain the token.
/// </summary>
internal sealed class TelegramNotifierOptionsValidator : IValidateOptions<TelegramNotifierOptions>
{
    public ValidateOptionsResult Validate(string? name, TelegramNotifierOptions options)
    {
        if (!options.Enabled)
            return ValidateOptionsResult.Success;

        var errors = new List<string>();

        if (!Regex.IsMatch(options.BotToken ?? "", @"^\d+:\S+\z"))
            errors.Add("BotToken is missing or is not a bot token (it looks like 123456:ABC-DEF).");

        if (!Regex.IsMatch(options.ChatId ?? "", @"^(-?\d+|@\w+)\z"))
            errors.Add("ChatId is missing or is not a chat id (a number, or @name of a public channel or group).");

        if (options.MaxRetryCount < 0)
            errors.Add("MaxRetryCount cannot be negative.");

        if (options.MaxQueueSize < 1)
            errors.Add("MaxQueueSize must be at least 1.");

        if (options.ShutdownTimeout < TimeSpan.Zero || options.ShutdownTimeout > TimeSpan.FromHours(1))
            errors.Add("ShutdownTimeout must be between zero and one hour.");

        if (options.UseLiveCards && options.LiveCardWindow <= TimeSpan.Zero)
            errors.Add("LiveCardWindow must be greater than zero.");

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"TelegramNotifier: {string.Join(" ", errors)} To run without Telegram, set Enabled to false.");
    }
}
