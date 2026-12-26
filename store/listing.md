# Microsoft Store listing

Text and answers for Partner Center (an "EXE or MSI app"). Images are in `images/`.

## Product name

Code Cascade

## Short description

Digital rain for your screen. Glowing characters fall, fade and flicker across every monitor, in 20 color themes from phosphor green to a drifting spectrum. Fast, native and free.

## Description

Turn an idle PC into a wall of digital rain. Code Cascade is a screen saver that sends columns of glowing characters falling, fading and flickering across every monitor you have.

Pick a look that suits your desk. Go retro with the green of Phosphor or the warm orange of Amber. Keep it quiet with Midnight and Blackout, which barely glow in a dark room. Match your code editor with nine themes in familiar editor colors. Or let the color move: the Spectrum themes drift, cycle, breathe and twinkle through every hue.

Then make it yours. Choose from six character sets, including letters and digits, binary, katakana, and a mix of the world's alphabets. Set the size, speed and density of the rain, and how much the streams differ from one another. The Settings window shows every change live before you save it.

Code Cascade is built to stay out of the way. It's drawn by your graphics card at 60 frames per second, with bright heads that glide smoothly down the screen. On battery it switches to a simpler 30 frames per second to save power. Each monitor gets its own rain at its full native resolution.

There are no ads, accounts or tracking, and nothing to buy. Code Cascade never connects to the internet, and its source code is open for anyone to read.

HOW TO TURN IT ON
Installing Code Cascade doesn't change your current screen saver. To start using it:
1. Open Settings > Personalization > Lock screen > Screen saver.
2. Choose Code Cascade from the list, and set how long to wait.
3. Select Settings to pick a theme and adjust the rain, then select OK.

Move the mouse or press any key to end the screen saver.

Installing needs an administrator's approval, because Windows keeps its screen savers in a protected folder.

## Product features

- 20 color themes, from glowing green and orange to editor favorites, animated spectrums and barely-there dark
- 6 character sets: alphanumeric, hexadecimal, binary, katakana, world alphabets, or everything at once
- Adjustable size, speed, density and variance
- Live preview in Settings: see every change before you save it
- Smooth 60 fps with glowing, gliding heads, drawn by your graphics card
- Saves power on battery with a simpler 30 fps look
- Separate rain on every monitor, at its native resolution
- Runs natively on Intel, AMD and Arm64 PCs
- No ads, no accounts, no tracking, no internet connection
- Free and open source

## Search terms

- screen saver
- screensaver
- digital rain
- falling code
- retro terminal
- hacker
- katakana

## Images

| Field | File |
|---|---|
| Screenshots 1–7 | `images/1-phosphor.png` to `images/7-redline.png` (1920 × 1080) |
| 1:1 box art (required) | `images/logo-box-art.png` (2160 × 2160) |
| 2:3 poster art | `images/logo-poster.png` (1440 × 2160) |

## Other listing fields

- **Copyright and trademark info:** Copyright © 2026 WhiskeyTangoFussell
- **Developed by:** WhiskeyTangoFussell
- **Applicable license terms:** Code Cascade is free software under the GNU General Public License, version 3. You may use, study, share and modify it under those terms. It comes with no warranty. Full text: https://github.com/WhiskeyTangoFussell/Code-Cascade/blob/main/LICENSE

## Properties

- **Category:** Personalization
- **Does this product access, collect or transmit personal information?** No
- **Privacy policy URL:** https://github.com/WhiskeyTangoFussell/Code-Cascade/blob/main/PRIVACY.md
- **Website:** https://github.com/WhiskeyTangoFussell/Code-Cascade
- **Support contact:** https://github.com/WhiskeyTangoFussell/Code-Cascade/issues
- **Pricing:** Free
- **System requirements:** Windows 10 version 1809 or later, x64 or Arm64; a DirectX 10 graphics card is recommended

## Package

- **Package URL:** the signed setup.exe on its GitHub release. The file must never change after submission.
- **Architectures:** x64 and Arm64, from the same installer
- **App type:** EXE
- **Installer parameters:** `/VERYSILENT /ALLUSERS /SUPPRESSMSGBOXES /NORESTART`

## Notes for certification

Code Cascade is a Windows screen saver (.scr), not an app with a main window, so it has no Start menu entry.

To test it: install it, then open Settings > Personalization > Lock screen > Screen saver. Choose "Code Cascade", then select Preview to run it full screen; move the mouse or press a key to end it. Select "Settings..." to open its options.

The installer asks for administrator approval because it copies Code-Cascade.scr to System32, the folder where Windows looks for screen savers. The Settings app goes to Program Files\Code-Cascade. A silent install does not change the user's selected screen saver.

To remove it, use Settings > Apps. No sign-in or internet connection is needed.
