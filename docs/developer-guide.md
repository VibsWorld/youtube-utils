# youtube_utils — Developer Guide

This document describes the architecture and internals of the `youtube_utils` console application, which lists the comments of a YouTube video through the **YouTube Data API v3**.

Repository: <https://github.com/VibsWorld/youtube-utils>

## 1. Goals and scope

- **One-shot** (`--once`): read **all** comments (top-level threads + replies) for a single video.
- **Watch** (default): poll the **newest `Polling.FetchCount`** comments of every watched video on an interval and email on new comments.
- **Channel watch** (optional): poll the **newest `ChannelWatch.FetchCount`** uploads of a channel on an interval, email on new videos, and add those new uploads to the comment watcher's watched set.
- Authenticate with **OAuth 2.0** using a Desktop ("installed") client — no API key required.
- Use **native, typed `HttpClient`** instances registered through **`IHttpClientFactory`** (no hand-rolled `HttpClient`, no external REST SDK).
- Cache the OAuth token so consent happens only once.

## 2. Technology

| Concern | Choice |
|---------|--------|
| Runtime | .NET 10 (LTS) |
| Host / DI | `Microsoft.Extensions.Hosting` (`Host.CreateApplicationBuilder`) |
| HTTP | `Microsoft.Extensions.Http` (`AddHttpClient<T>`), `System.Net.Http.Json` |
| JSON | `System.Text.Json` (in-box) |
| OAuth loopback | Raw `System.Net.Sockets.TcpListener` (no admin/URL-ACL, no extra dependency) |

Target framework `net10.0`. NuGet packages: `Microsoft.Extensions.Hosting` 10.0.15 and `Microsoft.Extensions.Http` 10.0.15.

## 3. Architecture overview

```
Program.cs (composition root)
    │  registers options + credentials + typed clients + services
    ▼
App ──► YouTubeDataClient ──► AccessTokenHandler ──► ITokenProvider (TokenService)
                                   │                     │
                                   │                     ├──► TokenStore (credentials file)
                                   │                     └──► GoogleOAuthService ──► OAuthClient
                                   └── (adds "Authorization: Bearer …" header)
```

### 3.1 Composition root (`Program.cs`)

`Host.CreateApplicationBuilder` is used for configuration, logging and dependency injection. The key registrations:

```csharp
// Options + credentials (resolved once, injected as singletons)
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(LoadCredentials(options.CredentialsPath));

// Typed client for the Google OAuth token endpoint
builder.Services.AddHttpClient<OAuthClient>(c => c.BaseAddress = new Uri("https://oauth2.googleapis.com/"));

// Token pipeline
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddSingleton<GoogleOAuthService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<ITokenProvider>(sp => sp.GetRequiredService<TokenService>());

// Typed client for the Data API, with a bearer-token DelegatingHandler on its pipeline
builder.Services.AddTransient<AccessTokenHandler>();
builder.Services.AddHttpClient<YouTubeDataClient>(c =>
{
    c.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/");
    c.Timeout = TimeSpan.FromSeconds(60);
}).AddHttpMessageHandler<AccessTokenHandler>();
```

In watch mode (the default) the composition root additionally binds four config sections from `appsettings.json` — `Polling`, `EmailSettings`, `Notifications`, and `ChannelWatch` — registers an `IEmailSender` (`SmtpEmailSender`), and adds `CommentPollingService` as a hosted service, plus `ChannelPollingService` when channel watching is enabled (`--once` runs the one-shot `App` instead):

```csharp
builder.Services.AddSingleton(builder.Configuration.GetSection("Polling").Get<PollingOptions>() ?? new());
builder.Services.AddSingleton(builder.Configuration.GetSection("EmailSettings").Get<EmailSettings>() ?? new());
builder.Services.AddSingleton(builder.Configuration.GetSection("Notifications").Get<NotificationOptions>() ?? new());
builder.Services.AddSingleton(builder.Configuration.GetSection("ChannelWatch").Get<ChannelWatchOptions>() ?? new());
builder.Services.AddSingleton(new WatchedVideoRegistry()); // shared video-id list (seeded from --video, grown by ChannelPollingService)
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
if (options.Watch) builder.Services.AddHostedService<CommentPollingService>();
if (options.Watch && channelWatch.Enabled) builder.Services.AddHostedService<ChannelPollingService>();
```

## 4. Typed `HttpClient` clients

Two typed clients are injected by constructor — the idiomatic `IHttpClientFactory` pattern:

- **`OAuthClient`** — calls `POST /token` at `https://oauth2.googleapis.com/` for the authorization-code exchange and token refresh.
- **`YouTubeDataClient`** — calls `GET commentThreads` at `https://www.googleapis.com/youtube/v3/`.

**`AccessTokenHandler`** is a `DelegatingHandler` added to the `YouTubeDataClient` pipeline. Before each request it asks `ITokenProvider` for a current access token and sets `Authorization: Bearer <token>`. This keeps token handling out of the client's business logic.

Token acquisition is also triggered **eagerly** in `App.RunAsync()` before the first API call, so the interactive consent step is not bounded by the Data API client's `HttpClient.Timeout`.

## 5. Authentication flow (OAuth 2.0 authorization code)

```mermaid
%%{init: {'theme': 'base', 'themeVariables': { 'primaryColor': '#e1f5fe', 'primaryTextColor': '#0d47a1', 'primaryBorderColor': '#01579b', 'lineColor': '#37474f', 'secondaryColor': '#fff3e0', 'tertiaryColor': '#ffffff' }}}%%
sequenceDiagram
    autonumber
    participant App as Console App
    participant Loopback as LoopbackRedirectListener
    participant Browser
    participant Google as Google OAuth
    participant YT as YouTube Data API v3

    App->>App: Load credentials + cached token
    alt No valid cached token
        App->>Loopback: Start listener on 127.0.0.1 ephemeral port
        App->>Browser: Open authorization URL
        Browser->>Google: GET /o/oauth2/auth
        Google->>Browser: Redirect to redirect_uri with code
        Browser->>Loopback: GET /?code=...
        Loopback->>Loopback: Parse code, render HTML response
        Loopback-->>App: Return code
        App->>Google: POST /token (authorization_code)
        Google-->>App: access_token + refresh_token
        App->>App: Persist token to credentials file
    end
    loop While nextPageToken present
        App->>YT: GET /youtube/v3/commentThreads
        YT-->>App: Comment threads + nextPageToken
    end
    App->>App: Flatten threads + replies, print
```

Details worth knowing:

- **Loopback listener.** `LoopbackRedirectListener` binds a raw `TcpListener` to `127.0.0.1` on an ephemeral port, reads the browser's redirected GET, extracts `code` (or `error`), and replies with a small HTML page. This avoids the URL-ACL / admin privileges that `HttpListener` sometimes requires and needs no extra packages.
- **Request parameters.** `client_id`, `redirect_uri`, `response_type=code`, `scope=youtube.force-ssl`, `access_type=offline`, `prompt=consent`. `access_type=offline` + `prompt=consent` guarantee a refresh token.
- **Token lifetime.** `TokenService` keeps the token in memory and refreshes it when it is within 30 seconds of expiry. `TokenStore` persists it to the credentials file's `token` section (preserving the existing `installed` section).
- **Re-authorization.** A refresh token can die — Google expires **Testing**-status refresh tokens after 7 days, and revoked access or a password change produces the same error. `POST /token` then answers `400 invalid_grant`; `OAuthClient` surfaces that as `OAuthGrantException`, and `TokenService` drops the cached token (`TokenStore.Clear()`), reruns the consent flow, and carries on instead of failing every poll. Users can also force the consent dialog deliberately: startup offers `[Enter]` to keep the cached token or `[auth]` to re-consent, and `--reauth` skips the prompt. The prompt is skipped when no token is cached or stdin is redirected, so unattended runs never block.

## 6. Data retrieval and pagination (one-shot mode)

When no video is supplied on the command line, `Program.cs` prompts the user to paste a URL or id at launch — an empty response falls back to the sample video (or runs channel-only when channel watch is enabled in watch mode).

This is the `--once` path.

`App.RunAsync()`:

1. Resolves the video id (`VideoIdParser.Resolve`) from an id, `youtube.com/watch?v=`, `youtu.be/`, or Shorts URL.
2. Ensures the token is present.
3. Calls `YouTubeDataClient.ListCommentThreadsAsync` with `part=snippet,replies`, `textFormat=plainText`, `maxResults`, and the current `pageToken`.
4. Accumulates threads and follows `nextPageToken` until it is null (or `--limit` is reached).
5. Flattens each thread into its top-level comment followed by its replies, and prints them.

## 7. Background watcher and email notifications (watch mode)

`CommentPollingService` (a `BackgroundService`) drives the watch mode (the default). On startup it acquires the token once (so interactive consent isn't repeated per poll), then loops over every video in the shared `WatchedVideoRegistry`:

1. For each watched video, fetch the **newest `Polling.FetchCount`** comment threads (`order=time`, newest first) in a single API call, flattened with `CommentFlattener`. A per-video try/catch keeps one bad video from stopping the whole poll.
2. Diff the comment ids against an in-memory `HashSet` of known ids. New ids = new comments (or replies).
3. Each video's **first successful** poll only records the baseline and never emails; later new comments on a baselined video print and, if notifications are enabled, email a summary via `IEmailSender`.
4. Sleep for `Polling.IntervalSeconds`, then repeat. Ctrl+C cancels via the host's `stoppingToken`.

New-comment detection is id-based, so it does not flag edits or deletions — only genuinely new comments. The baseline is in-memory, so a restart re-baselines (see Extension points for a persistence idea). Each poll also prints the latest 5 comments (newest first) to the console, independent of whether anything new arrived.

`SmtpEmailSender` wraps the in-box `System.Net.Mail.SmtpClient` (no extra package), reading host/port/credentials from `EmailSettings` and recipients from `Notifications`. The email is plain text; each new comment is listed with author, timestamp, text, and its `youtube.com/watch?v=…&lc=…` permalink, capped at `Notifications.MaxCommentsInEmail` (newest first; `0` = all).

### 7.1 Channel-upload watcher

`ChannelPollingService` (a second `BackgroundService`, registered only when `ChannelWatch.Enabled` is true and a channel id is configured) watches a channel's uploads on the same interval:

1. Resolve the channel via `channels.list` (`part=snippet,contentDetails`, filtered by `id` for a `UC…` id or `forHandle` otherwise) to obtain `contentDetails.relatedPlaylists.uploads`.
2. Fetch the **newest `ChannelWatch.FetchCount`** items from that playlist (`playlistItems.list`, `part=snippet`, `order=date` → newest first; YouTube caps a page at 50).
3. Diff `snippet.resourceId.videoId` against an in-memory `HashSet` of known ids — the first poll only baselines; later new ids print and email via `IEmailSender`, capped at `ChannelWatch.MaxVideosInEmail` (`0` = all). Each poll also prints the latest 5 uploads, and every newly-detected video is added to the shared `WatchedVideoRegistry` so `CommentPollingService` starts watching its comments.

**Membership classification.** The Data API v3 has no members-only flag. Members-only videos are withheld from the uploads playlist and `search.list` **even for an authenticated channel member**, so the watcher never discovers them; a member can only read them by explicit video id (`videos.list` / `commentThreads.list`). For the videos that *are* in the uploads playlist, `ChannelPollingService` optionally labels each new upload by calling `videos.list` (`part=statistics`): a missing `statistics.viewCount` is treated as **"members-only (likely)"**, a present count as **"public"**. This is a heuristic, not authoritative — because genuine members-only videos never appear in the playlist, the label in practice flags live/premiere or otherwise view-count-hidden videos. Set `ChannelWatch.IncludeMembershipCheck` to `false` to skip the extra call.

## 8. Models

`Models/YouTubeModels.cs` holds the comment response DTOs — `CommentThreadListResponse`, `CommentThread`, `CommentThreadSnippet`, `Comment`, `CommentSnippet`, `CommentReplies`, `PageInfo`, plus `YouTubeErrorResponse`/`YouTubeApiException` for API errors. `Models/ChannelModels.cs` holds the channel/upload DTOs — `ChannelListResponse`, `ChannelItem`, `ChannelContentDetails`, `PlaylistItemListResponse`, `PlaylistItem`, `VideoListResponse`, `VideoItem`, `VideoStatistics`. Properties are mapped with `[JsonPropertyName]` to the API's camelCase field names.

`Services/WatchedVideoRegistry.cs` (with the `WatchedVideo` / `WatchedComment` working types) is the shared, thread-safe list of videos whose comments are being watched.

`Auth/Models.cs` holds `GoogleOAuthCredentials` (the credentials-file shape, including the cached token), `TokenResponse` (token endpoint), and `StoredToken` (the cached token, persisted in the credentials file).

## 9. Ordering

The one-shot listing (`--once`) does **not** re-sort results — it relies on the API's `order=time`, which returns threads **newest-first** by the top-level comment's publish time. Replies are nested under their parent, so a flattened list is not a strict global time sort. The watcher, by contrast, sorts client-side (by `PublishedAt` descending) for its "latest 5" console listing and the email body. There is no "oldest-first" server option (`order` accepts only `time` and `relevance`); a global/ascending sort is client-side work.

## 10. Security notes

- The OAuth **client secret is read at runtime** from the credentials JSON path — it is never hard-coded or committed.
- The cached token lives in the credentials file (`~/.claude/.credentials.google.json` by default), alongside the client secret, and is intentionally kept outside the repository.
- Tokens are never logged. The default `HttpClient` logging shown at `Information` level does not include the `Authorization` header.
- If secrets ever need to be committed, follow the project's password policy (blank them, commit, restore locally).
- The **SMTP password** lives in `appsettings.json`, which is git-ignored (commit `appsettings.example.json` instead); never commit the real value.

## 11. Extension points

- **API-key auth** — public comment reads also work with a plain API key (no OAuth). Add an alternative handler/client that appends `?key=…`, or switch the auth header, and the rest of the pipeline is unchanged.
- **Other endpoints** — `YouTubeDataClient` can gain `videos.list`, `search.list`, etc., by adding methods and models, reusing the same bearer-token handler.
- **Sorting** — add a client-side sort over the flattened comment list (e.g. ascending, or global chronological across top-level + replies).
- **Persist the watcher baseline** — the known-comment-id set currently lives in memory; serialize it to a file (like the token) so a restart doesn't re-baseline and miss comments that arrived while stopped.

## 12. Credentials file structure

The app reads both its OAuth client credentials and its cached token from a single JSON file — `~/.claude/.credentials.google.json` by default (override with `--credentials <path>`). It has two top-level sections:

```json
{
  "installed": {
    "client_id": "<your-client-id>.apps.googleusercontent.com",
    "project_id": "<gcp-project-id>",
    "auth_uri": "https://accounts.google.com/o/oauth2/auth",
    "token_uri": "https://oauth2.googleapis.com/token",
    "auth_provider_x509_cert_url": "https://www.googleapis.com/oauth2/v1/certs",
    "client_secret": "<your-client-secret>",
    "redirect_uris": ["http://localhost"]
  },
  "token": {
    "access_token": "<short-lived-access-token>",
    "refresh_token": "<long-lived-refresh-token>",
    "scope": "https://www.googleapis.com/auth/youtube.force-ssl",
    "token_type": "Bearer",
    "expires_at_utc": "2026-12-02T14:07:04+00:00"
  }
}
```

- **`installed`** — the OAuth 2.0 "Desktop app" client, in Google's standard `client_secret.json` format. The app reads `client_id` and `client_secret` (for the authorization and refresh calls) but models and preserves every field, so writing the `token` section back never drops anything.
- **`token`** — the cached token, added by this app on first consent and updated on every silent refresh. To force a fresh consent, type `auth` at the startup prompt, pass `--reauth`, or delete this section.

Both sections are secrets; the file lives outside the repository and must never be committed.

