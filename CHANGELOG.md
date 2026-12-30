# LyricsMeter v0.4.13

- **Happy New Year 2027!** Festive release celebrating the new year with a native C graphics & effects upgrade.
- **Native C graphics engine (`LyricsMeterGfx.dll`):** Fast SSE2 blur, optical Liquid Glass refraction, spring/easing math, and unique cursor-reactive hover, click-ripple, and open-bloom animations across all 9 themes.
- **Off-UI-thread lens baking & smoother dragging:** Bakes Liquid Glass off the UI thread, keeps dragging live with zero artificial capture delay, reuses the capture scratch buffer while open, and prevents overlapping `PrintWindow` calls between popups.
- **Canonical lyrics matching:** Uses iTunes track/artist resolution for browser and YouTube videos and enforces strict artist verification to avoid hallucinated or mismatched lyrics.
- **Lower capture RAM overhead:** Removed unused scratch buffers, switched wallpaper fallback to 24-bit RGB, auto-releases idle wallpaper cache after 5 s, and compacts/trims working set when popups close.

# LyricsMeter v0.4

- **Real-time Liquid Glass:** Keeps `WDA_EXCLUDEFROMCAPTURE` active while Liquid Glass is visible and refreshes the backdrop on the render timer (~30 fps / 28 ms throttle) instead of stalling on per-frame `DwmFlush()`, eliminating scroll lag and jitter. Slightly reduced blur radius (`11.5f * s` → `7.5f * s`).
- **Aurora Vinyl overhaul:** Added one-click Light/Dark mode toggle (persisted in registry), minimal synced lyrics in compact view, Move/Pin controls in compact view, crisp pixel-snapped icons, true crescent moon geometry, and fixed tooltips.
- **Glyph Radio overhaul:** 1:1 Braun/TE pocket radio aesthetic with red tuning needle scrubber, removed stray red LED progress bar, and added synced lyrics in a frosted pill inside the speaker grille.
- **Cyber CD & Sunset Anime:** Static layer caching for lower CPU/RAM usage on the Y2K brutalist Cyber CD sleeve and a completely redesigned golden-hour anime Polaroid Sunset card.
- **Settings & Custom Appearance:** Fixed hover image jitter, redesigned the Appearance tab with 3 glass trays, fixed `"Spacing"` label wrap, added `"Reduce animations"` toggle, and redesigned the Custom Appearance editor in an Apple-inspired style with wider labels and a colorful preview stage.
- **Matching Network Popups:** Added bespoke skins in `FlyoutForm` matching Liquid Glass, Glyph, Aurora (Light/Dark), Cyber, Sunset, and Soft Knit.
- **Faster Windows startup:** Instant Task Scheduler `ONLOGON` registration with `HKCU\...\Run` fallback.
- **Reliability & media:** Fixed YouTube normal video titles inside the popup while keeping non-music videos from returning NetEase Chinese placeholder lyrics, improved local music fallback, and fixed 13 GDI handle leaks in `MusicPopup.PaintProgress`.

# LyricsMeter v0.3

- Redesigned Settings popup with a twilight landscape background, fixed anime nature banner cards, uniform edge-to-edge alignment, bottom-anchored sub-page resizing (never clips above the taskbar), and a clean Settings page (`Reset Session Stats`, `Open Task Manager`, `Start with Windows`, `Exit LyricsMeter`).
- 3×3 Appearance theme preset grid (`Default`, `Liquid Glass`, `Glyph`, `Nordic`, `Aurora`, `Cyber`, `Sunset`, `Soft Knit`) + `Customize`, custom rounded Liquid Glass dropdown picker, and pill steppers.
- Upgraded Apple-style Liquid Glass renderer with weighted translucent depth, curved optical meniscus highlight, internal caustics, and prismatic bevel rims across popups, menus, and controls.
- Bundled embedded **Poppins SemiBold / Bold** font directly in the executable (plus `Bahnschrift` for technical presets) so typography looks crisp and identical on every Windows PC.
- Compacted the network flyout popup (`244×142` classic / `262×192` modern) and tightened taskbar speed column spacing.
- Left-aligned taskbar lyrics, restored lyrics hover highlight, fixed live song detection inside Settings, and ensured update lightning bolt appears only when an update is available.
- Removed the experimental AI transcription feature.
- Added in-app update checking with SHA-256 verification and `publish-update.ps1` local release control.
- Fixed taskbar Z-order flicker, app icon loading, circular player top buttons, and `ThemeEditor` preview switching (`Form.Show` owner error).
- Eight distinct popup presets with native desktop blur, custom editor, and automatic surface contrast.

# LyricsMeter v0.2

- Lyrics switch with the song. If the selected source has no lyrics, the song title appears.
- Scroll synced lyrics and they keep moving from your chosen line.
- YouTube music titles match more reliably. Ordinary videos show the app name.
- The network popup now matches the player, and album covers refresh when tracks change.
- Windows sign-in startup handles a late taskbar and missing startup entries.
- AI transcription (Beta) can use your own compatible API endpoint, model and key. Start it from the taskbar menu to send Windows playback audio to your provider.

# LyricsMeter v0.1

First Windows release.

- Taskbar lyrics and optional network speeds.
- Artwork player with playback controls, pinning and adjustable placement.
- Lyrics source selection and YouTube title cleanup.
- Mouse-wheel lyric browsing and a reset to synced playback.
- Themes, fonts, transitions and layout settings.
- Improved taskbar attachment, menu stability and round player buttons.
- New app icon and a Windows installer with first-run configuration.