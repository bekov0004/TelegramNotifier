<!--
  One README for GitHub and nuget.org. nuget.org escapes raw HTML, so `dotnet pack` builds the package README from this file:
  it drops the github:start..github:end blocks and unwraps the nuget:start..nuget:end comments (see TelegramNotifier.csproj).
  Keep the empty line before each github:end: without it GitHub hides the text that follows.
-->
<!-- github:start -->
<p align="center">
  <img alt="TelegramNotifier logo" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/logo.png" width="128">
</p>

<h1 align="center">TelegramNotifier</h1>

<p align="center">
  Sends your app's exceptions and log messages to Telegram: a background queue, retries
  and optional live cards that count repeats instead of flooding the chat.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/TelegramNotifier"><img alt="NuGet version" src="https://img.shields.io/nuget/v/TelegramNotifier?color=0088cc"></a>
  <a href="https://www.nuget.org/packages/TelegramNotifier"><img alt="NuGet downloads" src="https://img.shields.io/nuget/dt/TelegramNotifier?color=0088cc"></a>
  <img alt=".NET 6 to 11" src="https://img.shields.io/badge/.NET-6%20%E2%80%93%2011-512bd4">
</p>

<p align="center">
  <img alt="A live error card counting the repeats of one error and drawing them on a chart" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/demo.gif" width="400">
</p>

<!-- github:end -->
<!-- nuget:start
![TelegramNotifier](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/banner.png)

Sends your app's exceptions and log messages to Telegram: a background queue, retries
and optional live cards that count repeats instead of flooding the chat.

[![NuGet version](https://img.shields.io/nuget/v/TelegramNotifier?color=0088cc)](https://www.nuget.org/packages/TelegramNotifier)
[![NuGet downloads](https://img.shields.io/nuget/dt/TelegramNotifier?color=0088cc)](https://www.nuget.org/packages/TelegramNotifier)
![.NET 6 to 11](https://img.shields.io/badge/.NET-6%20%E2%80%93%2011-512bd4)

![A live error card counting the repeats of one error and drawing them on a chart](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/demo.gif)
nuget:end -->

## What is it?

TelegramNotifier tells you in Telegram when something breaks in your app. Add it once, and every
unhandled exception arrives in your chat; send your own messages from anywhere in the code.

- **One line to catch everything.** `app.UseTelegramNotifier()` reports unhandled exceptions and rethrows them, so your app behaves as before.
- **Live error cards.** Set `UseLiveCards` and get one card per error that counts its repeats, instead of a message for each.
- **Does not slow requests down.** Messages go to an in-memory queue and are sent in the background.
- **Resilient.** Retries with growing delays, and waits as long as Telegram asks when it limits the rate.
- **No flood.** Skip exception types you do not care about, and suppress duplicates within a time window.
- **Fits your chat.** Private chats, groups, channels and forum topics; reports over 2000 characters arrive as a `.txt` file.

## Screenshots

*Live error cards, rendered in a browser from the card's own HTML with sample data; fonts and colors in Telegram depend on the app and its theme. The light theme is on the left, the dark one on the right.*

<!-- github:start -->
<table>
  <tr>
    <th width="50%">Light</th>
    <th width="50%">Dark</th>
  </tr>
  <tr>
    <td><img alt="First error, light theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/01-first.png"></td>
    <td><img alt="First error, dark theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/01-first-dark.png"></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><b>First error</b>: the type, the message and the request where it happened</td>
  </tr>
  <tr>
    <td><img alt="Repeats, light theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/02-repeats.png"></td>
    <td><img alt="Repeats, dark theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/02-repeats-dark.png"></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><b>Repeats</b>: the same card counts them and shows when they happened</td>
  </tr>
  <tr>
    <td><img alt="Stack trace, light theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/03-stack.png"></td>
    <td><img alt="Stack trace, dark theme" src="https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/03-stack-dark.png"></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><b>Stack trace</b>: your own code first</td>
  </tr>
</table>

<!-- github:end -->
<!-- nuget:start
| Light | Dark |
|:---:|:---:|
| ![First error, light theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/01-first.png) | ![First error, dark theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/01-first-dark.png) |
| **First error**: the type, the message and the request where it happened | |
| ![Repeats, light theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/02-repeats.png) | ![Repeats, dark theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/02-repeats-dark.png) |
| **Repeats**: the same card counts them and shows when they happened | |
| ![Stack trace, light theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/03-stack.png) | ![Stack trace, dark theme](https://raw.githubusercontent.com/bekov0004/TelegramNotifier/main/docs/screenshots/03-stack-dark.png) |
| **Stack trace**: your own code first | |
nuget:end -->

## Installation

```bash
dotnet add package TelegramNotifier
```

See [CHANGELOG.md](https://github.com/bekov0004/TelegramNotifier/blob/main/CHANGELOG.md) for release history.

## Usage

Create a bot with [@BotFather](https://t.me/BotFather), [find your `ChatId`](#how-to-get-chatid), and add two lines:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddTelegramNotifier(builder.Configuration.GetSection("TelegramNotifier"));

var app = builder.Build();

app.UseTelegramNotifier(); // reports unhandled exceptions

app.Run();
```

```json
// appsettings.json
{
  "TelegramNotifier": {
    "BotToken": "YOUR_BOT_TOKEN",
    "ChatId": "-100XXXXXXXXXX"
  }
}
```

> **Note:** do not commit a real `BotToken`. Keep it in an environment variable
> (`TelegramNotifier__BotToken`) or a secrets manager.

If your app has its own exception handler (`UseExceptionHandler`, for example), put `UseTelegramNotifier()`
after it. A handler that sits closer to the endpoint swallows the exception before it gets here.

### Send a message with log level

```csharp
await _notifier.SendMessageAsync("Server started");                              // 🟢 [INFO]
await _notifier.SendMessageAsync("Queue is 80% full", LogLevel.Warning);         // 🟡 [WARN]
await _notifier.SendMessageAsync("Database unavailable", LogLevel.Error);        // 🔴 [ERROR]
await _notifier.SendMessageAsync("Service crashed", LogLevel.Critical);          // 🚨 [CRIT]
```

### Send an exception manually

```csharp
try
{
    // ...
}
catch (Exception ex)
{
    await _notifier.SendExceptionAsync(ex);
}
```

### Inject into a controller

```csharp
public class OrdersController : ControllerBase
{
    private readonly ITelegramNotifier _notifier;

    public OrdersController(ITelegramNotifier notifier)
    {
        _notifier = notifier;
    }

    [HttpPost]
    public async Task<IActionResult> Create(OrderDto dto)
    {
        await _notifier.SendMessageAsync($"New order: {dto.Id}", LogLevel.Information);
        return Ok();
    }
}
```

### Other ways to register

From code only:

```csharp
builder.Services.AddTelegramNotifier(options =>
{
    options.BotToken = "YOUR_BOT_TOKEN";
    options.ChatId = "-100XXXXXXXXXX";
});
```

From `appsettings.json`, with some options set in code:

```csharp
builder.Services.AddTelegramNotifier(
    builder.Configuration.GetSection("TelegramNotifier"),
    options =>
    {
        options.DuplicateThrottleWindow = TimeSpan.FromMinutes(5);
        options.ExcludedExceptionTypes.Add(typeof(OperationCanceledException));
    });
```

## Options (`TelegramNotifierOptions`)

| Property                 | Type              | Default      | Description                                              |
|--------------------------|-------------------|--------------|----------------------------------------------------------|
| `BotToken`               | `string`          | —            | Telegram bot token                                       |
| `ChatId`                 | `string`          | —            | Target chat or group ID                                  |
| `Enabled`                | `bool`            | `true`       | Master switch — set to `false` to silence all sending    |
| `MessageThreadId`        | `int?`            | `null`       | Topic ID for forum groups                                |
| `MaxRetryCount`          | `int`             | `3`          | Max retry attempts on HTTP failure                       |
| `MaxQueueSize`           | `int`             | `1000`       | How many messages may wait; when full, new ones are dropped |
| `ShutdownTimeout`        | `TimeSpan`        | 5 seconds    | How long a stopping app waits for the queue to be sent   |
| `ApplicationName`        | `string?`         | auto         | App name shown in notifications (auto-filled from host)  |
| `EnvironmentName`        | `string?`         | auto         | Environment shown in notifications (auto-filled from host)|
| `DuplicateThrottleWindow`| `TimeSpan`        | `Zero`       | Suppress duplicate exception types within this window    |
| `ExcludedExceptionTypes` | `ICollection<Type>`| `[]`        | Exception types (and subclasses) to never send           |
| `UseLiveCards`           | `bool`            | `false`      | One card per error that counts its repeats               |
| `LiveCardWindow`         | `TimeSpan`        | 1 hour       | How long a card counts repeats                           |
| `ExceptionFormatter`     | `Func<Exception, HttpContext?, string>?` | `null` | Custom formatter for exception body    |

The options are checked when the app starts: without a valid `BotToken` and `ChatId` it does not start and says why.
To run without Telegram, for example in development, set `Enabled` to `false`.

## Live error cards

One card per error instead of a message for every repeat:

```csharp
options.UseLiveCards = true;
options.LiveCardWindow = TimeSpan.FromHours(1); // default
```

The card shows the error, where it happened, how many times and when. Repeats update it silently.

| Chat | What is sent |
|------|--------------|
| Private chat with the bot (positive `ChatId`) | [HTML widget](https://core.telegram.org/bots/widgets) with a chart, stack trace and copy button. The full report follows as a silent `.txt` reply |
| Group, forum topic or channel | Rich message with a counter, chart and collapsible report |
| Telegram refuses both | The ordinary report. Its repeats are not shown |

- The same error means the same exception type thrown at the same place in the code, even with another message.
- After `LiveCardWindow` a repeating error gets a new card, with a notification.
- `DuplicateThrottleWindow` and `ExceptionFormatter` are not used for exceptions while live cards are on.
- Counters are kept in memory: after a restart, the error gets a new card.
- Widgets need a recent Telegram app. Older apps show only the caption.

To try them with a test bot, run the demo from this repository:

```bash
dotnet run --project samples/TelegramNotifier.Demo
```

## Exception filtering

Suppress specific exception types (including subclasses):

```csharp
options.ExcludedExceptionTypes.Add(typeof(OperationCanceledException));
options.ExcludedExceptionTypes.Add(typeof(BadHttpRequestException));
```

## Duplicate throttling

Prevent the same exception type from flooding Telegram:

```csharp
options.DuplicateThrottleWindow = TimeSpan.FromMinutes(5);
```

One notification per exception type per 5 minutes.

## Custom exception formatter

Override the default exception body format:

```csharp
options.ExceptionFormatter = (ex, ctx) =>
    $"Error: {ex.Message}\nPath: {ctx?.Request.Path}\nTime: {DateTime.UtcNow}";
```

If the result exceeds 2000 characters it is sent as a `.txt` file — the caption stays auto-generated.

## How to get ChatId

### Private chat with the bot

1. Send any message to your bot
2. Open: `https://api.telegram.org/bot<YOUR_BOT_TOKEN>/getUpdates`
3. Find `"chat": { "id": 123456789 }` — that is your `ChatId`

### Group

1. Add the bot to the group and send a message
2. Open the same `getUpdates` URL
3. Find `"chat": { "id": -1001234567890 }` — group IDs are negative

### Forum group (topics)

- `ChatId` — the group ID
- `MessageThreadId` — the topic ID (visible in the URL when you open a topic)

> If `getUpdates` returns nothing, make sure no webhook is set:
> `https://api.telegram.org/bot<YOUR_BOT_TOKEN>/deleteWebhook`

## How it works

`SendMessageAsync` and `SendExceptionAsync` only put a message into an in-memory queue. A `BackgroundService`
takes messages from it one by one and calls the Telegram Bot API through `IHttpClientFactory`.

- A network error, a timeout, a `5xx` or a `429` is retried up to `MaxRetryCount` times: after 1, 2, 4... seconds, or after the time Telegram asks for.
- `SendMessageAsync` accepts Telegram's Markdown. If Telegram cannot parse it, the text is sent again as plain text.
- The queue holds up to `MaxQueueSize` messages. When it is full, new messages are dropped and the log says how many; your requests never wait for Telegram.
- A stopping app sends what is waiting for up to `ShutdownTimeout`. The queue is not saved to disk: the rest is lost, and so is everything if the process is killed.
- The bot token is part of the request address, so request logging of the library's `HttpClient` is off.

The code is split by responsibility:

| Folder | What it does |
|--------|--------------|
| `Services` | `ITelegramNotifier`: decides what is sent and in which form |
| `Reports` | Turns an exception into text, suppresses duplicates |
| `Delivery` | The queue, the background worker and the kinds of messages. A new kind is a new `IDelivery` class |
| `Telegram` | The only code that calls the Bot API: requests, retries, answers |
| `LiveCards` | Counts repeats, draws the cards and updates them |
| `Extensions`, `Middleware`, `Models` | Registration, exception middleware and options |

## Requirements

- .NET 6, 7, 8, 9, 10 or 11.
- Access to `api.telegram.org` from the server.
- A Telegram bot that is allowed to write to the chat.
