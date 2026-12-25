# LG webOS DTS & TrueHD Enabler for Emby

> **Status:** `v1.1.0` — verified live on Emby Server `4.10.3.0` + LG OLED G5 (webOS 25) with `dts_restore_plus` and Denon AVR-X3500H over eARC (`DTS-HD MA` and `Dolby TrueHD / Atmos` Direct Play, 0% transcoding).

<p align="center">
  <img src="src/thumb.png" alt="LG webOS DTS & TrueHD Enabler" width="480" />
</p>

An update-safe **Emby Server plugin** that lets rooted LG webOS TVs running [`dts_restore_plus`](https://github.com/josippapez/dts_restore_plus) **Direct Play DTS, DTS-HD MA, and Dolby TrueHD** in the official **Emby for LG** app — without server-side audio transcoding.

## Why this plugin exists

The official **Emby for LG** webOS app determines DTS/TrueHD support using a hardcoded TV model-year check rather than querying the TV's actual GStreamer capabilities. Even after restoring DTS and TrueHD decoding/eARC passthrough on a rooted LG TV (such as LG C5 / G5 / C2 / G2 / C1 / CX) via `dts_restore_plus`, Emby for LG still omits `dts`, `dca`, and `truehd` from the `DeviceProfile` it sends to Emby Server — forcing unnecessary audio transcoding.

This plugin fixes the problem cleanly on the server side:
- Hooks Emby's `PlaybackInfo` route (`POST /Items/{Id}/PlaybackInfo`) via a native `IHasRequestFilter` — **no core DLL patches**, survives Emby Server updates.
- Augments the incoming `DeviceProfile` **only** for the LG webOS TV(s) you configure.
- Provides a native **Emby Dashboard Settings UI** (`BasePluginSimpleUI`) — no manual config files or restarts required when changing settings.
- Completely non-destructive: remove the single `.dll` file and restart Emby to revert 100%.

## Requirements

- **Emby Server** `4.8+` (verified on `4.10.3.0`, including Docker images such as `lscr.io/linuxserver/emby`).
- A **rooted LG webOS TV** with [`dts_restore_plus`](https://github.com/josippapez/dts_restore_plus) (**DTS Enabler**) installed and active.
- For **DTS-HD MA** and **Dolby TrueHD / Atmos** bitstream passthrough: an eARC-capable AV receiver or soundbar, TV **Digital Sound Output** set to **Pass Through**, and **DTS-HD and TrueHD** enabled in DTS Enabler.

## Installation

1. Download `Emby.LgDtsEnabler.dll` from the [Releases](../../releases) page (or build it from source below).
2. Copy `Emby.LgDtsEnabler.dll` into your Emby Server's `plugins/` folder:
   - **Docker (`linuxserver/emby` / official):** `/config/plugins/Emby.LgDtsEnabler.dll`
   - **Linux native:** `/var/lib/emby/plugins/Emby.LgDtsEnabler.dll`
   - **Windows:** `%AppData%\Emby-Server\programdata\plugins\Emby.LgDtsEnabler.dll`
3. Restart Emby Server.
4. Open **Emby Dashboard → Settings → Plugins → LG webOS DTS & TrueHD Enabler** and configure your TV.

## Configuration & Finding Your LG TV's Device ID / Model Name

In **Settings → Plugins → LG webOS DTS & TrueHD Enabler**, you have two ways to target your TV:

### Option A — Target specific TV(s) (Recommended)

Leave **"Enable for all LG webOS TVs"** unchecked and enter one or more entries (one per line) into **"Target LG Devices"**. Matching is case-insensitive substring matching against the TV's `Device Name`, `Device ID`, or `Authorization` header.

You can use **either** the TV model name (e.g. `OLED55G5` or `OLED65C5`) **or** the exact **Device ID** (UUID).

#### How to find your TV's Device ID or Model Name:

1. **Via Emby Dashboard (easiest):**
   - Open the **Emby** app on your LG TV once so it registers with the server.
   - In a browser, open **Emby Dashboard → Devices**.
   - Click on your **LG Smart TV** entry.
   - Look at the **Model Name** shown (e.g. `LG Smart TV (OLED55G5...)`), **or** look at the browser URL bar — it contains `id=<YOUR-DEVICE-ID>` (or open **Dashboard → Logs → `embyserver.txt`**).
2. **Via Emby Server Log (`embyserver.txt`):**
   - Open **Emby Dashboard → Logs → `embyserver.txt`**.
   - Search for `Emby for LG`. You will see a line like:
     ```
     X-Emby-Client=Emby for LG&X-Emby-Device-Name=LG Smart TV (OLED55G5...)&X-Emby-Device-Id=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
     ```
   - Copy either the model code (e.g. `OLED55G5...`) or the `X-Emby-Device-Id` value into **Target LG Devices** and click **Save**.

### Option B — Enable for all LG webOS TVs

If every LG TV on your server has `dts_restore_plus` (or native DTS/TrueHD support), simply check **"Enable for all LG webOS TVs (Emby for LG)"** and click **Save**.

### Codec & Diagnostics Toggles

| Setting | Default | What it does |
|---|---|---|
| **Enable DTS / DTS-HD Direct Play** | On | Adds `dts`, `dca` to video `DirectPlayProfiles` (`mkv`, `mp4`, `m4v`, `ts`, `mpegts`, `m2ts`, `mov`) and `ts`/`mkv` `TranscodingProfiles`. |
| **Enable Dolby TrueHD / MLP Direct Play** | On | Adds `truehd`, `mlp` to video `DirectPlayProfiles` (`mkv`, `mp4`, `m4v`, `ts`, `mpegts`, `m2ts`, `mov`). |
| **Prevent LG webOS AC3 fallback on default TrueHD tracks** | On | Works around a webOS Chromium `video.audioTracks` bug where multi-track MKVs with TrueHD + AC3 fallback tracks switch to AC3 ~1 second after playback starts. Hides secondary audio tracks only in `IsPlayback=true` responses when the first audio track is TrueHD/MLP (all tracks remain visible on the movie details page). |
| **Log DeviceProfile Diagnostics** | Off | Logs `BEFORE` and `AFTER` `DirectPlayProfiles` and `CodecProfiles` to `embyserver.txt` for troubleshooting. |

Changes take effect **immediately** after clicking **Save** (no Emby restart needed).

## Building from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and four reference DLLs from your Emby Server installation (`system/` folder):
- `MediaBrowser.Common.dll`
- `MediaBrowser.Controller.dll`
- `MediaBrowser.Model.dll`
- `Emby.Web.GenericEdit.dll`

Place those four DLLs in a local `refs/` folder (ignored by Git) or pass `-p:EmbyRefsDir=/path/to/emby/system`, then build:

```bash
dotnet build src/Emby.LgDtsEnabler.csproj -c Release
```

The compiled plugin is written to:
```
src/bin/Release/netstandard2.0/Emby.LgDtsEnabler.dll
```

## Uninstalling

Delete `Emby.LgDtsEnabler.dll` from your Emby `plugins/` folder and restart Emby Server.

## Transparency & Credits

- Built to pair with [`josippapez/dts_restore_plus`](https://github.com/josippapez/dts_restore_plus) for rooted LG webOS TVs.
- Developed with AI-assisted tooling (code architecture, reflection analysis, and thumbnail generation) and reviewed/tested against live Emby Server `4.10.3.0`.
- Licensed under the [MIT License](LICENSE). Emby is a trademark of Emby LLC; this is an independent, unofficial community plugin.
