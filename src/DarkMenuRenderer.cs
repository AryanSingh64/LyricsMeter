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
            Rectangle rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (Pen borderPen = new Pen(_theme.MenuBorder, 1f))
            {
                e.Graphics.DrawRectangle(borderPen, rect);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using (var background = new SolidBrush(_theme.MenuBack))
                e.Graphics.FillRectangle(background, new Rectangle(Point.Empty, e.Item.Size));
            if (e.Item.Selected && e.Item.Enabled)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle rect = new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4);
                using (GraphicsPath path = LiquidGlass.RoundedRect(rect, 5))
                using (SolidBrush brush = new SolidBrush(_theme.MenuHover))
                {
                    g.FillPath(brush, path);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // WinForms substitutes system gray when it draws disabled items.
            // Status rows carry information even when they have no click action.
            Color ink = e.Item.Enabled ? _theme.MenuInk : _theme.MenuMuted;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, ink, e.TextFormat);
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
