# CLAUDE.md

docs/DEVELOPMENT.md is the source of truth for this project: options, architecture,
conventions and changelog. Read it first, and update it (especially the options table
and Changelog) with every change.

Quick facts:
- `dotnet build` builds all three projects; `.\build.ps1` publishes both architectures with Native AOT and packs
  `dist\Code-Cascade-<version>-setup.exe` with Inno Setup 6 (installer/Code-Cascade.iss).
- Verify visuals with `CodeCascade.exe --snapshot out.png 1440 900 tokyoNight alphanumeric 8` and view the PNG.
- The per-frame path must not allocate, and everything must stay Native AOT compatible.
- README.md is for users: what it is, installing, the options. Keep it short, keep origins and
  other projects out of it, and put technical detail in docs/DEVELOPMENT.md.
- docs/DEVELOPMENT.md has step-by-step recipes for adding an option, a color theme or a character set.
- Write original code: never copy from other digital rain projects.
- Never rename persisted values (RainTheme/GlyphStyle/Variance cases, registry value names).
- Builds treat warnings as errors.
- Builds are unsigned. Smart App Control blocks unsigned local builds, and self-signed
  certificates don't satisfy it. Release signing (SignPath Foundation or
  Azure Artifact Signing) is planned; see docs/DEVELOPMENT.md "Code signing" before touching it.
- This machine is ARM64. Git Bash runs x64-emulated and can't start the ARM64 `Code-Cascade.scr`, so
  run ARM64 builds from PowerShell.
- To pass arguments to a `.scr`, start it directly (`& $scr --snapshot …`). Start-Process and
  Explorer go through the file association, which drops them and runs `/S` full screen.
- Keep other products' and companies' names out of theme names, code and docs (the editor themes
  are the exception).
- GitHub: public repo WhiskeyTangoFussell/Code-Cascade. Don't push or create releases
  unless asked.
