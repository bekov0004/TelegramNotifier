# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [3.0.0] - Unreleased

Registration, options and `ITelegramNotifier` are used as before. Two things may need a change: code that touched the library's internal classes, and apps that run without a `BotToken` or `ChatId` — they must set `Enabled` to `false`.

### Added
- `ITelegramNotifier` can be injected into singletons and background services
- `MaxQueueSize` option (default: 1000) — the queue no longer grows without limit while Telegram is unreachable; dropped messages are counted in the log
- `ShutdownTimeout` option (default: 5 seconds) — a stopping app sends the waiting messages instead of losing them
- `TelegramNotifierOptions.HttpClientName` — the name of the library's `HttpClient`, for example to add a proxy; replaces `nameof(TelegramBackgroundWorker)`, the name itself is the same

### Changed
- The options are checked at startup: an enabled notifier without a valid `BotToken` or `ChatId` stops the app with an explanation
- The code is split by responsibility: `Delivery`, `Telegram`, `Reports`, `LiveCards`
- Log categories follow the new classes; all of them still start with `TelegramNotifier`

### Fixed
- A request that timed out was not retried; with live cards on, the error then stayed silent until the end of `LiveCardWindow`

### Removed
- Internal classes are no longer public: `TelegramBackgroundWorker`, `TelegramNotifierQueue`, `TelegramNotifierThrottle`, `TelegramMessage`, `TelegramExceptionMiddleware` and the class `TelegramNotifier` (use `ITelegramNotifier`)

---

## [2.2.1] - 2026-12-28

### Added
- Package icon

### Changed
- New README with a demo, screenshots and a "How it works" section; the library code is the same as in 2.2.0

---

## [2.2.0] - 2026-12-28

### Added
- Live error cards via `UseLiveCards` — one card per error that counts its repeats: an HTML widget in private chats, a rich message in groups and channels, and the ordinary report when Telegram refuses both
- `LiveCardWindow` option — how long a card counts repeats (default: 1 hour)

---

## [2.1.0] - 2026-12-28

### Added
- .NET 10 and .NET 11 support

### Fixed
- Messages with an unpaired `_`, `*`, `` ` `` or `[` were rejected by Telegram and lost — they are now sent again as plain text
- The default exception report and file captions are sent as plain text, so type names and paths appear unchanged
- The bot token was written to the application logs as part of the request URL — request logging of the library's `HttpClient` is now off
- An error in `ExceptionFormatter` replaced the original exception — the default report is now sent, with a note about the formatter error
- `UseTelegramNotifier()` always rethrows the application's own exception, even if the notifier fails

---

## [2.0.0] - 2026-06-04

### Added
- Three `AddTelegramNotifier` overloads: code-only, `IConfigurationSection`, and section + code override
- Exception type filtering via `ExcludedExceptionTypes` — supports subclass matching with `IsAssignableFrom`
- Duplicate throttling via `DuplicateThrottleWindow` — one notification per exception type per window
- App name and environment in notifications — auto-populated from `IHostEnvironment`, overridable manually
- `LogLevel` parameter in `SendMessageAsync` with emoji prefixes (🟢 INFO, 🟡 WARN, 🔴 ERROR, 🚨 CRIT)
- Custom exception formatter via `ExceptionFormatter` (`Func<Exception, HttpContext?, string>?`)
- Nullable reference types enabled project-wide (`<Nullable>enable</Nullable>`)

### Fixed
- `SendTextAsync` was always serializing `message_thread_id: null` — now conditionally added like `SendFileAsync`
- Exception caption could exceed Telegram's 1024-char limit — replaced with compact one-liner
- Markdown code fences (` ``` `) removed from `.txt` file content
- `ProcessAsync` was `public` but absent from `ITelegramNotifier` — made `private`
- `TelegramMessage` string properties lacked nullable annotations

### Changed
- `AddTelegramNotifier` now accepts `IConfigurationSection` instead of `IConfiguration` — no more hardcoded `"TelegramNotifier"` section name inside the library

### Breaking Changes
- `AddTelegramNotifier(IConfiguration, Action<TelegramNotifierOptions>?)` removed — replace with:
  ```csharp
  // Before
  services.AddTelegramNotifier(builder.Configuration);

  // After
  services.AddTelegramNotifier(builder.Configuration.GetSection("TelegramNotifier"));
  ```

---

## [1.0.1] - 2026-05-01

### Added
- Multi-target support: net6.0, net7.0, net8.0, net9.0
- Resilient message delivery: exponential backoff on HTTP failures
- Rate-limit handling — respects Telegram `Retry-After` header
- `MaxRetryCount` option (default: 3)

### Fixed
- Background worker double-registration in DI
- NuGet dependency versions made explicit

---

## [1.0.0] - 2026-04-01

### Added
- Initial release
- Send exceptions and log messages to Telegram via Bot API
- Messages > 2000 chars sent as `.txt` file attachments via `sendDocument`
- Asynchronous queue via `System.Threading.Channels` + `BackgroundService`
- Markdown formatting for all messages
- Forum topic support via `MessageThreadId`
- `Enabled` flag to silence all sending without removing registration
- `UseTelegramNotifier()` middleware for automatic unhandled exception capture
- `AddTelegramNotifier(IConfiguration)` DI extension
