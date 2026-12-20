# HotspotVideoHost

## Overview
A .NET Framework 4.8 WinForms helper that embeds a YouTube player (WebView2) as a child
window of the Unity app's window. The app controls it over stdin/stdout. The Windows build packager copies the
helpers into the build (`Assets/_Project/Desktop/Editor/DesktopBuild.cs`); the packager itself is outside
this folder.

## Interface
- Command line: `HotspotVideoHost.exe <parentHwnd> <videoId> <appId>` (`Program.cs`). `parentHwnd` must be a non-zero integer, `videoId` must match `[A-Za-z0-9_-]{11}`, and `appId` must match `[A-Za-z0-9.-]{1,150}`. Any other input exits silently.
- stdin commands, one per line (`Program.cs`): `close`, or `x y width height sound` (5 integers). Width or height <= 0 hides the player and pauses it; `sound == 1` unmutes. End of stdin closes the window.
- stdout status lines (`Program.cs`): `ready`, `playing`, `blocked`, `error:<code>`, `error:network`, `error:runtime`.
- NuGet dependency `Microsoft.Web.WebView2` 1.0.3537.50 (`HotspotVideoHost.csproj:10`).

## Invariants
- WebView2 only navigates to `https://<appId lowercased>/player`; other navigations and new windows are cancelled (`Program.cs`).
- That page is served from memory through `WebResourceRequested`, never from the network (`Program.cs`). Web messages are accepted only from that page.
- Host objects and DevTools are disabled (`Program.cs`).
- The form is borderless, outside the taskbar, and created as a `WS_CHILD` of `parentHwnd` (`Program.cs`). Per-monitor DPI awareness v2 is set.

## Side Effects
- WRITE: desktop-tools/HotspotVideoHost/Program.cs:73-76 | WebView2 user data folder (cookies, cache, YouTube state), created by `CoreWebView2Environment.CreateAsync` | `%WORKPLACE_STUDIO_DATA%/YouTube/` (fallback `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/YouTube/`)
- Environment read: `WORKPLACE_STUDIO_DATA` (`Program.cs:73`).
- Network: loads `https://www.youtube.com/iframe_api` and the YouTube embed player for `videoId` (`Program.cs`).
- Starts the WebView2 runtime processes (msedgewebview2).
- Background thread reads stdin (`Program.cs`, `:109-123`).

## Verification
- Run: `dotnet build desktop-tools/HotspotVideoHost/HotspotVideoHost.csproj -c Release`
