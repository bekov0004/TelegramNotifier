using System.Text.Json;
using Microsoft.AspNetCore.Http;
using TelegramNotifier.Models;
using TelegramNotifier.Services;
using Xunit;

namespace TelegramNotifier.Tests;

public class LiveCardTests
{
    private static Task<TestHost> StartAsync(string chatId, Action<TelegramNotifierOptions>? configure = null) => TestHost.StartAsync(o =>
    {
        o.ChatId = chatId;
        o.UseLiveCards = true;
        o.ApplicationName = "Shop";
        o.LiveCardUpdateInterval = TimeSpan.FromMilliseconds(100);
        configure?.Invoke(o);
    });

    private static Exception Thrown(string message)
    {
        try { throw new InvalidOperationException(message); }
        catch (Exception ex) { return ex; }
    }

    private static int Count(Request request) => JsonDocument.Parse(request["chat_data"]!).RootElement.GetProperty("n").GetInt32();
    private static string Rich(Request request) => JsonDocument.Parse(request["rich_message"]!).RootElement.GetProperty("html").GetString()!;

    [Fact]
    public async Task Private_chat_gets_one_widget_that_counts_repeats()
    {
        await using var host = await StartAsync("111");
        var context = new DefaultHttpContext { Request = { Method = "GET", Path = "/orders" } };

        await host.Notifier.SendExceptionAsync(Thrown("order 1"), context);
        var card = await host.Telegram.NextAsync();
        var report = await host.Telegram.NextAsync();

        // Another id in the message is still the same error
        await Task.WhenAll(Enumerable.Range(2, 50).Select(i => Task.Run(() => host.Notifier.SendExceptionAsync(Thrown($"order {i}"), context))));
        Request edit;
        do edit = await host.Telegram.NextAsync(); while (Count(edit) < 51);

        Assert.Equal("sendWidget", card.Method);
        Assert.Equal(1, Count(card));
        Assert.Contains("InvalidOperationException", card["html"]);
        Assert.Contains("Shop", card["caption"]);
        Assert.Equal("sendDocument", report.Method);
        Assert.Equal("true", report["disable_notification"]);
        Assert.Equal("{\"message_id\":77}", report["reply_parameters"]);
        Assert.Equal("editMessageWidgetData", edit.Method);
        Assert.Equal("77", edit["message_id"]);
        Assert.Equal(51, Count(edit));
        Assert.True(await host.Telegram.IsQuietAsync());
    }

    [Theory]
    [InlineData("-1001234567890")]
    [InlineData("@channel")]
    public async Task Group_and_channel_get_a_rich_message_that_counts_repeats(string chatId)
    {
        await using var host = await StartAsync(chatId, o => o.MessageThreadId = 6);

        await host.Notifier.SendExceptionAsync(Thrown("boom"));
        var card = await host.Telegram.NextAsync();
        await host.Notifier.SendExceptionAsync(Thrown("boom"));
        var edit = await host.Telegram.NextAsync();

        Assert.Equal("sendRichMessage", card.Method);
        Assert.Equal("6", card["message_thread_id"]);
        Assert.Contains("×1<", Rich(card));
        Assert.Contains("EXCEPTION REPORT", Rich(card));
        Assert.Equal("editMessageText", edit.Method);
        Assert.Null(edit["message_thread_id"]);
        Assert.Contains("×2<", Rich(edit));
        Assert.True(await host.Telegram.IsQuietAsync());
    }

    [Fact]
    public async Task Refused_card_falls_back_to_the_ordinary_report()
    {
        await using var host = await StartAsync("111");
        host.Telegram.Respond = r => r.Method is "sendWidget" or "sendRichMessage" ? FakeTelegram.Rejects("not supported") : null;

        await host.Notifier.SendExceptionAsync(Thrown("boom_x"));

        Assert.Equal("sendWidget", (await host.Telegram.NextAsync()).Method);
        Assert.Equal("sendRichMessage", (await host.Telegram.NextAsync()).Method);
        var text = await host.Telegram.NextAsync();
        Assert.Equal("sendMessage", text.Method);
        Assert.Null(text["parse_mode"]);
        Assert.Contains("boom_x", text["text"]);

        await host.Notifier.SendExceptionAsync(Thrown("boom_x"));
        Assert.True(await host.Telegram.IsQuietAsync());
    }

    [Fact]
    public async Task Deleted_card_is_replaced_at_the_next_repeat()
    {
        await using var host = await StartAsync("-1");
        host.Telegram.Respond = r => r.Method == "editMessageText" ? FakeTelegram.Rejects("message to edit not found") : null;

        await host.Notifier.SendExceptionAsync(Thrown("boom"));
        await host.Telegram.NextAsync();
        await host.Notifier.SendExceptionAsync(Thrown("boom"));
        await host.Telegram.NextAsync();
        await host.Telegram.IsQuietAsync();
        await host.Notifier.SendExceptionAsync(Thrown("boom"));

        Assert.Equal("sendRichMessage", (await host.Telegram.NextAsync()).Method);
    }

    [Fact]
    public async Task Different_errors_get_different_cards()
    {
        await using var host = await StartAsync("-1");

        await host.Notifier.SendExceptionAsync(Thrown("one"));
        await host.Notifier.SendExceptionAsync(new ArgumentException("two"));

        Assert.Contains("InvalidOperationException", Rich(await host.Telegram.NextAsync()));
        Assert.Contains("ArgumentException", Rich(await host.Telegram.NextAsync()));
    }

    [Fact]
    public void Error_gets_a_new_card_after_the_window()
    {
        var registry = new LiveCardRegistry();
        var hour = TimeSpan.FromHours(1);
        var start = DateTimeOffset.UtcNow;
        bool Register(double minutes, out LiveCard card) => registry.Register("k", () => new LiveCard { Key = "k" }, hour, start.AddMinutes(minutes), out card);

        Assert.True(Register(0, out var first));
        registry.MarkSent(first, LiveCardKind.Widget, 1, 1);
        Assert.False(Register(59, out _));
        Assert.True(Register(61, out var second));

        Assert.NotSame(first, second);
        Assert.Equal(1, first.Buckets[0]);
        Assert.Equal(1, first.Buckets[23]);
        // The first card still has a repeat to show
        Assert.Same(first, registry.NextOutdated(hour, start.AddMinutes(62)));
    }

    [Fact]
    public void Exception_text_cannot_add_html_or_placeholders()
    {
        var card = new LiveCard { Type = "E", Message = "</div><script>alert(1)</script>{{stack}}\0", Source = "<b>", Report = "</pre><h1>", Frames = new[] { "<frame>" } };

        var widget = LiveCardRenderer.Widget(card)!;
        var rich = LiveCardRenderer.RichMessage(card, new LiveCardState(1, default, default, new int[24]));

        Assert.DoesNotContain("<script>alert", widget);
        Assert.Contains("{{stack}}", widget);
        Assert.False(widget.Contains('\0'));
        Assert.DoesNotContain("<frame>", widget);
        Assert.DoesNotContain("<h1>", rich);
        Assert.DoesNotContain("<script>", rich);
    }

    [Fact]
    public void Largest_card_fits_into_a_widget()
    {
        var random = new Random(1); // text that hardly compresses
        string Text(int length) => new(Enumerable.Range(0, length).Select(_ => (char)random.Next('А', 'я')).ToArray());
        var card = new LiveCard { Type = Text(500), Message = Text(5000), Source = Text(500), Frames = Enumerable.Range(0, 5).Select(_ => Text(90)).ToList() };

        Assert.NotNull(LiveCardRenderer.Widget(card));
        Assert.True(LiveCardRenderer.WidgetData(new LiveCardState(int.MaxValue, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, Enumerable.Repeat(int.MaxValue, 24).ToArray())).Length <= 1024);
    }

    [Fact]
    public void Frames_are_short_and_show_application_code_first()
    {
        var frames = LiveCardRenderer.ShortFrames(string.Join("\r\n",
            "   at System.Collections.Generic.Dictionary`2.get_Item(TKey key)",
            @"   at Shop.Services.OrderService.Create(Int32 id, String name) in C:\src\Shop\OrderService.cs:line 42",
            "--- End of stack trace from previous location ---",
            "   в Shop.Api.Orders.Post(Int32 id) в /src/Orders.cs:строка 7"));

        Assert.Equal(new[] { "OrderService.Create  OrderService.cs:42", "Orders.Post  Orders.cs:7" }, frames);
    }
}
