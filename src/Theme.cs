using System.Drawing;

namespace LyricsMeter
{
    /// <summary>
    /// Central colour model shared by the taskbar widget, telemetry card, media popup,
    /// lyrics window and context menu so a theme change is applied everywhere at once.
    /// </summary>
    public sealed class ThemePalette
    {
        internal bool Light, Glyph;

        internal Color Down;
        internal Color Up;

        // Cards / popups (slightly denser for text legibility).
        internal Color CardTop, CardMid, CardBottom, CardDeep;

        internal Color RimTop, RimBottom;
        internal Color Sheen;
        internal Color Glow;

        internal Color Ink, Muted, Divider;

        internal Color MenuBack, MenuBorder, MenuHover, MenuInk, MenuMuted;

        internal static ThemePalette For(int index, bool light)
        {
            var p = new ThemePalette { Light = light };

            Color darkDown, darkUp, lightDown, lightUp;
            switch (index)
            {
                case 1: // Cyber Neon
                    darkDown = Rgb(244, 114, 182); darkUp = Rgb(34, 211, 238);
                    lightDown = Rgb(219, 39, 119); lightUp = Rgb(8, 145, 178);
                    break;
                case 2: // Amber Dusk
                    darkDown = Rgb(251, 191, 36); darkUp = Rgb(251, 113, 133);
                    lightDown = Rgb(217, 119, 6); lightUp = Rgb(225, 29, 72);
                    break;
                case 3: // Monochrome
                    darkDown = Rgb(248, 250, 252); darkUp = Rgb(148, 163, 184);
                    lightDown = Rgb(30, 41, 59); lightUp = Rgb(100, 116, 139);
                    break;
                case 4: // Aurora
                    darkDown = Rgb(45, 212, 191); darkUp = Rgb(167, 139, 250);
                    lightDown = Rgb(13, 148, 136); lightUp = Rgb(124, 58, 237);
                    break;
                case 5: // Crimson
                    darkDown = Rgb(248, 113, 113); darkUp = Rgb(250, 204, 21);
                    lightDown = Rgb(220, 38, 38); lightUp = Rgb(202, 138, 4);
                    break;
                case 6: // Lavender
                    darkDown = Rgb(129, 140, 248); darkUp = Rgb(232, 121, 249);
                    lightDown = Rgb(79, 70, 229); lightUp = Rgb(192, 38, 211);
                    break;
                case 7: // Matrix
                    darkDown = Rgb(74, 222, 128); darkUp = Rgb(34, 197, 94);
                    lightDown = Rgb(22, 163, 74); lightUp = Rgb(21, 128, 61);
                    break;
                case 8: // Nordic
                    darkDown = Rgb(125, 211, 252); darkUp = Rgb(203, 213, 225);
                    lightDown = Rgb(3, 105, 161); lightUp = Rgb(71, 85, 105);
                    break;
                case 9: // Sunset
                    darkDown = Rgb(251, 146, 60); darkUp = Rgb(244, 63, 94);
                    lightDown = Rgb(234, 88, 12); lightUp = Rgb(225, 29, 72);
                    break;
                case 12:
                    p.Glyph = true;
                    darkDown = Rgb(255, 106, 65); darkUp = Rgb(215, 215, 210);
                    lightDown = Rgb(173, 53, 28); lightUp = Rgb(52, 53, 52);
                    break;
                case 10:
                case 11:
                    int accent;
                    bool opaque;
                    if (DwmGetColorizationColor(out accent, out opaque) != 0) accent = 0x0078D4;
                    darkDown = Mix(Color.FromArgb(accent), Color.White, 0.35, 255);
                    lightDown = Mix(Color.FromArgb(accent), Color.Black, 0.20, 255);
                    darkUp = Rgb(210, 214, 220); lightUp = Rgb(55, 59, 65);
                    break;
                default: // 0: Ocean
                    darkDown = Rgb(56, 189, 248); darkUp = Rgb(52, 211, 153);
                    lightDown = Rgb(2, 132, 199); lightUp = Rgb(5, 150, 105);
                    break;
            }

            p.Down = light ? lightDown : darkDown;
            p.Up = light ? lightUp : darkUp;

            if (light)
            {

                p.RimTop = Color.FromArgb(220, 255, 255, 255);
                p.RimBottom = Color.FromArgb(96, p.Down);
                p.Sheen = Color.FromArgb(120, 255, 255, 255);
                p.Glow = Color.FromArgb(30, p.Down);

                p.Ink = Rgb(15, 23, 42);
                p.Muted = Rgb(92, 106, 126);
                p.Divider = Color.FromArgb(22, 15, 23, 42);

                p.MenuBack = Rgb(250, 251, 253);
                p.MenuInk = Rgb(15, 23, 42);
                p.MenuMuted = Rgb(61, 73, 89);
            }
            else
            {

                p.RimTop = Color.FromArgb(120, 255, 255, 255);
                p.RimBottom = Color.FromArgb(46, p.Down);
                p.Sheen = Color.FromArgb(46, 255, 255, 255);
                p.Glow = Color.FromArgb(44, p.Down);

                p.Ink = Rgb(250, 251, 253);
                p.Muted = Rgb(165, 178, 194);
                p.Divider = Color.FromArgb(26, 255, 255, 255);

                p.MenuBack = Rgb(32, 38, 47);
                p.MenuInk = Rgb(241, 245, 249);
                p.MenuMuted = Rgb(207, 216, 227);
            }

            // Blend both accents into the surfaces as well as their controls.
            double strength = index == 10 ? 0.12 : (light ? 0.28 : 0.38);
            if (p.Glyph) p.MenuBack = light ? Rgb(246, 244, 239) : Rgb(21, 21, 23);
            p.MenuBack = Mix(p.MenuBack, p.Down, strength * 0.36, 255);
            p.CardTop = Mix(p.MenuBack, p.Down, strength, 255);
            p.CardMid = Mix(p.MenuBack, p.Down, strength * 0.38, 255);
            p.CardBottom = Mix(p.MenuBack, p.Up, strength * 0.28, 255);
            p.CardDeep = Mix(p.MenuBack, p.Up, strength * 0.48, 255);
            p.MenuHover = Mix(p.MenuBack, p.Down, light ? 0.22 : 0.18, 255);
            p.MenuBorder = Mix(p.MenuBack, p.Up, 0.46, 255);
            return p;
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmGetColorizationColor(out int color, out bool opaque);

        private static Color Rgb(int r, int g, int b)
        {
            return Color.FromArgb(255, r, g, b);
        }

        internal static Color Mix(Color baseColor, Color tint, double amount, int alpha)
        {
            return Color.FromArgb(alpha,
                (int)(baseColor.R + (tint.R - baseColor.R) * amount),
                (int)(baseColor.G + (tint.G - baseColor.G) * amount),
                (int)(baseColor.B + (tint.B - baseColor.B) * amount));
        }
    }
}
