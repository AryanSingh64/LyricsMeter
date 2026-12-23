using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LyricsMeter
{
    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private ThemePalette _theme;
        private readonly DarkColorTable _table;

        internal DarkMenuRenderer(ThemePalette theme) : base(new DarkColorTable(theme))
        {
            _theme = theme;
            _table = (DarkColorTable)ColorTable;
            RoundedEdges = false;
        }

        internal void SetTheme(ThemePalette theme)
        {
            if (theme == null) return;
            _theme = theme;
            _table.SetTheme(theme);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(_theme.MenuBack);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f);
            using (Pen borderPen = new Pen(Color.FromArgb(145, _theme.MenuBorder), 1.2f))
                e.Graphics.DrawRectangle(borderPen, rect.X, rect.Y, rect.Width, rect.Height);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using (var background = new SolidBrush(_theme.MenuBack))
                e.Graphics.FillRectangle(background, new Rectangle(Point.Empty, e.Item.Size));
            if (e.Item.Selected && e.Item.Enabled)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rect = new RectangleF(4, 2, e.Item.Width - 8, e.Item.Height - 4);
                LiquidGlass.DrawGlassBody(g, rect, 7f,
                    Color.FromArgb(92, _theme.Down), Color.FromArgb(38, _theme.Up),
                    _theme.Down, _theme.Up, _theme.Light, 0.65f, 1f);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // GDI+ DrawString supports the bundled PrivateFontCollection Poppins font on every PC.
            Color ink = e.Item.Enabled ? _theme.MenuInk : _theme.MenuMuted;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var f = ThemePalette.MakeFont(ThemePalette.UiFamily, Math.Max(11.5f, e.TextFont.SizeInPoints * 1.25f), e.TextFont.Bold))
            using (var brush = new SolidBrush(ink))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                e.Graphics.DrawString(e.Text, f, brush, e.TextRectangle, sf);
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = e.ImageRectangle;
            int cx = r.Left + r.Width / 2;
            int cy = r.Top + r.Height / 2;

            using (Pen checkPen = new Pen(_theme.MenuInk, 1.8f))
            {
                checkPen.StartCap = LineCap.Round;
                checkPen.EndCap = LineCap.Round;
                checkPen.LineJoin = LineJoin.Round;
                Point[] pts = new Point[]
                {
                    new Point(cx - 4, cy),
                    new Point(cx - 1, cy + 3),
                    new Point(cx + 5, cy - 3)
                };
                g.DrawLines(checkPen, pts);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen sepPen = new Pen(_theme.Divider, 1f))
            {
                e.Graphics.DrawLine(sepPen, 8, y, e.Item.Width - 8, y);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _theme.MenuInk;
            base.OnRenderArrow(e);
        }

    }

    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        private ThemePalette _theme;

        internal DarkColorTable(ThemePalette theme)
        {
            _theme = theme;
        }

        internal void SetTheme(ThemePalette theme)
        {
            if (theme != null) _theme = theme;
        }

        public override Color ToolStripDropDownBackground { get { return _theme.MenuBack; } }
        public override Color ImageMarginGradientBegin { get { return _theme.MenuBack; } }
        public override Color ImageMarginGradientMiddle { get { return _theme.MenuBack; } }
        public override Color ImageMarginGradientEnd { get { return _theme.MenuBack; } }
        public override Color MenuBorder { get { return _theme.MenuBorder; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return _theme.MenuHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return _theme.MenuHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return _theme.MenuHover; } }
        public override Color SeparatorDark { get { return _theme.Divider; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
        public override Color CheckBackground { get { return Color.Transparent; } }
        public override Color CheckSelectedBackground { get { return Color.Transparent; } }
        public override Color CheckPressedBackground { get { return Color.Transparent; } }
    }
}
