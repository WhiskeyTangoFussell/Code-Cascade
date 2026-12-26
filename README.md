# Code-Cascade

Digital rain for your screen: columns of glowing characters falling, fading and
flickering across every monitor. A fast, native screen saver for Windows on Intel/AMD
(x64) and Arm64 PCs.

![Rain in the Tokyo Night theme](docs/images/tokyo-night.png)

| Phosphor, Katakana | Spectrum (Vivid), Alphanumeric |
|---|---|
| ![Green katakana rain](docs/images/phosphor.png) | ![Rainbow alphanumeric rain](docs/images/spectrum.png) |

## Features

- **20 color themes**, from glowing green and orange monitors to neon, editor favorites like Dracula and Nord, animated rainbows and barely-there dark.
- **6 character sets**, including katakana, binary and letters from eight writing systems.
- **Smooth and light.** Drawn by the GPU at 60 fps, with glowing heads that glide down the
  screen. On battery it drops to a simpler 30 fps to save power.
- **Every monitor** gets its own rain at its native resolution.
- **Live preview** in Settings: see every change before you save it.
- **Self-contained.** Nothing else to install, for everyone on the PC or just for you.

## Install

1. Download **Code-Cascade-1.1.1-setup.exe** from the
   [Windows 1.1.1 release](https://github.com/WhiskeyTangoFussell/Code-Cascade/releases/tag/windows-v1.1.1).
   The one installer covers both x64 and Arm64.
2. Run it. It isn't code-signed yet, so Windows may show "Windows protected your PC":
   click **More info → Run anyway**.
3. Choose who it's for:
   - **Everyone on this PC** (recommended) needs an administrator's approval. Code Cascade
     stays in Windows' screen saver list even while another screen saver is selected.
   - **Just me** needs no approval, but Windows only lists it while it's selected.

That's it: Code Cascade is now your screen saver. It needs 64-bit Windows 10 (version 1809 or
later) or Windows 11.

To update, or to switch from **Just me** to **Everyone**, run the installer again.
To uninstall, go to **Settings → Apps**.

<details>
<summary>Install from PowerShell instead</summary>

```powershell
irm https://raw.githubusercontent.com/WhiskeyTangoFussell/Code-Cascade/main/install.ps1 | iex
```

It downloads the same installer and runs it.

</details>

## Settings

Open **Settings → Personalization → Lock screen → Screen saver**, then click
**Settings…**. The wait time is set there too.

<img src="docs/images/settings.png" alt="The Settings window, with a live preview above the options" width="420">

| Option | Choices |
|---|---|
| **Theme** | Phosphor, Amber, Redline, Midnight, Blackout, Catppuccin, Dracula, Everforest, Gruvbox, Monokai, Nord, Rosé Pine, Synthwave, Tokyo Night, Spectrum (Light, Vivid, Wave, Cycle, Breathing or Starlight) |
| **Characters** | Alphanumeric, Hexadecimal, Binary, Unicode, Katakana, Everything |
| **Size** | 1–5, small to large |
| **Speed** | 1–4, slow to fast |
| **Density** | 1–4, sparse to dense |
| **Variance** | Low, Medium or High: how much streams differ in speed and length, how long their trails are, and how often characters change |

## Troubleshooting

| Problem | Fix |
|---|---|
| Code Cascade isn't in the screen saver list | Run the installer again and choose **Everyone on this PC**. Windows only lists a **Just me** install while it's selected. |
| "Code Cascade Settings is missing" | Run the installer again to restore the missing files. |
| "An Application Control policy has blocked this file" | Smart App Control blocks unsigned apps it doesn't recognize, so Code Cascade may not run while it's on. |
| Black screen, no rain | Update your graphics driver. |

## Development

Written in C# with Direct3D 11 and WinUI 3, compiled to native code. To build it you need
the .NET 10 SDK:

```powershell
git clone https://github.com/WhiskeyTangoFussell/Code-Cascade.git
cd Code-Cascade
dotnet build
```

[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) covers release builds, the architecture, how the
rain works and the changelog.

## Privacy

Code Cascade collects nothing and never connects to the internet. See the
[privacy policy](PRIVACY.md).

## License

[GPL-3.0](LICENSE). Copyright © 2026 WhiskeyTangoFussell.

The bundled font, Caskaydia Cove Nerd Font Mono, is under the
[SIL Open Font License 1.1](assets/fonts/OFL.txt).
