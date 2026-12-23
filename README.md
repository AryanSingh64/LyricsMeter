<p align="center"><img src="resources/logo-150.png" width="150" alt="LyricsMeter"></p>

<h1 align="center">LyricsMeter</h1>
<p align="center"><strong>Your music. Your words. Your taskbar.</strong></p>
<p align="center">For Windows 10 and Windows 11</p>
<p align="center"><a href="https://github.com/AryanSingh64/LyricsMeter/releases/latest/download/LyricsMeter-Setup.exe"><strong>Download for Windows</strong></a> &middot; <a href="https://github.com/AryanSingh64/LyricsMeter/releases">Releases</a> &middot; <a href="LICENSE">MIT license</a></p>

Synced lyrics, playback controls and live network speeds, right on your taskbar.

- **Follow the song.** Lyrics move with supported tracks. Scroll to browse and reset to follow playback again.
- **Keep music close.** Click the lyrics for artwork and playback controls. Drag or pin the player.
- **Make it yours.** Choose lyrics, speeds or both. Adjust fonts, themes, spacing and position.

<p align="center">
  <img src="resources/screenshots/windows-desktop.png" width="960" alt="LyricsMeter on Windows with the music player pinned at the top right and lyrics along the taskbar">
</p>

<details>
<summary>A closer look at the player and taskbar</summary>

<p align="center">
  <img src="resources/screenshots/player-and-taskbar.png" width="420" alt="LyricsMeter artwork player with playback controls, a lyric line and network speeds on the taskbar">
</p>

</details>

Default keeps the original artwork-first black player. Eight popup presets are available under **Theme**: Default, Liquid Glass, Glyph, Nordic, Aurora, Cyber, Sunset and Soft Knit. **Theme > Customize...** opens a native editor for layout, surface, typography, accents, spacing and visibility, with live player and network previews. Saved custom settings appear under **Theme > Custom**. Lyrics are centered without a box, text colors adapt for contrast, Sunset blends its cover into an artwork-colored surface, and Soft Knit includes the supplied fabric image.

Liquid Glass uses a Windows compositor backdrop with a drawn optical rim and separate control surfaces. It follows the desktop behind the popup; no wallpaper image or screen capture is used. Windows transparency settings, high contrast and unsupported compositor effects select an opaque fallback.

## Install

Download **LyricsMeter-Setup.exe**, run it and choose your settings. Right-click the meter to change them later.

Prefer a portable copy? Download **LyricsMeter-v0.2.zip** from [the release](https://github.com/AryanSingh64/LyricsMeter/releases/latest), extract it and run **LyricsMeter.exe** on x64 Windows.

Lyrics availability depends on the song and provider. Playback controls depend on what the playing app exposes to Windows.

<details>
<summary>Build from source</summary>

Run `.\build.ps1` in PowerShell to build the app. With Inno Setup 6 installed, run `.\build-installer.ps1` to build the installer. Output goes to `bin`.

</details>

Built on [NetSpeedLite by git-ysf](https://github.com/git-ysf/NetSpeedLite). Thanks to the original project and its contributors.
