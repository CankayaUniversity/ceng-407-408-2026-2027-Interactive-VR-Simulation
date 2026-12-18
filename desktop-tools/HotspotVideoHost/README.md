# HotspotVideoHost

## Overview
A .NET Framework 4.8 WinForms helper that embeds a YouTube player (WebView2) as a child
window of the Unity app's window. The app controls it over stdin/stdout. The Windows build packager copies the
helpers into the build (`../Launcher/Program.cs:108-109`); the packager itself is outside
this folder.

## Interface
- Command line: `HotspotVideoHost.exe <parentHwnd> <videoId> <appId>` (`Program.cs:18-26`). `parentHwnd` must be a non-zero integer, `videoId` must match `[A-Za-z0-9_-]{11}`, and `appId` must match `[A-Za-z0-9.-]{1,150}`. Any other input exits silently (`:20-22`).
- stdin commands, one per line (`Program.cs:109-139`): `close`, or `x y width height sound` (5 integers). Width or height <= 0 hides the player and pauses it; `sound == 1` unmutes. End of stdin closes the window.
- stdout status lines (`Program.cs:150-154`): `ready`, `playing`, `blocked`, `error:<code>`, `error:network`, `error:runtime`.
- NuGet dependency `Microsoft.Web.WebView2` 1.0.3537.50 (`HotspotVideoHost.csproj:10`).

## Invariants
- WebView2 only navigates to `https://<appId lowercased>/player`; other navigations and new windows are cancelled (`Program.cs:44-45`, `:81-82`).
- That page is served from memory through `WebResourceRequested`, never from the network (`Program.cs:91-97`). Web messages are accepted only from that page (`:86`).
- Host objects and DevTools are disabled (`Program.cs:79-80`).
- The form is borderless, outside the taskbar, and created as a `WS_CHILD` of `parentHwnd` (`Program.cs:46-49`, `:55-65`). Per-monitor DPI awareness v2 is set (`:23`).

## Side Effects
- WRITE: desktop-tools/HotspotVideoHost/Program.cs:72-74 | WebView2 user data folder (cookies, cache, YouTube state), created by `CoreWebView2Environment.CreateAsync` | `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/YouTube/`
- Network: loads `https://www.youtube.com/iframe_api` and the YouTube embed player for `videoId` (`Program.cs:169-181`).
- Starts the WebView2 runtime processes (msedgewebview2).
- Background thread reads stdin (`Program.cs:69`, `:109-123`).

## Verification
- Run: `dotnet build desktop-tools/HotspotVideoHost/HotspotVideoHost.csproj -c Release`
