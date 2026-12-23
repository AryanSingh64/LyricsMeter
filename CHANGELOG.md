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