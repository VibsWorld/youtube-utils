# youtube_utils

A .NET 10 console application that lists every comment on a YouTube video using the **YouTube Data API v3**. It authenticates with OAuth 2.0 (Desktop app) and fetches comments through native, typed `HttpClient` instances registered via `IHttpClientFactory`.

> Repository: <https://github.com/VibsWorld/youtube-utils>

## What it does

1. Resolves a video id from a raw id or a watch/shorts URL.
2. Authenticates to Google (one-time browser consent, cached afterwards).
3. Pages through `commentThreads.list` (`part=snippet,replies`, plain text).
4. Prints top-level comments and their replies, newest-first.
5. Optionally writes the full JSON snapshot to disk.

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
dotnet run
```

The first run opens your browser for consent. Approve it and the token is cached in the credentials file itself, under a `token` section; later runs skip the browser.

### Parameters

| Parameter | Alias | Default | Description |
|-----------|-------|---------|-------------|
| `--video <id\|url>` | `-v` | `fY1cXdAry60` | Video id, or a `youtube.com/watch?v=`, `youtu.be/`, or Shorts URL. |
| `--credentials <path>` | — | `~/.claude/.credentials.google.json` | Path to the OAuth client credentials JSON. |
| `--output <path>` | `-o` | _(none)_ | Write the full comment-thread JSON snapshot to this file. |
| `--limit <n>` | — | `0` (all) | Stop after `n` comment threads. |
| `--max-results <n>` | — | `100` | Results per page (YouTube max is 100). |
| `--help` | `-h` | — | Print usage. |

A bare (non-flag) argument is also treated as the video id/URL.

### Examples

```bash
dotnet run -- --video dQw4w9WgXcQ
dotnet run -- --video "https://www.youtube.com/watch?v=fY1cXdAry60"
dotnet run -- --video "https://youtu.be/fY1cXdAry60"
dotnet run -- --video fY1cXdAry60 --output comments.json
dotnet run -- --video fY1cXdAry60 --limit 25 --max-results 50
dotnet run -- --credentials "D:\secrets\google.json"
```

> `--` separates `dotnet run`'s own options from the application's arguments.

## Development

```bash
git clone https://github.com/VibsWorld/youtube-utils.git
cd youtube-utils
dotnet build
dotnet run -- --help
```

There is no automated test suite yet.

## Output & ordering

- Threads print in the API's default `order=time`, i.e. **newest-first**.
- A reply is shown indented directly under its parent (not re-sorted into global time order).
- Each line shows author, like count, and publish timestamp, followed by the comment text.

## Troubleshooting

| Symptom | Cause / fix |
|---------|-------------|
| `Error 403: access_denied` in the browser | Your Google account isn't a Test user on the consent screen (Testing status). Add it under **OAuth consent screen → Test users**. |
| `commentsDisabled` | The video has comments turned off. |
| Want to re-consent / switch accounts | Remove the `token` section from the credentials file and re-run. |

## Project layout

```
youtube_utils/
├── Program.cs                  # composition root (DI + IHttpClientFactory)
├── App.cs                      # orchestration, paging, output
├── Clients/                    # typed HttpClients
│   ├── OAuthClient.cs
│   ├── YouTubeDataClient.cs
│   └── AccessTokenHandler.cs
├── Auth/                       # OAuth flow + token cache
├── Models/                     # YouTube Data API response models
├── Options/                    # command-line options
└── docs/developer-guide.md     # developer documentation
```

See `docs/developer-guide.md` for architecture and internals.
