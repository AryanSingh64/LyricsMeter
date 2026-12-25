<p align="center"><img src="resources/logo-150.png" width="132" alt="LyricsMeter"></p>

<h1 align="center">LyricsMeter</h1>
<p align="center"><strong>Your music. Your words. Your taskbar.</strong><br>Live synced song lyrics, playback controls, and network speeds right inside the Windows 10/11 taskbar.</p>

<p align="center">
  <a href="https://github.com/AryanSingh64/LyricsMeter/releases/latest/download/LyricsMeter-Setup.exe">
    <img src="https://img.shields.io/badge/DOWNLOAD_v0.4.8_FOR_WINDOWS-2EA043?style=for-the-badge&logo=windows&logoColor=white" height="44" alt="Download LyricsMeter v0.4.8 for Windows">
  </a>
  &nbsp;&nbsp;
  <a href="https://github.com/AryanSingh64/LyricsMeter/stargazers">
    <img src="https://img.shields.io/badge/STAR_THIS_REPO-E3B341?style=for-the-badge&logo=github&logoColor=111827" height="44" alt="Star LyricsMeter on GitHub">
  </a>
</p>

<p align="center">
  <a href="https://github.com/AryanSingh64/LyricsMeter/releases/latest"><img src="https://img.shields.io/github/v/release/AryanSingh64/LyricsMeter?label=Release&color=3b82f6" alt="Latest Release"></a>
  <a href="https://github.com/AryanSingh64/LyricsMeter/stargazers"><img src="https://img.shields.io/github/stars/AryanSingh64/LyricsMeter?style=flat&color=eab308" alt="GitHub Stars"></a>
  <a href="https://github.com/AryanSingh64/LyricsMeter/releases"><img src="https://img.shields.io/github/downloads/AryanSingh64/LyricsMeter/total?label=Downloads&color=22c55e" alt="Total Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-64748b" alt="MIT License"></a>
</p>

<p align="center">
  <img src="resources/screenshots/v0.4/hero-themes.png" width="960" alt="LyricsMeter v0.4 theme showcase featuring Liquid Glass, Sunset, Cyber, Glyph Radio, Aurora Vinyl and live taskbar lyrics">
</p>

---

- **Stop Alt-Tabbing to read lyrics.** Synced lyrics live cleanly in the empty bottom-left corner of your taskbar. Scroll to browse and snap back to playback anytime.
- **Click for instant controls.** Pop open album art, scrubbing, play/pause, skip, drag, or pin with a single click.
- **Native & lightweight.** Built in C# / .NET Framework 4.8 — no Electron, instant logon startup, and optional **Reduce animations** mode.
- **Smart media detection.** Filters out instrumental placeholder lyrics on regular YouTube videos while supporting Spotify, browsers, and local music players.

---

## Theme Showcase (v0.4)

Eight built-in presets under **Theme** plus a full **Theme → Customize...** editor with live player and network popup previews. Every theme also styles its matching network speed popup.

| **Liquid Glass** | **Glyph Radio** | **Aurora Vinyl (Light / Dark)** | **Cyber CD Sleeve** |
| :---: | :---: | :---: | :---: |
| <img src="resources/screenshots/v0.4/card-liquid-glass-colorful.png" width="240" alt="Liquid Glass theme"> | <img src="resources/screenshots/v0.4/card-glyph.png" width="190" alt="Glyph Radio theme"> | <img src="resources/screenshots/v0.4/card-aurora-light.png" width="195" alt="Aurora Vinyl Light theme"> | <img src="resources/screenshots/v0.4/card-cyber.png" width="220" alt="Cyber theme"> |
| Real-time curved backdrop refraction & specular rim (~30 fps) | Braun / TE-inspired pocket radio with glowing red dial & lyrics pill | Spinning vinyl with Light/Dark toggle, Move/Pin & compact lyrics | Y2K brutalist acid-violet sleeve with spinning disc |

| **Sunset Anime** | **Nordic** | **Soft Knit** | **Redesigned Settings (v0.4)** |
| :---: | :---: | :---: | :---: |
| <img src="resources/screenshots/v0.4/card-sunset.png" width="220" alt="Sunset anime Polaroid theme"> | <img src="resources/screenshots/v0.4/card-nordic.png" width="175" alt="Nordic theme"> | <img src="resources/screenshots/v0.4/card-soft-knit.png" width="180" alt="Soft Knit theme"> | <img src="resources/screenshots/v0.4/settings-v0.4.png" width="175" alt="LyricsMeter v0.4 Settings menu"> |
| Golden-hour Polaroid card with washi tape & star knob | Full-bleed artwork with minimal floating controls | Woven tactile texture & warm rounded playback bar | Glass trays, Appearance picker & Reduce animations toggle |

<p align="center">
  <img src="resources/screenshots/v0.4/taskbar-lyrics.png" width="960" alt="LyricsMeter live taskbar strip showing upload/download speeds and synced song lyrics">
</p>

<details>
<summary>Full Windows desktop view</summary>

<p align="center">
  <img src="resources/screenshots/windows-desktop.png" width="920" alt="LyricsMeter on Windows with the classic player pinned at the top right and lyrics along the taskbar">
</p>

</details>

---

## What's New in v0.4.8

- **True Clear Optical Liquid Glass — zero blinking & always capturable!** Now captures the actual windows behind the card via targeted `PrintWindow` (skipping itself completely) and feeds them straight into our real curved Snell's-law refraction + chromatic dispersion shader — full rounded `26 px` corners, ultra-clear transparent glaze, **zero** flat frosted box, **zero** `WDA_EXCLUDEFROMCAPTURE`, **zero** blinking in Discord/OBS/Zoom, and **100%** visible in `Win + Shift + S` & Snipping Tool!

- **Ultra-clear animated Liquid Glass** — Much clearer transparent glass glaze, deeper background blur, gently undulating top liquid wave, gliding cyan/violet caustic pools, and an orbiting prismatic rim on both the music player and network popup — all with zero blinking and always visible in screenshots & screen sharing.

- **Crystal-clear Liquid Glass (no blinking, always capturable)** — Runs directly over Windows' real-time 60/120 Hz GPU blur with matched native rounded corners (zero black boxes, zero hollow gap, zero screen-share/recording blinking, and always visible in `Win + Shift + S`, Snipping Tool, Discord, and OBS).
- **Zero extra toggles needed** — No need to turn on Reduce animations just to take a screenshot or record your screen.

- **Smoother Liquid Glass everywhere** — Both the music player and network popup now refresh live in real time without lag, jitter, or stuck backgrounds.
- **Easy in-app updates** — Opening the main menu silently checks for updates automatically, puts a clear red dot on **Settings →** and the bottom version pill when one is out, and adds a **Check for updates** button + auto-check toggle inside Settings.
- **Aurora Vinyl upgrades** — One-click Light/Dark mode toggle, minimal lyrics inside the compact player, move & pin buttons, and sharper icons.
- **Glyph Radio refresh** — Cleaner pocket-radio look with a red tuning needle, synced lyrics inside the top speaker grille, and the stray red line removed.
- **Redesigned Sunset & lighter Cyber** — Brand-new golden-hour anime Polaroid card for Sunset, plus smoother performance on Cyber.
- **Better Settings & Appearance** — Redesigned Appearance tabs, a cleaner custom theme editor, fixed hover jitter, and a new **Reduce animations** option.
- **Faster startup & smarter lyrics** — Starts right away with Windows, handles regular YouTube videos without weird placeholder lyrics, supports local music players, and fixes memory leaks.

See [CHANGELOG.md](CHANGELOG.md) for full release history.

---

## Install

<p align="left">
  <a href="https://github.com/AryanSingh64/LyricsMeter/releases/latest/download/LyricsMeter-Setup.exe">
    <img src="https://img.shields.io/badge/DOWNLOAD_INSTALLER_(LyricsMeter--Setup.exe)-2EA043?style=for-the-badge&logo=windows&logoColor=white" height="38" alt="Download LyricsMeter-Setup.exe">
  </a>
  &nbsp;
  <a href="https://github.com/AryanSingh64/LyricsMeter/releases/latest/download/LyricsMeter-v0.4.8.zip">
    <img src="https://img.shields.io/badge/PORTABLE_ZIP_(v0.4.8)-3B82F6?style=for-the-badge&logo=files&logoColor=white" height="38" alt="Download portable LyricsMeter-v0.4.8.zip">
  </a>
</p>

- **Installer:** Download **LyricsMeter-Setup.exe**, run it, and pick your settings. Right-click the taskbar meter anytime to customize.
- **Portable:** Download **LyricsMeter-v0.4.8.zip** from the [latest release](https://github.com/AryanSingh64/LyricsMeter/releases/latest), extract, and run `LyricsMeter.exe` on x64 Windows.

Lyrics availability depends on the song and provider. Playback controls depend on what the playing app exposes to Windows.

<details>
<summary>Build from source</summary>

Run `.\build.ps1` in PowerShell to build the app. With Inno Setup 6 installed, run `.\build-installer.ps1` to build the installer. Output goes to `bin`.

</details>

---

<p align="center">
  <strong>Enjoying LyricsMeter?</strong> Give the repo a star — it helps other Windows users find it!
</p>
<p align="center">
  <a href="https://github.com/AryanSingh64/LyricsMeter/stargazers">
    <img src="https://img.shields.io/badge/%E2%98%85_STAR_LYRICSMETER_ON_GITHUB-E3B341?style=for-the-badge&logo=github&logoColor=111827" height="40" alt="Star LyricsMeter on GitHub">
  </a>
</p>

Built on [NetSpeedLite by git-ysf](https://github.com/git-ysf/NetSpeedLite). Thanks to the original project and its contributors.
