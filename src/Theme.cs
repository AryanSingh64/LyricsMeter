using System;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LyricsMeter
{
    internal enum PopupLayout { Sidecar, Stacked, Editorial, Console, Poster, Deck, Classic }
    internal enum PopupMaterial { Solid, Glass, Frost }

    public sealed class ThemePalette
    {
        internal static readonly string[] Names = { "Default", "Liquid Glass", "Glyph", "Nordic", "Aurora", "Cyber", "Sunset", "Soft Knit", "Custom" };
        internal int Preset;
        internal bool Light, Glyph, Compact, ShowArt = true, ShowLyrics = true, ShowGraph = true;
        internal PopupLayout Layout;
        internal PopupMaterial Material;
        internal float Radius;
        internal int SurfaceOpacity;
        internal string TextFamily, TitleFamily, NumberFamily;
        internal Color Down, Up, CardTop, CardMid, CardBottom, CardDeep;
        internal Color RimTop, RimBottom, Sheen, Glow, Ink, Muted, Divider;
        internal Color MenuBack, MenuBorder, MenuHover, MenuInk, MenuMuted;

        internal static ThemePalette For(int index, bool light)
        {
            return For(index, light, index == 8 ? CustomTheme.Load() : null);
        }

        internal static ThemePalette For(int index, bool systemLight, CustomTheme custom)
        {
            int preset = index == 8 ? Math.Max(0, Math.Min(7, (custom ?? new CustomTheme()).BasePreset)) : Math.Max(0, Math.Min(7, index));
            var p = new ThemePalette { Preset = preset, Light = preset == 2 || preset == 3 || preset == 4 || preset == 7,
                Layout = PopupLayout.Sidecar, Material = PopupMaterial.Solid, Radius = 13, SurfaceOpacity = 100,
                TextFamily = UiFamily, TitleFamily = UiFamily, NumberFamily = UiFamily };
            string surface = "08090B", down = "A8C7FA", up = "A1D5C5";
            if(preset==0){p.Layout=PopupLayout.Classic;p.Radius=11;}
            switch (preset)
            {
                case 1: surface = "182334"; down = "CBE6FF"; up = "D4DEFF"; p.Material = PopupMaterial.Glass; p.Radius = 26; p.SurfaceOpacity = 62; break;
                case 2: surface = "F5F6F8"; down = "E11D1D"; up = "181A1D"; p.Layout = PopupLayout.Console; p.Radius = 32; p.Glyph = true; p.Light = true; p.NumberFamily = p.TitleFamily = UiFamily; break;
                case 3: surface = "F4F1E9"; down = "28525A"; up = "8D582F"; p.Layout = PopupLayout.Editorial; p.Material = PopupMaterial.Frost; p.Radius = 26; p.NumberFamily = p.TitleFamily = UiFamily; break;
                case 4: surface = "FFFFFF"; down = "663399"; up = "9370DB"; p.Layout = PopupLayout.Stacked; p.Material = PopupMaterial.Solid; p.Light = true; p.Radius = 16; p.SurfaceOpacity = 100; break;
                case 5: surface = "140F28"; down = "A68DF0"; up = "E6DEFF"; p.Layout = PopupLayout.Deck; p.Radius = 12; p.NumberFamily = p.TitleFamily = TechFamily; break;
                case 6: surface = "482D2E"; down = "FFC69E"; up = "F9D9C8"; p.Layout = PopupLayout.Poster; p.Material = PopupMaterial.Solid; p.Radius = 18; p.SurfaceOpacity = 84; p.TitleFamily = p.NumberFamily = UiFamily; break;
                case 7: surface = "F0DAE0"; down = "862F4B"; up = "5C3F31"; p.Layout = PopupLayout.Editorial; p.Radius = 23; p.TitleFamily = p.NumberFamily = UiFamily; break;
            }
            if (custom != null && index == 8)
            {
                p.Layout = (PopupLayout)Math.Max(0, Math.Min(6, custom.Layout));
                p.Material = (PopupMaterial)Math.Max(0, Math.Min(2, custom.Material));
                if (custom.Appearance != 0) p.Light = custom.Appearance == 1;
                else p.Light = systemLight;
                p.Radius = custom.Radius; p.SurfaceOpacity = custom.Opacity;
                p.Down = Color.FromArgb(custom.Down); p.Up = Color.FromArgb(custom.Up);
                p.Compact = custom.Compact; p.ShowArt = custom.ShowArt; p.ShowLyrics = custom.ShowLyrics; p.ShowGraph = custom.ShowGraph;
                if (custom.Font == 1) p.TitleFamily = p.NumberFamily = "Georgia";
                if (custom.Font == 2) p.TitleFamily = p.NumberFamily = TechFamily;
                if (custom.Font == 3) p.TitleFamily = p.NumberFamily = UiFamily;
            }
            else { p.Down = Hex(down); p.Up = Hex(up); }
            p.CardMid = Hex(surface);
            bool originalLight = preset == 2 || preset == 3 || preset == 4 || preset == 7;
            if (p.Light != originalLight) p.CardMid = p.Light ? Hex("F2F4F7") : Hex("252B32");
            if (preset == 0 && p.Light && index != 8) { p.Down = Hex("36669A"); p.Up = Hex("397963"); }
            p.Ink = p.Light ? Hex(preset == 7 ? "553B43" : preset == 4 ? "18181B" : "263C38") : Hex("F4F6F8");
            p.Muted = p.Light ? Hex(preset == 7 ? "85666F" : preset == 4 ? "52525B" : "65776F") : Hex("AEBACA");
            if (p.Material == PopupMaterial.Glass && !p.Light) p.Muted = Hex("EEF3F8");
            p.CardTop = Mix(p.CardMid, p.Down, preset == 4 ? .11 : preset == 1 ? .19 : .025, 255);
            p.CardBottom = Mix(p.CardMid, p.Up, preset == 4 ? .10 : preset == 1 ? .15 : .015, 255); p.CardDeep = p.CardBottom;
            p.RimTop = Color.FromArgb(p.Material == PopupMaterial.Glass ? 150 : 30, p.Light ? Color.White : Hex("D6E3E8"));
            p.RimBottom = Color.FromArgb(p.Material == PopupMaterial.Glass ? 75 : 30, p.Down);
            p.Sheen = Color.FromArgb(p.Material == PopupMaterial.Glass ? 48 : 5, Color.White); p.Glow = Color.FromArgb(preset == 4 ? 40 : 6, p.Down);
            p.Divider = Color.FromArgb(p.Light ? 27 : 34, p.Ink);
            p.MenuBack = p.CardMid; p.MenuInk = p.Ink; p.MenuMuted = p.Muted;
            p.MenuBorder = Mix(p.MenuBack, p.Ink, .2, 255); p.MenuHover = Mix(p.MenuBack, p.Down, .16, 255);
            if (SystemInformation.HighContrast)
            {
                p.Material = PopupMaterial.Solid; p.CardTop = p.CardMid = p.CardBottom = p.CardDeep = p.MenuBack = SystemColors.Window;
                p.Ink = p.MenuInk = SystemColors.WindowText; p.Muted = p.MenuMuted = SystemColors.WindowText;
                p.Down = p.Up = SystemColors.Highlight; p.MenuBorder = p.Divider = p.RimTop = p.RimBottom = SystemColors.WindowText;
                p.MenuHover = SystemColors.Highlight; p.Light = SystemColors.Window.GetBrightness() > .5;
            }
            p.Ink=Readable(p.Ink,p.CardMid,7);
            p.Muted=Readable(p.Muted,p.CardMid,4.5);
            p.Down=Readable(p.Down,p.CardMid,4.5);p.Up=Readable(p.Up,p.CardMid,4.5);
            p.MenuInk=p.Ink;p.MenuMuted=p.Muted;
            return p;
        }

        internal ThemePalette NordicDark()
        {
            var p=(ThemePalette)MemberwiseClone();
            p.Light=false;
            p.CardTop=Hex("343C42");p.CardMid=Hex("20262B");p.CardBottom=Hex("121619");p.CardDeep=Hex("0A0D0F");
            p.Ink=Hex("F6F8F9");p.Muted=Hex("B6C1C5");
            p.Down=Hex("C7ECEF");p.Up=Hex("EAC6A4");
            p.Material=PopupMaterial.Solid;p.SurfaceOpacity=92;p.Radius=30f;
            p.RimTop=Color.FromArgb(120,255,255,255);p.RimBottom=Color.FromArgb(34,255,255,255);
            p.Sheen=Color.FromArgb(26,255,255,255);p.Glow=Color.FromArgb(22,p.Down);
            p.Divider=Color.FromArgb(34,p.Ink);
            p.MenuBack=p.CardMid;p.MenuInk=p.Ink;p.MenuMuted=p.Muted;
            p.MenuBorder=Color.FromArgb(150,80,90,96);p.MenuHover=Color.FromArgb(255,50,60,66);
            return p;
        }

        internal ThemePalette OnSurface(Color surface)
        {
            var p=(ThemePalette)MemberwiseClone();p.CardTop=p.CardMid=p.CardBottom=p.CardDeep=surface;
            p.Ink=Readable(Ink,surface,7);p.Muted=Readable(Muted,surface,4.5);
            p.Down=Readable(Down,surface,4.5);p.Up=Readable(Up,surface,4.5);return p;
        }
        internal static double Luminance(Color c)
        {
            return .2126*Linear(c.R/255.0)+.7152*Linear(c.G/255.0)+.0722*Linear(c.B/255.0);
        }
        private static double Linear(double v){return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);}
        internal static double Contrast(Color a,Color b)
        { double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05); }
        internal static Color Readable(Color color,Color surface,double ratio)
        {
            if(Contrast(color,surface)>=ratio)return Color.FromArgb(255,color);
            Color end=Contrast(Color.White,surface)>Contrast(Color.Black,surface)?Color.White:Color.Black;
            for(int i=1;i<=20;i++){Color candidate=Mix(color,end,i/20.0,255);if(Contrast(candidate,surface)>=ratio)return candidate;}
            return end;
        }

        private static PrivateFontCollection _privateFonts;
        private static readonly System.Collections.Generic.List<IntPtr> _fontBuffers = new System.Collections.Generic.List<IntPtr>();
        private static FontFamily _semiFontFamily;
        private static FontFamily _boldFontFamily;
        private static string _uiFamily;
        private static string _semiFamily;
        private static string _techFamily;

        private static FontFamily LoadEmbeddedFont(string resourceName)
        {
            try
            {
                using (var stream = typeof(ThemePalette).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return null;
                    byte[] bytes = new byte[stream.Length];
                    int offset = 0;
                    while (offset < bytes.Length)
                    {
                        int read = stream.Read(bytes, offset, bytes.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }
                    int before = _privateFonts.Families.Length;
                    IntPtr ptr = Marshal.AllocCoTaskMem(bytes.Length);
                    Marshal.Copy(bytes, 0, ptr, bytes.Length);
                    _fontBuffers.Add(ptr);
                    _privateFonts.AddMemoryFont(ptr, bytes.Length);
                    foreach (var fam in _privateFonts.Families)
                    {
                        if (resourceName.IndexOf("SemiBold", StringComparison.OrdinalIgnoreCase) >= 0 && fam.Name.IndexOf("SemiBold", StringComparison.OrdinalIgnoreCase) >= 0)
                            return fam;
                        if (resourceName.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0 && resourceName.IndexOf("SemiBold", StringComparison.OrdinalIgnoreCase) < 0 && fam.Name.Equals("Poppins", StringComparison.OrdinalIgnoreCase))
                            return fam;
                    }
                    if (_privateFonts.Families.Length > before)
                        return _privateFonts.Families[_privateFonts.Families.Length - 1];
                }
            }
            catch { }
            return null;
        }

        private static void EnsureFonts()
        {
            if (_uiFamily != null) return;
            _uiFamily = "Segoe UI";
            _semiFamily = "Segoe UI Semibold";
            _techFamily = "Consolas";

            try
            {
                _privateFonts = new PrivateFontCollection();
                _semiFontFamily = LoadEmbeddedFont("LyricsMeter.Poppins-SemiBold.ttf");
                _boldFontFamily = LoadEmbeddedFont("LyricsMeter.Poppins-Bold.ttf");
                if (_boldFontFamily == null) _boldFontFamily = _semiFontFamily;
                if (_semiFontFamily == null) _semiFontFamily = _boldFontFamily;
            }
            catch { }

            bool hasPoppins = _boldFontFamily != null, hasPoppinsSemi = _semiFontFamily != null;
            bool hasVar = false, hasVarSemi = false, hasBahn = false;
            using (var fonts = new InstalledFontCollection())
                foreach (var family in fonts.Families)
                {
                    if (!hasPoppins && family.Name == "Poppins") hasPoppins = true;
                    else if (!hasPoppinsSemi && family.Name == "Poppins SemiBold") hasPoppinsSemi = true;
                    else if (family.Name == "Segoe UI Variable Text") hasVar = true;
                    else if (family.Name == "Segoe UI Variable Text Semibold") hasVarSemi = true;
                    else if (family.Name == "Bahnschrift") hasBahn = true;
                    family.Dispose();
                }
            if (hasPoppins) { _uiFamily = "Poppins"; _semiFamily = hasPoppinsSemi ? "Poppins SemiBold" : "Poppins"; }
            else if (hasVar) { _uiFamily = "Segoe UI Variable Text"; _semiFamily = hasVarSemi ? "Segoe UI Variable Text Semibold" : "Segoe UI Variable Text"; }
            if (hasBahn) _techFamily = "Bahnschrift";
        }
        internal static string UiFamily { get { EnsureFonts(); return _uiFamily; } }
        internal static string SemiFamily { get { EnsureFonts(); return _semiFamily; } }
        internal static string TechFamily { get { EnsureFonts(); return _techFamily; } }
        internal Font TextFont(float size, bool bold)
        {
            return MakeFont(TextFamily, size, bold);
        }
        internal static Font MakePointFont(float ptSize, bool bold)
        {
            EnsureFonts();
            FontFamily priv = bold ? _boldFontFamily : _semiFontFamily;
            if (priv != null)
            {
                FontStyle style = (bold && priv.IsStyleAvailable(FontStyle.Bold)) ? FontStyle.Bold : FontStyle.Regular;
                return new Font(priv, ptSize, style, GraphicsUnit.Point);
            }
            return new Font(bold ? _uiFamily : _semiFamily, ptSize, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }
        internal static Font MakeFont(string family, float size, bool bold)
        {
            EnsureFonts();
            bool useUi = (family == null || family == _uiFamily || family == _semiFamily || family == "Poppins" || family == "Poppins SemiBold");
            if (useUi)
            {
                FontFamily priv = bold ? _boldFontFamily : _semiFontFamily;
                if (priv != null)
                {
                    FontStyle style = (bold && priv.IsStyleAvailable(FontStyle.Bold)) ? FontStyle.Bold : FontStyle.Regular;
                    return new Font(priv, size, style, GraphicsUnit.Pixel);
                }
            }
            if (!bold && (family == _uiFamily || family == null))
                return new Font(_semiFamily, size, FontStyle.Regular, GraphicsUnit.Pixel);
            return new Font(family ?? _uiFamily, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        internal static Font MakeFont(string family, float size, bool bold, bool italic)
        {
            if (!italic) return MakeFont(family, size, bold);
            EnsureFonts();
            bool useUi = (family == null || family == _uiFamily || family == _semiFamily || family == "Poppins" || family == "Poppins SemiBold");
            if (useUi)
            {
                FontFamily priv = bold ? _boldFontFamily : _semiFontFamily;
                if (priv != null)
                {
                    FontStyle st = FontStyle.Italic;
                    if (bold && priv.IsStyleAvailable(FontStyle.Bold | FontStyle.Italic)) st = FontStyle.Bold | FontStyle.Italic;
                    else if (priv.IsStyleAvailable(FontStyle.Italic)) st = FontStyle.Italic;
                    else if (bold && priv.IsStyleAvailable(FontStyle.Bold)) st = FontStyle.Bold;
                    else st = FontStyle.Regular;
                    return new Font(priv, size, st, GraphicsUnit.Pixel);
                }
            }
            return new Font(family ?? _uiFamily, size, (bold ? FontStyle.Bold : FontStyle.Regular) | FontStyle.Italic, GraphicsUnit.Pixel);
        }
        internal static Color Hex(string value) { return Color.FromArgb(255, Convert.ToInt32(value.Substring(0, 2), 16), Convert.ToInt32(value.Substring(2, 2), 16), Convert.ToInt32(value.Substring(4, 2), 16)); }
        internal static int Migrate(int old) { return new[] { 0, 5, 6, 2, 4, 6, 4, 5, 3, 6, 0, 1, 2 }[Math.Max(0, Math.Min(12, old))]; }
        internal static Color Mix(Color a, Color b, double amount, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), (int)(a.R + (b.R-a.R)*amount), (int)(a.G+(b.G-a.G)*amount), (int)(a.B+(b.B-a.B)*amount));
        }
    }

    internal sealed class CustomTheme
    {
        private const string Key = @"Software\LyricsMeter\CustomPopup";
        internal int BasePreset = 1, Layout = 0, Material = 1, Appearance = 2, Radius = 26, Opacity = 68, Font;
        internal int Down = unchecked((int)0xFFD6F3FF), Up = unchecked((int)0xFFB5E8DC);
        internal bool Compact, ShowArt = true, ShowLyrics = true, ShowGraph = true;
        internal static CustomTheme Load(string keyPath = Key)
        {
            var c = new CustomTheme();
            try { using (var key = Registry.CurrentUser.OpenSubKey(keyPath)) if (key != null)
            {
                c.BasePreset = Read(key, "BasePreset", 1, 0, 7); c.Layout = Read(key, "Layout", 0, 0, 6);
                c.Material = Read(key, "Material", 1, 0, 2); c.Appearance = Read(key, "Appearance", 2, 0, 2);
                c.Radius = Read(key, "Radius", 26, 0, 32); c.Opacity = Read(key, "Opacity", 68, 18, 100); c.Font = Read(key, "Font", 0, 0, 3);
                c.Down = Read(key, "Down", c.Down, int.MinValue, int.MaxValue) | unchecked((int)0xFF000000);
                c.Up = Read(key, "Up", c.Up, int.MinValue, int.MaxValue) | unchecked((int)0xFF000000);
                c.Compact = Read(key, "Compact", 0, 0, 1) == 1; c.ShowArt = Read(key, "Art", 1, 0, 1) == 1;
                c.ShowLyrics = Read(key, "Lyrics", 1, 0, 1) == 1; c.ShowGraph = Read(key, "Graph", 1, 0, 1) == 1;
            }} catch (System.Security.SecurityException) {} catch (UnauthorizedAccessException) {} catch (System.IO.IOException) {}
            return c;
        }
        private static int Read(RegistryKey k, string name, int fallback, int min, int max) { object v = k.GetValue(name); return v is int ? Math.Max(min, Math.Min(max, (int)v)) : fallback; }
        internal void Save(string keyPath = Key)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                k.SetValue("BasePreset", BasePreset); k.SetValue("Layout", Layout); k.SetValue("Material", Material); k.SetValue("Appearance", Appearance);
                k.SetValue("Radius", Radius); k.SetValue("Opacity", Opacity); k.SetValue("Down", Down); k.SetValue("Up", Up); k.SetValue("Font", Font);
                k.SetValue("Compact", Compact ? 1 : 0); k.SetValue("Art", ShowArt ? 1 : 0); k.SetValue("Lyrics", ShowLyrics ? 1 : 0); k.SetValue("Graph", ShowGraph ? 1 : 0);
            }
        }
    }
}
