# LyricsMeter popup design proposal

The native Windows implementation now lives in `src/Theme.cs`, `src/PopupSurface.cs`, `src/FlyoutForm.cs`, `src/MusicPopup.cs` and `src/ThemeEditor.cs`. Right-click the taskbar widget > Theme to select a preset, or Customize... to edit a saved native Custom appearance. The material is drawn in code over a Windows compositor blur host; the Soft Knit image is now embedded in the app as a fabric surface. The original HTML sheet below remains the design reference. Its browser JSON export is separate from the native registry-backed Custom settings.

Open [index.html](index.html) in a modern browser. The file works offline; its only image dependency is the included textile reference. This is a reviewable design sheet, not a change to the native Windows app.

The [comparison sheet](design-sheet.png) is also exported as a PNG. Individual pairs: [Default](default-preview.png), [Liquid Glass](liquid-glass-preview.png), [Glyph](glyph-preview.png), [Nordic](nordic-preview.png), [Aurora](aurora-preview.png), [Cyber](cyber-preview.png), [Sunset](sunset-preview.png), [Soft Knit](knit-preview.png). The [Custom studio](custom-studio.png) has its own static preview.

Use **Contact sheet** for comparison or the detailed view to inspect both popups. The player buttons simulate play/pause, track changes, shuffle, repeat, pinning and seeking using sample content. No media session is controlled. The drag handle illustrates the proposed native window affordance.

## Proposed preset collection

| Preset | Network popup | Player popup | Material |
| --- | --- | --- | --- |
| Default | Speed rail beside the history chart | Compact artwork sidecar, lyric focus | Opaque native graphite |
| Liquid Glass | Large transparent readouts, optical rim | Inset artwork, floating control capsule | Blurred transparent glass |
| Glyph | Console-style metric rows and compact chart | Thumbnail player, square orange transport key | Dotted matte charcoal |
| Nordic | Divided speed panels, serif numerals | Album-sleeve split, editorial lyric treatment | Warm ceramic paper |
| Aurora | Metric tiles above an inset chart well | Arched artwork, softly lit transport | Smoky mineral frost |
| Cyber | Instrument-style rows, lime status header | Console composition, hard transport key | Dark coated metal |
| Sunset | Oversized download figure and wide chart | Edge-to-edge artwork poster and overlay title | Smoked rose glass |
| Soft Knit | Fabric-colored top edge, stitched footer | Tilted album print, ceramic controls | Blush ceramic and textile |
| Custom | Editable composition, surface, accents, spacing | Same editor updates the paired player | Local saved settings / JSON export |

These eight proposed families replace the current thirteen-entry color palette list rather than extending it with more recolors. The design sheet preserves the existing network metrics: current speeds, peaks, session totals and recent history. It adds no unimplemented network diagnostics. Existing palette colors can remain available as accents in Custom. Windows (System) becomes Default; other existing theme choices need an explicit migration when the application is implemented.

The supplied pink knit image is treated as a visual reference, not as instructions. It is used behind the Soft Knit popups, while the reading surfaces stay solid. Album art is drawn procedurally in CSS and the song, lyric and telemetry values are illustrative.

## Custom studio

- Start from any family; choose stacked, sidecar, editorial, poster or console composition.
- Choose liquid glass, opaque or frosted surfaces; adjust two accents, radius, opacity and spacing.
- Toggle artwork, lyrics and the activity graph.
- Save in browser local storage, reset, or export a JSON design recipe.
- JSON is a design handoff artifact. The Windows application does not import it yet.

## Native implementation handoff

Current `src/Theme.cs` supplies color tokens. The proposed implementation also needs layout, material, typography, shape and control-style tokens. `src/FlyoutForm.cs` currently clears to black and draws a fixed composition. `src/MusicPopup.cs` likewise needs layout strategies rather than only a palette update. Existing media commands, lyric follow/reset behavior, pinning, dragging, taskbar positioning and DPI handling should remain functional across strategies.

`src/LiquidGlass.cs` currently paints gradients and grain; that does not by itself provide a real desktop backdrop. This HTML study uses `backdrop-filter` to demonstrate blur, tint and optical highlights over a simulated desktop. Windows composition support must be validated against the current WinForms/layered-window architecture. Do not substitute a flat tinted card and call that equivalent glass. Where native backdrop effects are unavailable, use a deliberately opaque fallback with clear text.

The original proposed Default followed system appearance; the native Default now restores the artwork-first black player at the user's request. The sheet previews its dark treatment; it does not implement OS appearance detection. Native rollout also needs light variants, keyboard focus, disabled and unavailable media commands, paused/no-media/no-art/no-lyrics states, disconnected/zero-speed network states, high contrast, reduced transparency, reduced motion, long titles, scaling at 100/125/150/200%, and popup placement near every display edge. This first sheet illustrates the principal populated state of each family.

Animation descriptions in the sheet are proposed native behavior; there are no continuously running decorative effects in the preview. Static charts are sample data, not a benchmark or a live monitor.
