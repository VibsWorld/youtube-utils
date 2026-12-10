# youtube_utils

A .NET 10 console application for the **YouTube Data API v3**. By default it watches a video for new comments (and, optionally, a channel for new uploads) and emails you; with `--once` it lists every comment. It authenticates with OAuth 2.0 (Desktop app) and fetches data through native, typed `HttpClient` instances registered via `IHttpClientFactory`.

> Repository: <https://github.com/VibsWorld/youtube-utils>

## What it does

1. Resolves a video id from a raw id or a watch/shorts URL (prompted on launch if not passed).
2. Authenticates to Google (one-time browser consent, cached afterwards).
3. **Watch mode (default):** checks the newest `FetchCount` comments on every watched video every `IntervalSeconds` and emails you when a new comment or reply appears.
4. **Channel watch (optional):** when enabled, checks a channel's newest uploads every `IntervalSeconds`, emails you when a new video appears, and starts watching the comments on those new videos.
5. **One-shot mode (`--once`):** pages through `commentThreads.list` and prints every comment and reply, newest-first, optionally writing the full JSON snapshot to disk.

## Prerequisites

- **.NET 10 SDK** (or newer) — <https://dotnet.microsoft.com/download>
- A Google Cloud project with **YouTube Data API v3** enabled.
- An OAuth **Desktop app** client credential JSON containing `installed.client_id` and `installed.client_secret`.
- The OAuth consent screen in **Testing** status with your Google account added as a **Test user** — otherwise consent fails with `403 access_denied`.

Default credential path: `~/.claude/.credentials.google.json` (on Windows: `C:\Users\<you>\.claude\.credentials.google.json`).

## Credentials file

The app reads its OAuth credentials and cached token from one JSON file (`~/.claude/.credentials.google.json` by default; override with `--credentials`):

```json
{
  "installed": {
    "client_id": "…",
    "project_id": "…",
    "auth_uri": "https://accounts.google.com/o/oauth2/auth",
    "token_uri": "https://oauth2.googleapis.com/token",
    "auth_provider_x509_cert_url": "https://www.googleapis.com/oauth2/v1/certs",
    "client_secret": "…",
    "redirect_uris": ["http://localhost"]
  },
  "token": {
    "access_token": "…",
    "refresh_token": "…",
    "scope": "https://www.googleapis.com/auth/youtube.force-ssl",
    "token_type": "Bearer",
    "expires_at_utc": "2026-12-02T14:07:04+00:00"
  }
}
```

- `installed` is the OAuth desktop client (Google's `client_secret.json` format).
- `token` is added by the app on first consent and refreshed automatically.

Keep this file out of version control — both sections contain secrets.

## Run

```bash
dotnet run                # watch mode (default)
dotnet run -- --once      # one-shot listing of all comments
```

On launch the app asks you to paste a YouTube video URL or id — press Enter to use the sample video, or, when channel watch is on, press Enter to run channel-only (no seed video). Pass `--video <id|url>` to skip the prompt. The first run then opens your browser for consent. Approve it and the token is cached in the credentials file itself, under a `token` section; later runs skip the browser.

When a cached token exists, startup first shows a sign-in choice — press Enter to keep using it, or type `auth` to relaunch the Google consent dialog (useful for switching accounts or renewing a lapsed token). To skip the prompt and force the consent dialog, run `dotnet run -- --reauth`; non-interactive runs (redirected stdin) never block on the prompt.

### Parameters

| Parameter | Alias | Default | Description |
|-----------|-------|---------|-------------|
| `--video <id\|url>` | `-v` | prompted | Video id, or a `youtube.com/watch?v=`, `youtu.be/`, or Shorts URL. Repeatable. Prompted on launch if omitted (Enter → sample video, or channel-only when channel watch is on). |
| `--channel <id\|handle>` | — | _(none)_ | Channel id (`UC…`) or `@handle` to watch for new uploads. Passing it enables channel watch. |
| `--credentials <path>` | — | `~/.claude/.credentials.google.json` | Path to the OAuth client credentials JSON. |
| `--output <path>` | `-o` | _(none)_ | Write the full comment-thread JSON snapshot to this file. |
| `--limit <n>` | — | `0` (all) | Stop after `n` comment threads. |
| `--max-results <n>` | — | `100` | Results per page (YouTube max is 100). One-shot mode only. |
| `--watch` | `-w` | on | Poll for new comments and email on change (default). |
| `--once` | — | — | List all comments once, then exit (disables watch). |
| `--reauth` | — | — | Discard the cached Google token and re-run the consent dialog at startup. |
| `--help` | `-h` | — | Print usage. |

A bare (non-flag) argument is also treated as the video id/URL.

### Examples

```bash
# Watch for new comments (default)
dotnet run
dotnet run -- --video fY1cXdAry60
dotnet run -- --video "https://youtu.be/fY1cXdAry60"
dotnet run -- --video fY1cXdAry60 --video dQw4w9WgXcQ   # watch several videos

# Watch a channel's new uploads and their comments (press Enter at the prompt for channel-only)
dotnet run -- --channel @niftyguru4525

# Re-authorize with Google (e.g. after switching accounts, or when the cached
# refresh token has expired/been revoked), without the startup prompt
dotnet run -- --reauth
dotnet run -- --reauth --channel @niftyguru4525
dotnet run -- --reauth --once

# One-shot: list all comments, then exit
dotnet run -- --once
dotnet run -- --once --video dQw4w9WgXcQ
dotnet run -- --once --video "https://www.youtube.com/watch?v=fY1cXdAry60"
dotnet run -- --once --video fY1cXdAry60 --output comments.json
dotnet run -- --once --video fY1cXdAry60 --limit 25 --max-results 50
dotnet run -- --once --credentials "D:\secrets\google.json"
```

> `--` separates `dotnet run`'s own options from the application's arguments.

## Watch mode (background polling)

Watch mode is the **default** — `dotnet run` starts it directly. To do a one-shot listing instead, use `--once`:

```bash
dotnet run                              # watch (default)
dotnet run -- --once                    # list all comments once, then exit
dotnet run -- --video fY1cXdAry60       # watch a specific video
```

It checks the **newest `Polling.FetchCount`** comments (`order=time`, newest-first) on **every watched video** every `Polling.IntervalSeconds` seconds, keeps a baseline of known comment ids in memory, and sends an email whenever a new comment or reply appears — the body groups comments by video and carries the newest `Notifications.MaxCommentsInEmail` comments (`0` = all). Each poll also prints the latest 5 comments (newest first) across all watched videos. Each video's first successful poll only records the baseline — it does **not** email about pre-existing comments. Stop the watcher with Ctrl+C.

The video id is optional when channel watch is enabled: with no `--video`, the app still prompts for a video id — press Enter to run **channel-only** (no seed video), or paste an id to also watch that video. Either way it watches the channel for new uploads and automatically starts watching the comments on each new upload. The list of watched video ids grows as the channel uploads new videos.

Configuration (`appsettings.json`):

```json
{
  "Polling": {
    "IntervalSeconds": 60,
    "FetchCount": 50
  },
  "EmailSettings": {
    "FromEmail": "you@gmail.com",
    "FromName": "Your Name",
    "SmtpHost": "smtp.gmail.com",
    "SmtpPort": 587,
    "SmtpUsername": "you@gmail.com",
    "SmtpPassword": "your-gmail-app-password",
    "EnableSsl": true
  },
  "Notifications": {
    "Enabled": true,
    "Recipients": [ "recipient@example.com" ],
    "MaxCommentsInEmail": 10
  },
  "ChannelWatch": {
    "Enabled": false,
    "ChannelId": "UC…",
    "FetchCount": 10,
    "MaxVideosInEmail": 5,
    "IncludeMembershipCheck": true
  }
}
```

`FetchCount` is capped at YouTube's 100-per-page maximum. `appsettings.json` holds the SMTP password, so it is **git-ignored**. Copy `appsettings.example.json` to `appsettings.json` and fill in real values.

### Channel watch (new-upload notifications)

Set `ChannelWatch.Enabled` to `true` and `ChannelWatch.ChannelId` to a channel id (`UC…`), an `@handle`, or a legacy username — or pass `--channel <id|handle>` on the command line, which enables channel watch automatically. The watcher then:

1. Resolves the channel's uploads playlist (`channels.list` → `contentDetails.relatedPlaylists.uploads`).
2. Every `Polling.IntervalSeconds`, reads the newest `ChannelWatch.FetchCount` uploads (`playlistItems.list`, `order=date` → newest first).
3. Emails a summary of new videos (capped at `ChannelWatch.MaxVideosInEmail`, `0` = all) and prints the latest 5 uploads each poll. The first poll only records a baseline and never emails.
4. Adds each new video to the comment watcher's set of watched videos, so its comments are polled and emailed about too.

Stop the watcher with Ctrl+C.

#### Members-only vs. public videos

The YouTube Data API v3 has **no field** that marks a video as members-only. Two consequences worth knowing:

- **Members-only videos are never returned** in a channel's uploads `playlistItems.list` — nor in `search.list` — **even when the authenticated Google account is a channel member.** The Data API withholds them from those enumeration endpoints for everyone, so the watcher cannot auto-discover members-only uploads. A member account can still read one by its **explicit video id** (both `videos.list` and `commentThreads.list` work), e.g. `dotnet run -- --channel @niftyguru4525 --video 4OSvyY4Mbbw`.
- For videos the API **does** return (i.e. those in the uploads playlist), a hidden `statistics.viewCount` is the API's signature of restricted visibility. When `ChannelWatch.IncludeMembershipCheck` is `true` (the default), each new upload is labelled **"public"** or **"members-only (likely — view count hidden)"** in the console and email. This is a heuristic, not an authoritative flag — and because genuinely members-only videos never appear in the playlist, it in practice flags live/premiere or otherwise view-count-hidden videos rather than true members-only content.

## Development

```bash
git clone https://github.com/VibsWorld/youtube-utils.git
cd youtube-utils
dotnet build
dotnet run -- --help
```

There is no automated test suite yet.

## Output & ordering

One-shot mode (`--once`) prints:

- Threads in the API's `order=time`, i.e. **newest-first**.
- A reply shown indented directly under its parent (not re-sorted into global time order).
- Each line shows author, like count, and publish timestamp, followed by the comment text.

## Troubleshooting

| Symptom | Cause / fix |
|---------|-------------|
| `Error 403: access_denied` in the browser | Your Google account isn't a Test user on the consent screen (Testing status). Add it under **OAuth consent screen → Test users**. |
| `invalid_grant: Token has been expired or revoked` | The cached refresh token is dead — a consent screen left in **Testing** expires refresh tokens after 7 days, or access was revoked. The app discards the stale token and reopens the browser consent automatically. To force re-consent yourself, remove the `token` section from the credentials file and re-run. |
| `commentsDisabled` | The video has comments turned off. |
| Want to re-consent / switch accounts | Type `auth` at the startup prompt, pass `--reauth`, or remove the `token` section from the credentials file and re-run. |

## Project layout

```
youtube_utils/
├── Program.cs                  # composition root (DI + IHttpClientFactory)
├── App.cs                      # one-shot orchestration, paging, output
├── appsettings.json            # polling + email config (git-ignored; see example)
├── appsettings.example.json    # config template
├── Clients/                    # typed HttpClients
│   ├── OAuthClient.cs
│   ├── YouTubeDataClient.cs
│   └── AccessTokenHandler.cs
├── Auth/                       # OAuth flow + token cache
├── Models/                     # YouTube Data API response models
├── Options/                    # command-line options + config POCOs
├── Services/                   # background watcher + SMTP email sender
├── Utilities/                  # shared helpers (video id parsing)
└── docs/developer-guide.md     # developer documentation
```

See `docs/developer-guide.md` for architecture and internals.
