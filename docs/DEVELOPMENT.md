# Developing Code-Cascade

How the screen saver is built and how it works. For installing and using it, see the
[README](../README.md).

- [Requirements](#requirements)
- [Build from source](#build-from-source)
- [Options reference](#options-reference)
- [Project layout](#project-layout)
- [Architecture](#architecture)
- [How the rain works](#how-the-rain-works)
- [Rendering pipeline](#rendering-pipeline)
- [Windows screen saver details handled](#windows-screen-saver-details-handled)
- [Development workflow](#development-workflow)
- [Conventions](#conventions)
- [Releasing](#releasing)
- [Code signing](#code-signing)
- [Microsoft Store](#microsoft-store)
- [Roadmap](#roadmap)
- [Changelog](#changelog)

## Requirements

| | |
|---|---|
| Runs on | Windows 10 1809+ or Windows 11, x64 or ARM64, any Direct3D 10-class GPU (WARP software rendering is the fallback). |
| Builds with | .NET 10 SDK. Publishing (Native AOT) also needs the Visual Studio Build Tools' **C++ workload** with the **ARM64 build tools**. No Windows SDK or Visual Studio IDE is needed. |

Install the Build Tools once with:

```powershell
winget install --id Microsoft.VisualStudio.BuildTools -e --override "--passive --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended --add Microsoft.VisualStudio.Component.VC.Tools.ARM64"
```

## Build from source

```powershell
git clone https://github.com/WhiskeyTangoFussell/Code-Cascade.git
cd Code-Cascade

dotnet build                       # debug build of all three projects (no Build Tools needed)
.\build.ps1                        # Native AOT release builds and the installer → dist\
.\build.ps1 -Arch arm64            # just one architecture, without the installer
.\dist\Code-Cascade-1.1.1-setup.exe  # install the build you just made
```

The saver accepts development switches besides Windows' own `/s`, `/p` and `/c`:

```powershell
$scr = "src\CodeCascade\bin\Debug\net10.0-windows\CodeCascade.exe"
& $scr /w                                   # resizable window; Left/Right change theme, Esc closes
& $scr /w --color spectrumLight             # override the color for one run
& $scr /s                                   # the real thing on every monitor; any input exits
& $scr --snapshot out.png 1440 900 dracula katakana 6  # headless PNG render
dotnet run --project src\CodeCascadeSettings   # the Settings window
```

Snapshot arguments: `out.png [width] [height] [color] [glyphStyle] [seconds] [scale] [battery]`
(the word `battery` renders the on-battery look; the real power source is ignored).
Color and style use the persisted raw values (`phosphor`, `spectrumWave`, `katakana`, …);
running `--snapshot` with no file lists them. Other options come from your saved
settings. It's deterministic (seed 42), and it prints the steady-state frame time
and how much of it was CPU.

## Options reference

| Option | Choices | Default | Effect |
|---|---|---|---|
| Theme | **Phosphor**, **Amber**; **Redline**, **Midnight**, **Blackout**; **Catppuccin**, **Dracula**, **Everforest**, **Gruvbox**, **Monokai**, **Nord**, **Rosé Pine**, **Synthwave**, **Tokyo Night**; **Spectrum (Light)**, **(Vivid)**, **(Wave)**, **(Cycle)**, **(Breathing)**, **(Starlight)** | Phosphor | Phosphor (`#00FF40`) and Amber (`#FF8A00`) are single colors, like old monitors. Tokyo Night uses 9 neon colors: pink `#FF9ED8 #FF4FAE #C2187A`, purple `#CDA8FF #A25CFF #6C2BD9`, blue `#8CD5FF #4D8DFF #2A52D6` (light/medium/dark). The eight editor themes use the accent colors of the projects they're named after (Catppuccin is Mocha), listed in `Palette.cs`: light = 30% white, medium = the accent, dark = 65% brightness; Gruvbox has its own bright, neutral and faded shades. Spectrum (Light) (`spectrumLight`) uses 8 hue families at 0°, 30°, 55°, 120°, 185°, 220°, 270° and 315° (red → magenta), softened toward pastel: light = 60% white, medium = 40% white, dark = 25% white at 75% brightness. Spectrum (Vivid) (`spectrumVivid`) uses the same 8 hues at full saturation: light = 20% white, medium = pure hue, dark = 70% brightness. Redline uses 12 colors: pink-red `#FFA8B6 #FF7088 #E04862`, dark red `#D8262E #AA1520 #7A0C14`, grey `#C8C8C8 #A6A6A6 #868686`, white `#FFFFFF #F0F0F0 #DCDCDC`. Midnight uses 12 barely visible colors: grey `#3A3A3A #2C2C2C #1F1F1F`, blue `#1C2A4A #142038 #0D1628`, indigo `#22205A #191744 #100F2E`, violet `#2E1C4A #221438 #170D28`, with dim `#4A4A5E` heads instead of white so nothing stands out. Blackout uses 9 colors just above the black background: black `#1A1A1A #141414 #0E0E0E`, charcoal `#262626 #1F1F1F #181818`, dark grey `#333333 #2A2A2A #212121`, with plain grey `#404040` heads. Spectrum (Wave) (`spectrumWave`) spreads the spectrum across the columns and drifts it left, once around every 25 s; Spectrum (Cycle) (`spectrumCycle`) shows one hue on the whole screen, at the same rate; Spectrum (Breathing) (`spectrumBreathing`) fades the whole screen out and in every 6 s, with a new hue each time; Spectrum (Starlight) (`spectrumStarlight`) gives each stream its own hue and a twinkle every 2–4 s. |
| Characters | Alphanumeric · Hexadecimal · Binary · Unicode · Katakana · Everything | Alphanumeric | **Alphanumeric** (`alphanumeric`) is `A–Z 0–9`. **Hexadecimal** (`hex`) is `0–9 A–F`; **Binary** (`binary`) is `0 1`. **Unicode** (`unicode`) mixes ~600 standalone letters from Latin (accented), Greek, Cyrillic, Hebrew, Arabic, Armenian, Georgian and Runic with katakana and digits; combining marks are excluded by Unicode category. **Katakana** (`katakana`) is the half-width forms U+FF66–FF9D only, each either way round. **Everything** (`everything`) is katakana both ways, `A–Z`, `0–9`, the symbols `:."=*+-<>\|¦` and Unicode's world letters. |
| Size | 1–5 | 3 | Glyph size: 12, 14, 16, 18 or 20 DIPs (1/96 inch; saved as that number), scaled to each monitor's DPI. The Screen Saver Settings thumbnail scales it down to fit. |
| Speed | 1–4 | 4 | Head speed = `3 × (40/3)^((speed−1)/9)` rows/sec: 3, 4, 5.3 or 7.1. |
| Density | 1–4 | 3 | Mean wait before a column launches its next stream, measured from when the previous stream clears the top: `8 s × (0.15/8)^((d−1)/9)` for d = 2, 3, 4 or 5 (saved as d), i.e. 5.1, 3.3, 2.1 or 1.4 s. |
| Variance | Low · Medium · High | Medium | How much streams differ, together with trail length and glyph changes; see below. |

What each Variance step sets:

| | Low | Medium | High |
|---|---|---|---|
| Stream speed: base × a random factor in | 1 | 1–4 (+300%) | 1–7 (+600%) |
| Mean trail length, of the screen height (at least 3 glyphs) | 21% | 28% | 35% |
| Stream length: mean × a random factor in | 1 | 0.15–2 (±100%) | 0.15–3 (±200%) |
| Each cell changes its character about every | 6.7 s | 4 s | 2.9 s |

**Not options.** Heads are always bright, trails always fade, and multi-color themes
always blend along each stream. The font is always the bundled Caskaydia Cove Nerd
Font Mono Bold. The power source sets the rest, and is followed while the rain runs:

| | Frame rate | Heads | Glow |
|---|---|---|---|
| Plugged in | 60 fps | glide smoothly from cell to cell | on |
| On battery | 30 fps | step a whole row at a time | off |

Settings live in the registry at
`HKCU\Software\WhiskeyTangoFussell\Code-Cascade` as strings: `color`,
`glyphStyle`, `fontSize`, `speed`, `density` and `variance`. Saved numbers round to the
nearest step.

**Adding an option:**
1. `RainSettings`: add the property with its default (plus its array of steps if
   it's numeric) and its `Load` and `Save` lines.
2. If it needs a physical mapping (rows/s, seconds, …), add a computed property in
   the "Derived simulation values" section and document the formula here.
3. `MainWindow.BuildRows`: add one `AddSteps` or `AddChoice` line in on-screen order.
   Each line wires the control both ways.
4. If changing it must rebuild the glyphs (which also resets the rain), add it to
   `needsNewAtlas` in `RainScene.Apply`.
5. Add a row to the table above and a Changelog entry.

**Adding a color theme:** add a case to `RainTheme` (never rename existing ones;
the camelCase case name is the persisted value), give it a `DisplayName` if the
case name isn't right as is, and return its `Scheme`: `Solid(rgb)` for one color, or
`Families([[light, medium, dark], …])` for a multi-color theme. That gets
blending, per-stream colors, the menu swatch and glow automatically. Then
document it in the Color row above.

**Adding a character set:** add a case to `GlyphStyle` with a `DisplayName` and its
`Characters`. List any characters that should also appear flipped left-to-right in
`MirroredCharacters`. The menu follows the case order.

## Project layout

```
Code-Cascade/
├── README.md                    ← for users: what it is, installing, options
├── docs/DEVELOPMENT.md          ← project reference (this file)
├── CLAUDE.md                    ← short pointer for AI-assisted sessions
├── PRIVACY.md                   ← privacy policy, linked from the Store listing
├── store/                       ← Microsoft Store listing text and images
├── LICENSE                      ← GPL-3.0
├── Directory.Build.props        ← settings shared by all projects (version, AOT, analyzers)
├── Code-Cascade.slnx
├── build.ps1                    ← Native AOT release builds and setup.exe → dist\
├── install.ps1                  ← one-liner that downloads and runs the latest setup.exe
├── installer/Code-Cascade.iss  ← Inno Setup script for the x64 + ARM64 setup.exe
├── assets/
│   ├── Code-Cascade.ico
│   └── fonts/                   ← Caskaydia Cove Nerd Font Mono Bold and its license
└── src/
    ├── CascadeRain/             ← the effect; no windowing or UI framework
    │   ├── Core/
    │   │   ├── RainSettings.cs      options, step→physics mapping, registry persistence
    │   │   ├── PowerSource.cs       plugged in or on battery
    │   │   ├── Palette.cs           Rgb, ColorScheme, RainTheme palette (20 entries)
    │   │   ├── GlyphStyle.cs        character sets
    │   │   └── RainSimulation.cs    grid + streams simulation, seedable RNG
    │   ├── Rendering/
    │   │   ├── GpuDevice.cs         D3D11 device, DirectWrite factory, bundled font, shared pipeline state
    │   │   ├── GlyphAtlas.cs        chars → glyphs, font fallback, cell metrics, atlas texture
    │   │   ├── RainRenderer.cs      palette tables, per-frame instances, draw calls
    │   │   ├── RenderSurface.cs     window / composition swap chains, offscreen texture
    │   │   ├── Rain.hlsl            vertex + pixel shaders (compiled at build time)
    │   │   └── Com.cs               COM pointer helpers
    │   ├── RainScene.cs             glue: keeps atlas + renderer + simulation in sync
    │   └── NativeMethods.txt        Win32 / D3D / DirectWrite APIs for CsWin32 to generate
    ├── CodeCascade/             ← Code-Cascade.scr
    │   ├── Program.cs               command line: /s /p /c, /activate, /w, --snapshot
    │   ├── Activation.cs            sets the current user's screen saver, for Setup
    │   ├── Saver.cs                 windows, frame loop, input, device loss
    │   └── Snapshot.cs              headless PNG renderer
    └── CodeCascadeSettings/     ← Settings\CodeCascadeSettings.exe (WinUI 3)
        ├── App.xaml(.cs)
        ├── MainWindow.xaml(.cs)     options, built from one table in code
        └── RainPreview.cs           the renderer in a SwapChainPanel
```

`bin/`, `obj/` and `dist/` are generated and git-ignored. An installed copy is
`Code-Cascade.scr` plus a `Settings\` folder holding the Settings app and the Windows
App SDK runtime it carries.

## Architecture

```
 Code-Cascade.scr windows / Settings preview / snapshot        (hosts)
                     │  Advance(dt), Draw(surface)
                     ▼
                RainScene  ── Apply(settings) ──┐
                 │        │                       │ rebuilds on change
                 ▼        ▼                       │
       RainSimulation   RainRenderer ◄────────────┘
       (cells, streams)   └─ GlyphAtlas (fonts, glyphs, metrics, texture)
                     GpuDevice (one per process) ─ RenderSurface (one per window)
```

- **Two processes, on purpose.** `Code-Cascade.scr` is everything Windows runs while the
  saver is up; it never loads WinUI, XAML or the Windows App SDK. The WinUI
  Settings app is launched only for `/c`, so its runtime costs nothing the rest of
  the time.
- **The simulation knows nothing about fonts or GPUs.** Cells store glyph
  *indices*; the renderer maps them through `GlyphAtlas`.
- **`RainScene` owns consistency.** If the size or character set changes it
  rebuilds the atlas; if that changes, or the surface resizes, it rebuilds (and
  prewarms) the simulation grid. Other changes (theme, speed, power source, …)
  apply live without resetting the rain.
- **Hosts own the power source.** They poll `PowerSource.OnBattery` every 2 seconds and
  pass it in as `RainSettings.OnBattery`; snapshots never look, so they stay
  deterministic.
- **Time is explicit.** Hosts pass a real `dt` (clamped to 0.1 s), so animation
  speed doesn't depend on frame rate.
- **Interop is generated.** CsWin32 generates blittable, AOT-safe bindings for
  exactly the Win32, Direct3D, DXGI and DirectWrite APIs listed in
  `NativeMethods.txt`; there is no marshalling layer or wrapper library.

## How the rain works

The screen is a terminal-like grid of `columns × rows` cells. Every cell always
holds a glyph. *Streams* decide which cells are visible.

1. Each column holds zero or more **streams** (oldest first). A stream has a
   fractional `Head` row, a `Length`, and `LitHead`, the lowest row it has reached.
2. Each step, a head moves by `rowsPerSecond × stream.Speed × dt`. Every *new*
   row it enters gets a freshly randomized glyph, so text appears to be
   "typed" as it falls.
3. A column's **spawn cooldown** only counts down while its top row is clear.
   When it reaches zero, a new stream starts at the top (row 0, or −1 in
   gliding mode) and the cooldown is re-rolled from an exponential distribution
   whose mean depends on Density. This produces irregular dark gaps.
4. Each stream gets its **own speed** (Speed variance). A new stream may be
   faster than the one ahead of it in the same column, but only fast enough that
   it can't reach that stream's tail before the tail leaves the screen
   (`MaxFollowSpeed`), so streams never overlap.
5. Streams are removed once their tail passes the bottom.
6. **Mutation:** each step, about `cells × rate × dt` random cells get a new glyph.
7. **Prewarm:** a new simulation starts with staggered column cooldowns, then
   `Prewarm()` fast-forwards it until the slowest first-wave stream could have
   fallen all the way through, tail included (capped at 120 simulated seconds).
   Every host therefore opens on a full, steady-state screen.

**Gliding motion (plugged in).** Characters never move; only the light glides. With
fractional head `h` in row `⌊h⌋` and progress `p = h − ⌊h⌋`:
- trail cells take their brightness from the continuous distance `h − row`, so
  the fade slides smoothly instead of jumping a row at a time;
- the white head is a crossfade, drawn at opacity `1 − p` in row `⌊h⌋` and at `p`
  in row `⌊h⌋ + 1`. Its center of mass is exactly `h`, which is also where the glow
  halo is drawn;
- the simulation writes each fresh character one row *ahead* of the head, so the
  cell being faded into already shows its new character;
- streams start at `h = −1`, so the first cell fades in rather than popping on.

The RNG is a seedable SplitMix64, which makes snapshots reproducible (seed 42).

## Rendering pipeline

**Once per settings change**, `GlyphAtlas` resolves every character of the
character set to a font glyph, measures the cell, and rasterizes each distinct
glyph once with DirectWrite (grayscale antialiasing, natural symmetric rendering)
into a cell-sized tile of a single `R8` texture. The palette is precomputed as
`[colorBin][level]` RGBA values.

**Each frame**, `RainRenderer.Draw`:

1. Maps two dynamic vertex buffers and writes **12 bytes per quad** straight into
   GPU memory: per glow halo a center and color; per lit cell its column/row, atlas
   tile (with a mirror bit) and premultiplied color. Gliding heads add two
   partially transparent copies for the crossfade. Nothing is allocated.
2. Clears to black and issues **two instanced draws**: halos first, so no glyph is
   ever covered by one, then glyphs. The vertex shader expands each instance into
   a quad from `SV_VertexID`; the glyph pixel shader point-samples the atlas tile.
   Tiles are exactly cell-sized and cells sit on whole pixels, so glyphs reach the
   screen exactly as DirectWrite rasterized them. The glow pixel shader computes the
   radial gradient (55% → 18% at 45% radius → 0) itself, with no texture.
3. Presents on vsync through a flip-model swap chain. Full-screen windows get
   independent flip, the same path as exclusive full screen.

Blending happens in sRGB space, and glyph coverage gets a slight gamma boost (`CoverageGamma`) so
light-on-dark text keeps its weight. Mirrored glyphs reuse their normal tile and
sample it right to left, so mirroring costs nothing.

**Color selection** (`ColorScheme` → the renderer's `Coloring`): `Solid` uses one
color, `Rainbow` picks a hue bin by column and time (24 bins), by time alone, or by stream (360 bins), and two of its effects also pulse the brightness, and `Families` (hue
families ordered light → medium → dark) uses 24 bins sampled bilinearly across the
family grid. Each cell's bin comes from its position along the stream, offset and
direction come from the stream's random `Variant`, and the sweep bounces back at the
ends. The shade goes from light near the head to dark near the tail, with a gentler
brightness fade (35%→100%).

Trail shades scale from 15% to 100% brightness with a slight white tint near the
head.

**Font:** Caskaydia Cove Nerd Font Mono Bold is embedded in both programs and opened
from memory; nothing is installed. Characters it lacks come from the first of MS
Gothic, Yu Gothic, Segoe UI, Segoe UI Historic and Segoe UI Symbol that has them.
Fallback glyphs wider than 1.25× the bundled font's `0` are skipped (they would
widen every column), as are characters no font can draw. Cell width is the widest
glyph × 1.5, which keeps the open spacing between columns, and glyphs are
centered in their cells.

**Edge fit:** the grid holds only whole cells, and the leftover space is split
evenly as margins, so no glyph is ever clipped at a screen edge.

**Cost:** measured on a Snapdragon X2 Elite with snapshot (CPU + GPU, Native-AOT
equivalent code): 0.2 ms per 1080p frame and 0.9 ms per 4K frame at default
settings, about 0.4 ms of that CPU.

## Windows screen saver details handled

- **Command line:** Windows passes `/s`, `/p <hwnd>` or `/p:<hwnd>`, and `/c` or
  `/c:<hwnd>`; a double-click or *Configure* passes nothing, which opens Settings.
- **Display name:** Windows lists a saver by string resource 1, or by its file name if it
  has none. `build.ps1` renames the published `CodeCascade.exe` to `Code-Cascade.scr` and
  gives it the title "Code Cascade", which keeps the space out of the path.
- **Multi-monitor:** one borderless top-most window per monitor, each with its own
  rain, swap chain and DPI scale, all sharing one D3D11 device and one frame timer.
- **Dismissal:** any key, click or wheel, or mouse travel of more than 10 px from
  where it started, ends the saver, as does losing activation. The cursor is
  hidden, and `SC_SCREENSAVE` is swallowed so Windows can't start a second saver.
- **Thumbnail (`/p`):** a child window of the Screen Saver Settings dialog's
  preview; glyphs are scaled by `thumbnail width / screen width` (minimum 0.25×).
  It exits as soon as that window goes away.
- **Settings (`/c`):** launches `Settings\CodeCascadeSettings.exe`, owned by and
  centered over the dialog that asked, and waits for it, so Windows restarts the
  thumbnail only once the new settings are saved.
- **Install location:** Windows only lists the savers in its own folder plus the selected
  one. Setup therefore asks who to install for:

  | | Everyone on this PC | Just me |
  |---|---|---|
  | `Code-Cascade.scr` | System32 | `%LOCALAPPDATA%\Programs\Code-Cascade` |
  | `Settings\` | `%ProgramFiles%\Code-Cascade` | the same folder |
  | Administrator approval | yes | no |
  | Listed while another saver is selected | yes | no |

  Installing for everyone first removes that user's own copy; installing for one user is
  refused while a shared copy exists. A saver running from System32 looks for the Settings
  app only in Program Files, which ordinary users can't write to. None of the paths have
  spaces beyond Program Files, since some screen saver code paths mishandle them.
- **Activation (`/activate`):** the saver selects itself in
  `HKCU\Control Panel\Desktop\SCRNSAVE.EXE` and sets a 10-minute wait if there is none.
  Setup runs it as the person who started Setup, whose registry may not be the approving
  administrator's. Other users of the PC pick it from the list. An unattended install
  (`/VERYSILENT`, as the Microsoft Store runs it) skips this unless Code Cascade was already
  selected, since Store policy 10.2.8 wants the user's consent.
- **Uninstalling** deletes the options of whoever uninstalls it. Moving from one user to
  everyone runs the old uninstaller with `/KEEPOPTIONS`, which leaves them.
- **GPU loss:** if a driver update or TDR removes the device, every window is
  rebuilt on a new one and the rain carries on.
- **Frame pacing:** a high-resolution waitable timer (Windows 10 1803+; a regular
  one before that) on an absolute schedule, so jitter never accumulates and a stall
  doesn't cause a burst of catch-up frames. Each display queues at most one frame.

## Development workflow

This file is the project's reference: update it (especially the options table
and Changelog) with every change.

1. `dotnet build` builds everything; shaders compile as part of it through
   `d3dcompiler_47.dll`, which every Windows install has.
2. `CodeCascade.exe /w` for a live window, `/s` to see it as Windows runs it, and
   `dotnet run --project src\CodeCascadeSettings` for the Settings window.
3. `CodeCascade.exe --snapshot …` checks visuals headlessly. It's deterministic, so
   hashing the PNG before and after a refactor shows whether anything visible
   changed (on the same machine and GPU). Keep frames far under the frame interval.
4. `.\build.ps1` makes the installer; run it and test in **Screen Saver Settings**: the thumbnail,
   **Settings…** (drag the sliders, watch the preview), **Preview**, and multiple
   monitors if available.

Builds treat warnings as errors. The only suppressed analyzer is CA1416: every
project targets Windows 10 1809+, but plain `net10.0-windows` can only declare
Windows 7.

## Conventions

- Write original code; don't copy it from other digital rain projects.
- `CascadeRain` stays free of windowing and UI frameworks so every host can use it.
- Persisted values (`RainTheme`, `GlyphStyle` and `Variance` case names, and the
  registry value names in `RainSettings`) must never be renamed. Add new cases
  instead, and if one is ever dropped, map its old name in `Parse`. Display names and
  menu order can change freely.
- Sliders have a few labeled steps. Put the physical mapping in a computed property in
  `RainSettings` and document the formula above.
- Nothing in the per-frame path allocates. Write instances straight into mapped
  buffers; don't add per-frame LINQ, closures over new objects, or collections.
- Keep everything Native AOT compatible: no reflection, no runtime marshalling
  (CsWin32 is configured with `allowMarshaling: false`).
- Comments explain *why*, not *what*. Match the existing density.

## Releasing

Run `.\build.ps1`, tag the commit `windows-v<version>`, and attach the setup.exe
from `dist\` to a GitHub release of that tag. `install.ps1` finds releases by the
`windows-` prefix, which leaves room for other systems in the same repository.

## Code signing

Builds are unsigned for now. The plan, decided 2026-11-03:

- **Local development: no signing.** Locally built files carry no download mark, so
  SmartScreen never checks them. Smart App Control does block them, so building
  locally needs it turned off.
- **Self-signed certificates don't help.** Smart App Control only accepts certificates
  from providers in Microsoft's trusted root program, even if a self-signed root is
  trusted locally, and SmartScreen treats self-signed files like unsigned ones. One is
  only useful for rehearsing the signing step: create it with
  `New-SelfSignedCertificate -Type CodeSigningCert` (non-exportable key, current user
  only, clearly named), trust it in the user's Root and TrustedPublisher stores, sign
  with `Set-AuthenticodeSignature` plus a timestamp, and remove it when done.
- **Releases: sign in GitHub Actions**, with one of:
  - **SignPath Foundation**: free for open-source projects (GPL-3.0 qualifies). The
    project must be public on GitHub, releases must be built by GitHub Actions, and
    SignPath has to approve the project. Users see "SignPath Foundation" as the
    publisher. Terms read 2026-12-25: programs need "a certain verifiable reputation", no
    proprietary components (the bundled Windows App SDK may count) and a "Code signing
    policy" section in the README. A new project is likely to be turned down.
  - **Azure Artifact Signing** (formerly Trusted Signing): about $9.99/month (Basic),
    with your own verified name as publisher. Individuals must be in the USA or Canada,
    and identity checks take a few business days. Signing uses the Artifact Signing
    Client Tools (`winget install -e --id Microsoft.Azure.ArtifactSigningClientTools`)
    or the `azure/trusted-signing-action` GitHub Action.
    **Check with Store support before paying:** Microsoft says these certificate authorities
    are no longer in its Trusted Root Program (Windows still trusts them), and the Store
    asks for one that is.
- **What signing changes:** a trusted signature satisfies Smart App Control. It softens
  but doesn't remove SmartScreen's warning on a new app; reputation builds across
  releases signed under the same identity. It also makes Defender false positives less
  likely, and a signed `install.ps1` runs under strict PowerShell execution policies.
- **What to sign:** `Code-Cascade.scr`, `CodeCascadeSettings.exe` and `install.ps1`, in
  `build.ps1` before packing, then the setup.exe (Inno Setup `SignTool=`). Microsoft
  already signs the bundled Windows App SDK DLLs.

## Microsoft Store

Plan: submit setup.exe as an "EXE or MSI app", not an MSIX. An MSIX can't put a saver in
System32 or change the real `SCRNSAVE.EXE` value. Requirements (Store policies 7.20,
10.2.8 and 10.2.9):

- The installer and every program in it signed with a certificate from Microsoft's trusted
  root program. Only `Code-Cascade.scr`, `CodeCascadeSettings.exe`, setup.exe and its
  uninstaller lack one; the 57 bundled libraries are already signed.
- A silent install: `/VERYSILENT /ALLUSERS /SUPPRESSMSGBOXES /NORESTART`.
- A download URL per version whose file never changes: the GitHub release asset.
- A privacy policy URL, required of all Win32 products: `PRIVACY.md`.
- The listing itself: `store/listing.md` and `store/images/`.
- No change to the user's settings without consent.

## Roadmap

- [ ] Microsoft Store listing (see above); waiting on code signing.
- [ ] Code-signed release builds (SignPath Foundation or Artifact Signing; see Code signing).
- [ ] winget package.
- [ ] macOS version.
- [ ] Unit tests for `RainSimulation`.

## Changelog

### 1.1.1 — 2026-12-25

- Redline, Midnight and Blackout move up the theme list, after Amber; the Spectrum themes are last.
- The Settings window, the installer and the Apps list say "Code Cascade", without the hyphen.
- Unattended installs no longer change the selected screen saver, except when updating.
- Uninstalling deletes the saved options.

### 1.1.0 — 2026-12-25

- Amber: a single orange, like an old monitor.
- Windows' screen saver list shows "Code Cascade", without the hyphen.

### 1.0.0 — 2026-12-25

First release, for Windows 10 1809+ and Windows 11 on x64 and Arm64.

- 19 themes, 6 character sets, and size, speed, density and variance.
- 60 fps with gliding heads and glow plugged in, a simpler 30 fps on battery.
- Settings window with a live preview.
- One installer for both architectures, for everyone on the PC or just one user.
