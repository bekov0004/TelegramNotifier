// Shows live error cards in a real chat: dotnet run --project samples/TelegramNotifier.Demo
// The token is asked for without showing it, or taken from TELEGRAM_BOT_TOKEN. It is not saved.
// With --dry-run nothing is sent: the requests are listed here instead.
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TelegramNotifier.Extensions;
using TelegramNotifier.Services;

Console.OutputEncoding = Encoding.UTF8;
var dryRun = args.Contains("--dry-run");
var token = "dry-run";
var chatId = "1";

if (!dryRun)
{
    Console.WriteLine("Use a test bot: create one with /newbot in @BotFather.");
    token = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN") ?? ReadHidden("Bot token (hidden): ");
    if (await FindChatAsync(token) is not { } found)
        return 1;
    chatId = found;
}

var builder = Host.CreateApplicationBuilder();
builder.Logging.ClearProviders().AddSimpleConsole(o => o.SingleLine = true)
    .SetMinimumLevel(LogLevel.Warning)
    .AddFilter("TelegramNotifier", LogLevel.Debug); // shows why Telegram refused a card
builder.Services.AddTelegramNotifier(options =>
{
    options.BotToken = token;
    options.ChatId = chatId;
    options.ApplicationName = "Demo shop";
    options.EnvironmentName = "Test";
    options.UseLiveCards = true;
});
if (dryRun)
    builder.Services.AddHttpClient(nameof(TelegramBackgroundWorker)).ConfigurePrimaryHttpMessageHandler(() => new DryRunHandler());

using var host = builder.Build();
await host.StartAsync();
using var scope = host.Services.CreateScope();
var notifier = scope.ServiceProvider.GetRequiredService<ITelegramNotifier>();

while (true)
{
    Console.WriteLine();
    Console.WriteLine("1  payment error (press again: the same card counts it)");
    Console.WriteLine("2  payment error 60 times in 30 seconds (watch the card)");
    Console.WriteLine("3  another error (a second card)");
    Console.WriteLine("4  ordinary message");
    Console.WriteLine("q  quit");
    Console.Write("> ");

    switch (Console.ReadLine()?.Trim().ToLowerInvariant())
    {
        case "1":
            await ReportAsync(Shop.Pay, "/api/orders/pay");
            Console.WriteLine("Done. A repeat appears within 5 seconds.");
            break;
        case "2":
            for (var i = 1; i <= 60; i++)
            {
                await ReportAsync(Shop.Pay, "/api/orders/pay");
                Console.Write($"\r{i}/60");
                await Task.Delay(500);
            }
            Console.WriteLine();
            break;
        case "3":
            await ReportAsync(Shop.LoadProfile, "/api/user_profile");
            Console.WriteLine("Done.");
            break;
        case "4":
            await notifier.SendMessageAsync("Demo message with a user_name", LogLevel.Warning);
            Console.WriteLine("Done.");
            break;
        case "q" or null:
            await Task.Delay(TimeSpan.FromSeconds(6)); // the last update
            await host.StopAsync();
            return 0;
    }
}

async Task ReportAsync(Action action, string path)
{
    try
    {
        action();
    }
    catch (Exception ex)
    {
        await notifier.SendExceptionAsync(ex, new DefaultHttpContext { Request = { Method = "POST", Path = path } });
    }
}

static string ReadHidden(string prompt)
{
    Console.Write(prompt);
    var text = new StringBuilder();
    while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
    {
        if (key.Key == ConsoleKey.Backspace) text.Length = Math.Max(0, text.Length - 1);
        else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
    }
    Console.WriteLine();
    return text.ToString().Trim();
}

// Waits for a message to the bot and returns the id of its chat
static async Task<string?> FindChatAsync(string token)
{
    using var http = new HttpClient();

    async Task<JsonElement?> CallAsync(string method)
    {
        try
        {
            using var response = await http.GetAsync($"https://api.telegram.org/bot{token}/{method}");
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            if (json.GetProperty("ok").GetBoolean())
                return json.GetProperty("result");
            Console.WriteLine($"Telegram: {json.GetProperty("description").GetString()}");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or UriFormatException)
        {
            Console.WriteLine($"No connection to Telegram ({ex.GetType().Name})");
        }
        return null;
    }

    if (await CallAsync("getMe") is not { } me)
        return null;

    var name = me.GetProperty("username").GetString();
    var start = DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeSeconds();
    Console.WriteLine($"Bot: @{name}");
    Console.WriteLine($"Now open https://t.me/{name} and send it any message.");
    Console.WriteLine($"For a group: add the bot there and send /start@{name} in the group.");

    while (true)
    {
        if (await CallAsync("getUpdates") is not { } updates)
            return null;

        foreach (var update in updates.EnumerateArray())
        {
            if (!update.TryGetProperty("message", out var message) || message.GetProperty("date").GetInt64() < start)
                continue;

            var chat = message.GetProperty("chat");
            Console.WriteLine($"Chat found: {chat.GetProperty("type").GetString()}");
            return chat.GetProperty("id").GetInt64().ToString();
        }

        await Task.Delay(2000);
    }
}

internal static class Shop
{
    public static void Pay() => Charge(Random.Shared.Next(10000, 99999));

    private static void Charge(int order)
        => throw new InvalidOperationException($"Payment gateway rejected order {order}: the card has expired");

    public static void LoadProfile()
        => throw new KeyNotFoundException("There is no user_profile with id 42");
}

internal sealed class DryRunHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var line = request.RequestUri!.Segments[^1];
        foreach (var part in (MultipartFormDataContent)request.Content!)
            if (part.Headers.ContentDisposition?.Name?.Trim('"') is "chat_data" or "caption" or "text")
                line += $" | {await part.ReadAsStringAsync(ct)}";
        Console.WriteLine($"\n[dry run] {line}");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true,\"result\":{\"message_id\":1}}") };
    }
}
