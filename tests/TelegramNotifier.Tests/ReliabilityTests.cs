using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TelegramNotifier.Extensions;
using TelegramNotifier.Models;
using Xunit;

namespace TelegramNotifier.Tests;

public class ReliabilityTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Full_queue_drops_new_messages_and_logs_how_many()
    {
        await using var host = await TestHost.StartAsync(o => o.MaxQueueSize = 2);
        using var release = new ManualResetEventSlim();
        host.Telegram.Respond = _ => { release.Wait(Limit); return null; };

        await host.Notifier.SendMessageAsync("m0");
        await host.Telegram.NextAsync(); // the worker is busy with it, the queue is empty
        for (var i = 1; i <= 5; i++)
            await host.Notifier.SendMessageAsync($"m{i}");
        release.Set();

        Assert.EndsWith("m1", (await host.Telegram.NextAsync())["text"]);
        Assert.EndsWith("m2", (await host.Telegram.NextAsync())["text"]);
        Assert.True(await host.Telegram.IsQuietAsync());
        Assert.Contains(host.Logs.Lines, line => line.StartsWith("Warning") && line.Contains("3 message(s) were dropped"));
    }

    [Fact]
    public async Task Dropped_card_is_sent_at_the_next_repeat()
    {
        await using var host = await TestHost.StartAsync(o => { o.MaxQueueSize = 1; o.UseLiveCards = true; });
        using var release = new ManualResetEventSlim();
        host.Telegram.Respond = _ => { release.Wait(Limit); return null; };
        var error = new InvalidOperationException("again");

        await host.Notifier.SendMessageAsync("busy");
        await host.Telegram.NextAsync();
        await host.Notifier.SendMessageAsync("waiting");
        await host.Notifier.SendExceptionAsync(error); // no room
        release.Set();
        await host.Telegram.NextAsync();
        await host.Notifier.SendExceptionAsync(error);

        Assert.Equal("sendWidget", (await host.Telegram.NextAsync()).Method);
    }

    [Fact]
    public async Task Stopping_application_sends_what_is_waiting()
    {
        var host = await TestHost.StartAsync();
        host.Telegram.Respond = _ => { Thread.Sleep(50); return null; };

        for (var i = 0; i < 10; i++)
            await host.Notifier.SendMessageAsync($"m{i}");
        await host.DisposeAsync();

        for (var i = 0; i < 10; i++)
            Assert.EndsWith($"m{i}", (await host.Telegram.NextAsync())["text"]);
    }

    [Fact]
    public async Task Stopping_application_does_not_wait_longer_than_allowed()
    {
        var host = await TestHost.StartAsync(o => { o.ShutdownTimeout = TimeSpan.FromMilliseconds(200); o.MaxRetryCount = 10; });
        host.Telegram.Respond = _ => new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway);

        await host.Notifier.SendMessageAsync("first");
        await host.Notifier.SendMessageAsync("second");
        await host.Telegram.NextAsync();
        var watch = Stopwatch.StartNew();
        await host.DisposeAsync();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"stopped after {watch.Elapsed}");
        Assert.Contains(host.Logs.Lines, line => line.StartsWith("Warning") && line.Contains("before 2 Telegram message(s) were sent"));
    }

    [Fact]
    public async Task Timeout_is_retried()
    {
        await using var host = await TestHost.StartAsync(o => o.UseLiveCards = true);
        var isFirst = true;
        host.Telegram.Respond = _ =>
        {
            if (!isFirst) return null;
            isFirst = false;
            throw new TaskCanceledException("timeout");
        };

        await host.Notifier.SendExceptionAsync(new InvalidOperationException("slow"));

        Assert.Equal("sendWidget", (await host.Telegram.NextAsync()).Method);
        Assert.Equal("sendWidget", (await host.Telegram.NextAsync()).Method);
    }

    [Theory]
    [InlineData(null, "1", "BotToken")]
    [InlineData("YOUR_BOT_TOKEN", "1", "BotToken")]
    [InlineData("123:SECRET\n", "1", "BotToken")]
    [InlineData("123:SECRET", "", "ChatId")]
    [InlineData("123:SECRET", "-100XXXXXXXXXX", "ChatId")]
    public async Task Wrong_settings_stop_the_application_with_an_explanation(string? token, string chatId, string setting)
    {
        using var host = Build(o => { o.BotToken = token!; o.ChatId = chatId; });

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains($"{setting} is missing", error.Message);
        Assert.DoesNotContain("SECRET", error.Message);
    }

    [Theory]
    [InlineData("-1001234567890")]
    [InlineData("@my_channel")]
    public async Task Group_and_channel_ids_are_accepted(string chatId)
    {
        using var host = Build(o => { o.BotToken = TestHost.Token; o.ChatId = chatId; });
        await host.StartAsync();
        await host.StopAsync();
    }

    [Fact]
    public async Task Disabled_notifier_needs_no_settings()
    {
        using var host = Build(o => o.Enabled = false);
        await host.StartAsync();
        await host.Services.GetRequiredService<Services.ITelegramNotifier>().SendMessageAsync("nobody hears this");
        await host.StopAsync();
    }

    private static IHost Build(Action<TelegramNotifierOptions> configure)
        => new HostBuilder().ConfigureServices(services => services.AddTelegramNotifier(configure)).Build();
}
