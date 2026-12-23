# LyricsMeter Settings Panel Design Specification

This document defines the updated **Settings Hub** control panel UI for LyricsMeter Windows (`v0.3+`), designed to replace the long right-click menu as the primary settings interface while preserving every existing control and preference.

## Visual Direction

- **Surface**: Frameless rounded dark card (`#141418`, radius `18px`), outer muted violet border (`#5E548E`, `3px` stroke), DPI-scaled cleanly across 100% / 125% / 150% / 200%.
- **Typography**: `ThemePalette.UiFamily` (clean sans-serif), bold white titles, soft slate secondary labels (`#A8ABB6`).
- **Dismissal**: Closes automatically when clicking outside (via the existing low-level mouse hook) or pressing `Esc`.

## Home View Layout

From top to bottom inside the card:

1. **Display Mode Segmented Pill** (3 joined sections, outer ends rounded):
   - **Speed** — `_showSpeed = true`, `_showTaskbarText = false`
   - **Both** — `_showSpeed = true`, `_showTaskbarText = true`
   - **Lyrics** — `_showSpeed = false`, `_showTaskbarText = true`
   - Active segment uses a high-contrast light fill (`#D9D9DD`) with dark text (`#16161A`); inactive segments use muted dark fill (`#26262C`) with light text.

2. **Quick Toggle Checkboxes Row**:
   - **Always on top** — binds to `_taskbar.AlwaysOnTop`
   - **Show in Bits** — binds to `_useBits`
   - Custom rounded square checkboxes (`18x18px`) with warm cream/off-white border/fill style (`#E2DCCB` when checked with dark checkmark).

3. **Three Navigation Banner Cards** (pill-shaped rounded rectangles with vibrant violet border `#B565E8`, subtle atmospheric dark gradient fill, bold white title on left, crisp `→` arrow on right):
   - **Appearance →**
     - Taskbar position (`Left` / `Right`)
     - Lyric transition (dropdown: `Instant`, `Fade`, `Slide`, `Spring`, `Pop`, `Curtain`, `Shimmer`, `Shift`, `Pixel`, `Glow reveal`)
     - Theme preset (dropdown: `Default`, `Liquid Glass`, `Glyph`, `Nordic`, `Aurora`, `Cyber`, `Sunset`, `Soft Knit`, `Custom`) + **Customize…** button opening `ThemeEditor`
     - Lyrics width (`Auto fit` checkbox + custom width `px` input `60–1600`)
     - Spacing between speed and music (`px` input `0–300`)
     - Popup distance from taskbar (`px` input `0–500`)
     - Text appearance (Music & lyrics font picker, Network speeds font picker, Restore default fonts)
   - **Source →**
     - Lyrics source (`Auto`, `LRCLIB`, `NetEase`, `Unison`, `LRC.RED`, `KuGou`, `Kanojo`, `lyrics.ovh`, `Saavn`, `Musixmatch`)
     - **AI transcription (Beta)** (status readout, `Start...` / `Stop` button, `API settings...` button)
     - Current track quick action (`View lyrics` / `Retry lyrics` when playing)
   - **Settings →**
     - **Reset Session Stats**
     - **Open Task Manager**
     - **Start with Windows** (toggle)
     - **Updates** (`Check for updates`, `Check automatically` toggle, and `Update to <version>` when available)
     - **Exit LyricsMeter**

4. **Footer Row**:
   - Left: App logo (`LyricsMeter.app.ico`) + bold **LyricsMeter** wordmark
   - **Update lightning badge**: Bright yellow lightning bolt icon (`#FACC15`) rendered immediately after **LyricsMeter** *only* when a newer GitHub release is available (`_availableUpdate != null`). Clicking it opens the minimal `UpdateNotice` popup to download/install the update.
   - Right: Current version label (e.g. `v0.3`, derived from `UpdateClient.Current`).

## Sub-Page Behavior

- Clicking **Appearance →**, **Source →**, or **Settings →** switches the panel body in place inside the same rounded card.
- Each sub-page starts with a compact `← Back` header button and the section title.
- All changes apply live and persist immediately through `MainForm.SavePreferences()`.
- Clicking **Customize…** opens the existing `ThemeEditor` modal safely without owner-cycle errors.

## Error Fix Companion (`#image 2`)

- Fixed `ArgumentException: Form show tried to set an ineligible form as its owner` in `ThemeEditor.RefreshPreview()` by assigning `Owner` only when changed and calling `Show()` instead of repeatedly calling `Show(this)` on already-created/owned preview forms (`ThemeEditor.cs`, `MusicPopup.cs`, `MainForm.cs`, `UpdatesMenu.cs`).

## Access & Compatibility

- Right-clicking the taskbar widget opens the new Settings Hub positioned cleanly above (or below) the taskbar edge.
- Left-clicking the system tray icon toggles the Settings Hub.
- The classic right-click context menu remains available on the system tray icon and preserves existing automation/test hooks.
