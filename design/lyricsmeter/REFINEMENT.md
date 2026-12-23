# Native popup refinement

The native player now supersedes the first HTML proposal. Default restores the original black player with full artwork, centered metadata and lyrics above the transport. Other presets use separate compositions: a glass sidecar, compact Glyph console, Nordic editorial split, centered square Aurora album, wide Cyber deck, blended Sunset poster and fabric-backed Soft Knit print.

Lyrics have no container outline or separator. They are centered in the taskbar and player; longer player lines wrap. Taskbar colors follow taskbar appearance independently of light/dark popup themes. Popup text and accents are corrected against the surface; Sunset also derives its body color from the artwork and adjusts its actual rendered labels, progress and transport accordingly.

The supplied pink knit PNG is embedded as `LyricsMeter.soft-knit.png`, with paper treatment behind metadata and controls to preserve readability. Glass continues to use the Windows compositor rather than a screenshot. Default, Aurora and Sunset use opaque surfaces with deliberate color and artwork transitions.

References reviewed: [Apple Music MiniPlayer](https://support.apple.com/guide/music/use-music-miniplayer-mus71d7dcfce/mac) for compact, centered artwork-led hierarchy; [Spotify Now Playing](https://support.spotify.com/us/article/now-playing/) for track-focused controls; [TIDAL player redesign coverage](https://piunikaweb.com/2026/05/06/tidal-ios-music-player-redesign-rolling-out/) for an artwork-colored, immersive player. No third-party player assets or branding are bundled.

Validation: native screenshots for all eight presets, surface contrast checks, light/dark taskbar contrast, centered and wrapped lyric rendering, first-open network display, a seamless poster transition, bright-artwork foreground adaptation, 56 layout combinations, screen-edge placement, pinned position, artwork refresh and synchronized lyric scrolling. Screenshots are exported under `bin/preset-previews` by `tests/run-popup-presets.ps1`.
