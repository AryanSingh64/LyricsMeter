using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LyricsMeter
{
    internal sealed class UpdateNotice : Form
    {
        private readonly Label _status;
        private readonly Button _update, _later;
        private readonly Timer _close = new Timer { Interval = 12000 };
        private int _progress = -1;
        internal event EventHandler UpdateRequested;

        internal UpdateNotice(string version)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(24, 27, 36);
            ForeColor = Color.FromArgb(247, 248, 250);
            Font = new Font(ThemePalette.UiFamily, 9);
            ClientSize = new Size(312, 128);
            Padding = new Padding(16);

            var title = new Label
            {
                Text = "Update available",
                Bounds = new Rectangle(18, 14, 276, 24),
                BackColor = Color.Transparent,
                Font = new Font(ThemePalette.UiFamily, 11.5f, FontStyle.Bold),
                ForeColor = ForeColor
            };
            _status = new Label
            {
                Text = "LyricsMeter v" + version + " is ready to install",
                Bounds = new Rectangle(18, 39, 276, 20),
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(196, 206, 222)
            };
            _later = new Button
            {
                Text = "Later",
                Bounds = new Rectangle(124, 84, 78, 29),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(44, 50, 64),
                ForeColor = Color.FromArgb(228, 232, 240),
                Cursor = Cursors.Hand
            };
            _update = new Button
            {
                Text = "Update",
                Bounds = new Rectangle(210, 84, 84, 29),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(72, 138, 255),
                ForeColor = Color.White,
                Font = new Font(ThemePalette.UiFamily, 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _later.FlatAppearance.BorderSize = 0;
            _update.FlatAppearance.BorderSize = 0;
            _later.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 66, 84);
            _update.FlatAppearance.MouseOverBackColor = Color.FromArgb(92, 154, 255);

            Controls.AddRange(new Control[] { title, _status, _update, _later });
            _later.Click += (s, e) => Close();
            _update.Click += (s, e) => { _close.Stop(); if (UpdateRequested != null) UpdateRequested(this, EventArgs.Empty); };
            _close.Tick += (s, e) => Close();
            Shown += (s, e) => _close.Start();
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            UpdateRegions();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateRegions(); }
        protected override void OnLoad(EventArgs e) { base.OnLoad(e); UpdateRegions(); }

        private static void RoundControl(Control c, float radius)
        {
            if (c == null || c.IsDisposed || c.Width < 1 || c.Height < 1) return;
            var old = c.Region;
            using (var path = LiquidGlass.RoundedRect(new RectangleF(0, 0, c.Width, c.Height), radius))
                c.Region = new Region(path);
            if (old != null) old.Dispose();
        }

        private void UpdateRegions()
        {
            if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
            float s = IsHandleCreated ? this.DeviceScale() : 1f;
            RoundControl(this, 16f * s);
            RoundControl(_update, 10f * s);
            RoundControl(_later, 10f * s);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = IsHandleCreated ? this.DeviceScale() : 1f;
            var rimRect = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
            using (var path = LiquidGlass.RoundedRect(rimRect, 15.4f * s))
            using (var rim = new Pen(Color.FromArgb(68, 224, 232, 255), Math.Max(1f, s)))
                g.DrawPath(rim, path);

            if (_progress >= 0)
            {
                var track = new RectangleF(18f * s, 66f * s, Width - 36f * s, 6f * s);
                using (var tp = LiquidGlass.RoundedRect(track, 3f * s))
                using (var tb = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                    g.FillPath(tb, tp);
                float fillW = Math.Max(6f * s, track.Width * Math.Max(0f, Math.Min(100f, _progress)) / 100f);
                var fill = new RectangleF(track.X, track.Y, fillW, track.Height);
                using (var fp = LiquidGlass.RoundedRect(fill, 3f * s))
                using (var fb = new LinearGradientBrush(fill, Color.FromArgb(88, 166, 255), Color.FromArgb(146, 128, 255), 0f))
                    g.FillPath(fb, fp);
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal void DownloadProgress(int percent)
        {
            if (IsDisposed) return;
            _close.Stop();
            _progress = Math.Max(0, Math.Min(100, percent));
            _status.Text = "Downloading update... " + _progress + "%";
            _update.Enabled = false;
            _update.BackColor = Color.FromArgb(52, 62, 82);
            _update.ForeColor = Color.FromArgb(156, 168, 188);
            _later.Text = "Cancel";
            Invalidate();
        }

        internal void Retry(string text)
        {
            if (IsDisposed) return;
            _progress = -1;
            _status.Text = text;
            _update.Enabled = true;
            _update.BackColor = Color.FromArgb(72, 138, 255);
            _update.ForeColor = Color.White;
            _later.Text = "Later";
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _close.Dispose();
            base.Dispose(disposing);
        }
    }
}
