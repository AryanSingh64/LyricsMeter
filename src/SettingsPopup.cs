using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LyricsMeter
{
    internal sealed class SettingsState
    {
        internal bool ShowSpeed;
        internal bool ShowLyrics;
        internal bool ShowTransport;
        internal bool AlwaysOnTop;
        internal bool UseBits;
        internal bool AlignLeft;
        internal int ThemeIndex;
        internal int TransitionIndex;
        internal bool AutoWidth;
        internal int CustomWidth;
        internal int SectionGap;
        internal int PopupGap;
        internal int LyricsSource;
        internal bool StartWithWindows;
        internal bool ReduceAnimations;
        internal bool AutoUpdate;
        internal string VersionText;
        internal string UpdateVersion;
        internal bool HasSong;
        internal bool HasLyrics;
        internal string LyricsActionText;
        internal string[] TransitionNames;
    }

    internal sealed class SettingsPopup : Form
    {
        private enum Page { Home, Appearance, Source, Settings }

        // Midnight twilight + glossy Windows Aero palette
        private static readonly Color CardBgTop = Color.FromArgb(19, 17, 32);
        private static readonly Color CardBgBot = Color.FromArgb(11, 10, 20);
        private static readonly Color CardBg = Color.FromArgb(15, 13, 25);
        private static readonly Color FrameBorderTop = Color.FromArgb(164, 134, 240);
        private static readonly Color FrameBorderBot = Color.FromArgb(78, 68, 128);
        private static readonly Color SegInactiveTop = Color.FromArgb(44, 40, 62);
        private static readonly Color SegInactiveBot = Color.FromArgb(28, 25, 42);
        private static readonly Color SegActiveTop = Color.FromArgb(250, 248, 255);
        private static readonly Color SegActiveBot = Color.FromArgb(212, 206, 232);
        private static readonly Color SegActiveText = Color.FromArgb(20, 18, 30);
        private static readonly Color CheckCream = Color.FromArgb(248, 238, 214);
        private static readonly Color CheckAccent = Color.FromArgb(198, 148, 255);
        private static readonly Color MutedInk = Color.FromArgb(204, 204, 232);
        private static readonly Color BoltYellow = Color.FromArgb(255, 214, 64);

        private Page _page = Page.Home;
        private float _scale = 1f;
        private Bitmap _logoBitmap;
        private Bitmap _appearanceArt;
        private Bitmap _sourceArt;
        private Bitmap _settingsArt;
        private Bitmap _knitArt;
        private Bitmap _bgArt;
        private SettingsState _state = new SettingsState();
        private bool _syncing;
        private readonly ToolTip _tips = new ToolTip();

        // Home controls
        private readonly ModeToggle _modeToggle;
        private readonly StyledCheck _alwaysOnTop, _transport;
        private readonly StyledCheck _showInBits;
        private readonly BannerCard _appearanceCard;
        private readonly BannerCard _sourceCard;
        private readonly BannerCard _settingsCard;
        private readonly FooterBar _footer;

        // Sub-page header & controls (drawn directly on Form for seamless Aero aura bg)
        private readonly AeroButton _backButton;
        private readonly Label _subTitle;

        // Appearance controls (3x3 theme grid + position + fonts + transition picker + width + spacing)
        private readonly ThemeTile[] _themeTiles = new ThemeTile[8];
        private readonly AeroButton _customizeTile;
        private readonly StyledCheck _posLeft;
        private readonly StyledCheck _posRight;
        private readonly AeroButton _fontLyricsBtn;
        private readonly AeroButton _fontSpeedBtn;
        private readonly AeroButton _fontResetBtn;
        private readonly AeroPicker _transPicker;
        private readonly StyledCheck _autoWidthCheck;
        private readonly AeroStepper _widthStepper;
        private readonly AeroStepper _spacingStepper;
        private readonly AeroStepper _gapStepper;

        // Source controls (2x5 bubbly source tiles + View/Retry lyrics button)
        private readonly SourceTile[] _sourceTiles = new SourceTile[LyricsLookup.SourceNames.Length];
        private readonly AeroButton _viewLyricsBtn;

        // Settings controls (clean, focused set matching user preference)
        private readonly AeroButton _resetStatsBtn;
        private readonly AeroButton _taskMgrBtn;
        private readonly AeroButton _checkUpdateBtn;
        private readonly AeroButton _sendLogsBtn;
        private readonly StyledCheck _startupCheck;
        private readonly StyledCheck _reduceAnimCheck;
        private readonly StyledCheck _autoUpdateCheck;
        private readonly AeroButton _exitBtn;

        // Sub-page section labels
        private readonly Label _lblPos;
        private readonly Label _lblFonts;
        private readonly Label _lblTrans;
        private readonly Label _lblWidth;
        private readonly Label _lblSpace;
        private readonly Label _lblSpaceCap;
        private readonly Label _lblGapCap;
        private readonly Label _lblSrc;

        // Callbacks
        internal Action<bool, bool> ModeChanged;
        internal Action<bool> AlwaysOnTopChanged, TransportChanged;
        internal Action<bool> UseBitsChanged;
        internal Action<bool> AlignLeftChanged;
        internal Action<int> ThemeChanged;
        internal Action CustomizeThemeClicked;
        internal Action<int> TransitionChanged;
        internal Action<bool, int> WidthChanged;
        internal Action<int> SectionGapChanged;
        internal Action<int> PopupGapChanged;
        internal Action<bool> ChooseFontClicked;
        internal Action RestoreFontsClicked;
        internal Action<int> SourceChanged;
        internal Action LyricsActionClicked;
        internal Action ResetStatsClicked;
        internal Action OpenTaskManagerClicked;
        internal Action StartWithWindowsClicked;
        internal Action<bool> ReduceAnimationsChanged;
        internal Action CheckUpdatesClicked;
        internal Action SendLogsClicked;
        internal Action<bool> AutoUpdateChanged;
        internal Action UpdateBadgeClicked;
        internal Action ExitClicked;

        internal bool OwnsOpenPopup(Point screenPoint)
        {
            return _transPicker != null && _transPicker.ContainsOpenMenu(screenPoint);
        }

        private static Bitmap LoadEmbeddedBitmap(string resourceName)
        {
            try
            {
                using (var stream = typeof(SettingsPopup).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream != null)
                        using (var img = Image.FromStream(stream))
                            return new Bitmap(img);
                }
            }
            catch { }
            return null;
        }

        internal SettingsPopup(Icon appIcon)
        {
            _logoBitmap = LoadEmbeddedBitmap("LyricsMeter.logo-48.png");
            if (_logoBitmap == null && appIcon != null)
            {
                try { _logoBitmap = appIcon.ToBitmap(); } catch { }
            }
            _appearanceArt = LoadEmbeddedBitmap("LyricsMeter.banner-appearance.png");
            _sourceArt = LoadEmbeddedBitmap("LyricsMeter.banner-source.png");
            _settingsArt = LoadEmbeddedBitmap("LyricsMeter.banner-settings.png");
            _knitArt = LoadEmbeddedBitmap("LyricsMeter.soft-knit.png");
            _bgArt = LoadEmbeddedBitmap("LyricsMeter.settings-bg.jpg");

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            KeyPreview = true;
            BackColor = CardBg;
            ForeColor = Color.White;
            Font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12.5f, false);
            AccessibleName = "LyricsMeter settings";

            KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                if (_transPicker != null && _transPicker.HasOpenMenu) { _transPicker.CloseMenu(); return; }
                if (_page != Page.Home) ShowPage(Page.Home);
                else Hide();
            };

            VisibleChanged += (s, e) =>
            {
                if (!Visible && _transPicker != null) _transPicker.CloseMenu();
            };

            // Home controls
            _modeToggle = new ModeToggle();
            _modeToggle.SelectionChanged += mode =>
            {
                if (_syncing || ModeChanged == null) return;
                if (mode == 0) ModeChanged(true, false);
                else if (mode == 1) ModeChanged(true, true);
                else ModeChanged(false, true);
            };

            _transport = new StyledCheck("Taskbar playback controls");
            _transport.CheckedChanged += (s,e) => { if (!_syncing && TransportChanged != null) TransportChanged(_transport.Checked); };
            _alwaysOnTop = new StyledCheck("Always on top");
            _alwaysOnTop.CheckedChanged += (s, e) => { if (!_syncing && AlwaysOnTopChanged != null) AlwaysOnTopChanged(_alwaysOnTop.Checked); };
            _showInBits = new StyledCheck("Show in Bits");
            _showInBits.CheckedChanged += (s, e) => { if (!_syncing && UseBitsChanged != null) UseBitsChanged(_showInBits.Checked); };

            _appearanceCard = new BannerCard("Appearance", _appearanceArt,
                Color.FromArgb(196, 132, 252), Color.FromArgb(246, 173, 108),
                Color.FromArgb(212, 22, 16, 42), Color.FromArgb(38, 56, 28, 72));
            _appearanceCard.Click += (s, e) => ShowPage(Page.Appearance);

            _sourceCard = new BannerCard("Source", _sourceArt,
                Color.FromArgb(124, 232, 178), Color.FromArgb(192, 132, 252),
                Color.FromArgb(212, 16, 28, 22), Color.FromArgb(28, 22, 48, 36));
            _sourceCard.Click += (s, e) => ShowPage(Page.Source);

            _settingsCard = new BannerCard("Settings", _settingsArt,
                Color.FromArgb(110, 226, 246), Color.FromArgb(164, 136, 248),
                Color.FromArgb(216, 12, 22, 38), Color.FromArgb(24, 18, 44, 62));
            _settingsCard.Click += (s, e) => ShowPage(Page.Settings);

            _footer = new FooterBar(_logoBitmap);
            _footer.BoltClicked += (s, e) => { Hide(); if (UpdateBadgeClicked != null) UpdateBadgeClicked(); };
            _footer.VersionClicked += (s, e) =>
            {
                bool hasUpd = _state != null && !string.IsNullOrEmpty(_state.UpdateVersion);
                Hide();
                if (hasUpd) { if (UpdateBadgeClicked != null) UpdateBadgeClicked(); }
                else { if (CheckUpdatesClicked != null) CheckUpdatesClicked(); }
            };
            _tips.SetToolTip(_footer, "LyricsMeter");

            // Sub-page header
            _backButton = new AeroButton("\u2190 Back", Color.FromArgb(66, 56, 102), Color.FromArgb(34, 29, 54), Color.FromArgb(156, 132, 224));
            _backButton.Click += (s, e) => ShowPage(Page.Home);
            _subTitle = new Label
            {
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft
            };

            // Appearance sub-page: 3x3 theme grid matching user mockup
            for (int i = 0; i < 8; i++)
            {
                int idx = i;
                var tile = new ThemeTile(ThemePalette.Names[i], i, i == 7 ? _knitArt : null);
                tile.Click += (s, e) =>
                {
                    if (_syncing) return;
                    if (ThemeChanged != null) ThemeChanged(idx);
                };
                _themeTiles[i] = tile;
                Controls.Add(tile);
            }
            _customizeTile = new AeroButton("Customize", Color.FromArgb(158, 66, 78), Color.FromArgb(98, 38, 48), Color.FromArgb(244, 148, 162));
            _customizeTile.Click += (s, e) => { Hide(); if (CustomizeThemeClicked != null) CustomizeThemeClicked(); };

            _lblPos = MakeCaption("Taskbar position");
            _posLeft = new StyledCheck("Left edge");
            _posRight = new StyledCheck("Right edge");
            _posLeft.CheckedChanged += (s, e) =>
            {
                if (_syncing) return;
                if (_posLeft.Checked) { _syncing = true; _posRight.SetCheckedImmediate(false); _syncing = false; if (AlignLeftChanged != null) AlignLeftChanged(true); }
                else if (!_posRight.Checked) { _syncing = true; _posLeft.SetCheckedImmediate(true); _syncing = false; }
            };
            _posRight.CheckedChanged += (s, e) =>
            {
                if (_syncing) return;
                if (_posRight.Checked) { _syncing = true; _posLeft.SetCheckedImmediate(false); _syncing = false; if (AlignLeftChanged != null) AlignLeftChanged(false); }
                else if (!_posLeft.Checked) { _syncing = true; _posRight.SetCheckedImmediate(true); _syncing = false; }
            };

            _lblFonts = MakeCaption("Text appearance");
            _fontLyricsBtn = new AeroButton("Lyrics...", Color.FromArgb(66, 54, 108), Color.FromArgb(34, 28, 56), Color.FromArgb(182, 134, 240));
            _fontLyricsBtn.Click += (s, e) => { Hide(); if (ChooseFontClicked != null) ChooseFontClicked(true); };
            _fontSpeedBtn = new AeroButton("Speed...", Color.FromArgb(66, 54, 108), Color.FromArgb(34, 28, 56), Color.FromArgb(182, 134, 240));
            _fontSpeedBtn.Click += (s, e) => { Hide(); if (ChooseFontClicked != null) ChooseFontClicked(false); };
            _fontResetBtn = new AeroButton("Reset", Color.FromArgb(58, 50, 86), Color.FromArgb(30, 26, 46), Color.FromArgb(148, 128, 200));
            _fontResetBtn.Click += (s, e) => { if (RestoreFontsClicked != null) RestoreFontsClicked(); };

            _lblTrans = MakeCaption("Lyric transition");
            _transPicker = new AeroPicker(new[] { "Instant", "Fade", "Slide", "Spring", "Pop", "Curtain", "Shimmer", "Shift", "Pixel", "Glow reveal" });
            _transPicker.SelectedIndexChanged += idx => { if (!_syncing && TransitionChanged != null) TransitionChanged(idx); };

            _lblWidth = MakeCaption("Lyrics width (px)");
            _autoWidthCheck = new StyledCheck("Auto fit width");
            _autoWidthCheck.CheckedChanged += (s, e) =>
            {
                _widthStepper.Enabled = !_autoWidthCheck.Checked;
                if (!_syncing && WidthChanged != null) WidthChanged(_autoWidthCheck.Checked, _widthStepper.Value);
            };
            _widthStepper = new AeroStepper(60, 1600, 10, 190);
            _widthStepper.ValueChanged += v => { if (!_syncing && WidthChanged != null) WidthChanged(_autoWidthCheck.Checked, v); };

            _lblSpace = MakeCaption("Spacing & popup gap (px)");
            _lblSpaceCap = MakeCaption("Spacing");
            _lblGapCap = MakeCaption("Popup");
            _spacingStepper = new AeroStepper(0, 300, 2, 8);
            _spacingStepper.ValueChanged += v => { if (!_syncing && SectionGapChanged != null) SectionGapChanged(v); };
            _gapStepper = new AeroStepper(0, 500, 2, 8);
            _gapStepper.ValueChanged += v => { if (!_syncing && PopupGapChanged != null) PopupGapChanged(v); };

            // Source sub-page: clean 2x5 bubbly source tiles + View lyrics button (NO AI)
            _lblSrc = MakeCaption("Lyrics source");
            for (int i = 0; i < LyricsLookup.SourceNames.Length; i++)
            {
                int idx = i;
                var tile = new SourceTile(LyricsLookup.SourceNames[i]);
                tile.Click += (s, e) =>
                {
                    if (_syncing) return;
                    if (SourceChanged != null) SourceChanged(idx);
                };
                _sourceTiles[i] = tile;
                Controls.Add(tile);
            }
            _viewLyricsBtn = new AeroButton("View lyrics", Color.FromArgb(44, 108, 92), Color.FromArgb(24, 62, 54), Color.FromArgb(124, 232, 178));
            _viewLyricsBtn.Click += (s, e) => { Hide(); if (LyricsActionClicked != null) LyricsActionClicked(); };

            // Settings sub-page: clean, focused Liquid Glass controls
            _resetStatsBtn = new AeroButton("Reset Session Stats", Color.FromArgb(46, 86, 126), Color.FromArgb(20, 42, 68), Color.FromArgb(128, 224, 248));
            _resetStatsBtn.Click += (s, e) => { if (ResetStatsClicked != null) ResetStatsClicked(); };

            _taskMgrBtn = new AeroButton("Open Task Manager", Color.FromArgb(58, 66, 120), Color.FromArgb(28, 34, 68), Color.FromArgb(164, 186, 252));
            _taskMgrBtn.Click += (s, e) => { Hide(); if (OpenTaskManagerClicked != null) OpenTaskManagerClicked(); };

            _checkUpdateBtn = new AeroButton("Check for updates", Color.FromArgb(46, 102, 146), Color.FromArgb(22, 54, 88), Color.FromArgb(136, 212, 255));
            _checkUpdateBtn.Click += (s, e) =>
            {
                bool hasUpd = _state != null && !string.IsNullOrEmpty(_state.UpdateVersion);
                Hide();
                if (hasUpd) { if (UpdateBadgeClicked != null) UpdateBadgeClicked(); }
                else { if (CheckUpdatesClicked != null) CheckUpdatesClicked(); }
            };

            _sendLogsBtn = new AeroButton("Send logs", Color.FromArgb(46, 52, 74), Color.FromArgb(26, 30, 46), Color.FromArgb(148, 162, 210));
            _sendLogsBtn.Click += (s, e) => { Hide(); if (SendLogsClicked != null) SendLogsClicked(); };
            _tips.SetToolTip(_sendLogsBtn, "Copy & save diagnostic logs for the developer");

            _startupCheck = new StyledCheck("Start with Windows");
            _startupCheck.CheckedChanged += (s, e) => { if (!_syncing && StartWithWindowsClicked != null) StartWithWindowsClicked(); };

            _reduceAnimCheck = new StyledCheck("Reduce animations");
            _reduceAnimCheck.CheckedChanged += (s, e) => { if (!_syncing && ReduceAnimationsChanged != null) ReduceAnimationsChanged(_reduceAnimCheck.Checked); };

            _autoUpdateCheck = new StyledCheck("Check for updates automatically");
            _autoUpdateCheck.CheckedChanged += (s, e) => { if (!_syncing && AutoUpdateChanged != null) AutoUpdateChanged(_autoUpdateCheck.Checked); };

            _exitBtn = new AeroButton("Exit LyricsMeter", Color.FromArgb(148, 48, 68), Color.FromArgb(80, 22, 36), Color.FromArgb(248, 132, 152));
            _exitBtn.Click += (s, e) => { Hide(); if (ExitClicked != null) ExitClicked(); };

            Controls.AddRange(new Control[] {
                _modeToggle, _alwaysOnTop, _showInBits, _transport,
                _appearanceCard, _sourceCard, _settingsCard, _footer,
                _backButton, _subTitle,
                _customizeTile, _lblPos, _posLeft, _posRight,
                _lblFonts, _fontLyricsBtn, _fontSpeedBtn, _fontResetBtn,
                _lblTrans, _transPicker,
                _lblWidth, _autoWidthCheck, _widthStepper,
                _lblSpace, _lblSpaceCap, _spacingStepper, _lblGapCap, _gapStepper,
                _lblSrc, _viewLyricsBtn,
                _resetStatsBtn, _taskMgrBtn, _checkUpdateBtn, _sendLogsBtn, _startupCheck, _reduceAnimCheck, _autoUpdateCheck, _exitBtn
            });

            ApplyLayout();
        }

        private static Label MakeCaption(string text)
        {
            return new Label
            {
                Text = text,
                UseMnemonic = false,
                UseCompatibleTextRendering = true,
                ForeColor = MutedInk,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        internal void ApplyState(SettingsState state)
        {
            _state = state ?? new SettingsState();
            _syncing = true;
            try
            {
                if (_state.ShowSpeed && !_state.ShowLyrics) _modeToggle.SetSelectedImmediate(0);
                else if (!_state.ShowSpeed && _state.ShowLyrics) _modeToggle.SetSelectedImmediate(2);
                else _modeToggle.SetSelectedImmediate(1);

                _alwaysOnTop.SetCheckedImmediate(_state.AlwaysOnTop);
                _transport.SetCheckedImmediate(_state.ShowTransport);
                _showInBits.SetCheckedImmediate(_state.UseBits);
                _posLeft.SetCheckedImmediate(_state.AlignLeft);
                _posRight.SetCheckedImmediate(!_state.AlignLeft);

                for (int i = 0; i < _themeTiles.Length; i++)
                    _themeTiles[i].SetSelected(_state.ThemeIndex == i);
                _customizeTile.SetActiveRing(_state.ThemeIndex == 8);

                if (_state.TransitionNames != null) _transPicker.SetItems(_state.TransitionNames);
                _transPicker.SetSelectedIndex(_state.TransitionIndex);

                _autoWidthCheck.SetCheckedImmediate(_state.AutoWidth);
                _widthStepper.SetValue(_state.CustomWidth);
                _widthStepper.Enabled = !_state.AutoWidth;
                _spacingStepper.SetValue(_state.SectionGap);
                _gapStepper.SetValue(_state.PopupGap);

                for (int i = 0; i < _sourceTiles.Length; i++)
                    _sourceTiles[i].SetSelected(_state.LyricsSource == i);

                _viewLyricsBtn.Enabled = _state.HasSong;
                _viewLyricsBtn.Text = string.IsNullOrEmpty(_state.LyricsActionText)
                    ? (_state.HasLyrics ? "View lyrics" : "No song playing")
                    : _state.LyricsActionText;

                _startupCheck.SetCheckedImmediate(_state.StartWithWindows);
                _reduceAnimCheck.SetCheckedImmediate(_state.ReduceAnimations);
                _autoUpdateCheck.SetCheckedImmediate(_state.AutoUpdate);
                _appearanceCard.ReduceAnimations = _state.ReduceAnimations;
                _sourceCard.ReduceAnimations = _state.ReduceAnimations;
                _settingsCard.ReduceAnimations = _state.ReduceAnimations;
                for (int i = 0; i < _themeTiles.Length; i++) _themeTiles[i].ReduceAnimations = _state.ReduceAnimations;
                for (int i = 0; i < _sourceTiles.Length; i++) _sourceTiles[i].ReduceAnimations = _state.ReduceAnimations;

                bool hasUpdate = !string.IsNullOrEmpty(_state.UpdateVersion);
                _checkUpdateBtn.Text = hasUpdate ? "Update to v" + _state.UpdateVersion : "Check for updates";
                _checkUpdateBtn.SetAccent(
                    hasUpdate ? Color.FromArgb(164, 118, 28) : Color.FromArgb(46, 102, 146),
                    hasUpdate ? Color.FromArgb(92, 62, 14) : Color.FromArgb(22, 54, 88),
                    hasUpdate ? Color.FromArgb(255, 224, 118) : Color.FromArgb(136, 212, 255));
                _settingsCard.ShowBadge = hasUpdate;
                _footer.VersionText = _state.VersionText ?? "v0.4";
                _footer.UpdateVersion = hasUpdate ? _state.UpdateVersion : null;
                _footer.Invalidate();
                _tips.SetToolTip(_footer, hasUpdate
                    ? "Update available: v" + _state.UpdateVersion + " — click to update"
                    : "LyricsMeter " + _footer.VersionText + " — click to check for updates");
            }
            finally { _syncing = false; }
        }

        private Rectangle _lastAnchor = Rectangle.Empty;
        private int _lastGap = 8;

        internal void Open(Form owner, Rectangle anchor, int gap)
        {
            _lastAnchor = anchor;
            _lastGap = gap;
            _page = Page.Home;
            ApplyLayout();
            PositionToAnchor(anchor, gap, false);
            if (owner != null && owner != this && Owner != owner) Owner = owner;
            if (!Visible) Show();
            Activate();
        }

        private void PositionToAnchor(Rectangle anchor, int gap, bool keepBottom)
        {
            var wa = Screen.FromRectangle(anchor).WorkingArea;
            int x = keepBottom ? Left : anchor.Left;
            int y = keepBottom ? (Bottom - Height) : (anchor.Top - Height - gap);
            if (y < wa.Top + 6)
            {
                if (!keepBottom && anchor.Bottom + gap + Height <= wa.Bottom) y = anchor.Bottom + gap;
                else y = wa.Top + 6;
            }
            if (y + Height > wa.Bottom - 4) y = wa.Bottom - Height - 4;
            x = Math.Max(wa.Left + 4, Math.Min(x, wa.Right - Width - 4));
            Location = new Point(x, Math.Max(wa.Top + 4, y));
        }

        private void ShowPage(Page page)
        {
            _transPicker.CloseMenu();
            int oldBottom = Bottom;
            _page = page;
            ApplyLayout();
            if (Visible)
            {
                var wa = Screen.FromControl(this).WorkingArea;
                int y = oldBottom - Height;
                if (y + Height > wa.Bottom - 4) y = wa.Bottom - Height - 4;
                if (y < wa.Top + 4) y = wa.Top + 4;
                int x = Math.Max(wa.Left + 4, Math.Min(Left, wa.Right - Width - 4));
                Location = new Point(x, y);
            }
            else if (!_lastAnchor.IsEmpty)
            {
                PositionToAnchor(_lastAnchor, _lastGap, false);
            }
        }

        private void ApplyLayout()
        {
            _scale = this.DeviceScale();
            int cardW = S(344);
            int cardH = _page == Page.Home ? S(434)
                : _page == Page.Appearance ? S(576)
                : _page == Page.Source ? S(404)
                : S(422);
            int padX = S(18);
            int innerW = cardW - padX * 2;
            int rightEdge = cardW - padX;

            ClientSize = new Size(cardW, cardH);
            var oldRegion = Region;
            using (var shape = LiquidGlass.RoundedRect(new RectangleF(0, 0, cardW, cardH), S(20)))
                Region = new Region(shape);
            if (oldRegion != null) oldRegion.Dispose();

            bool isHome = (_page == Page.Home);
            bool isApp = (_page == Page.Appearance);
            bool isSrc = (_page == Page.Source);
            bool isSet = (_page == Page.Settings);

            _modeToggle.Visible = isHome;
            _alwaysOnTop.Visible = _transport.Visible = isHome;
            _showInBits.Visible = isHome;
            _appearanceCard.Visible = isHome;
            _sourceCard.Visible = isHome;
            _settingsCard.Visible = isHome;
            _footer.Visible = isHome;

            _backButton.Visible = !isHome;
            _subTitle.Visible = !isHome;

            foreach (var t in _themeTiles) t.Visible = isApp;
            _customizeTile.Visible = isApp;
            _lblPos.Visible = isApp; _posLeft.Visible = isApp; _posRight.Visible = isApp;
            _lblFonts.Visible = isApp; _fontLyricsBtn.Visible = isApp; _fontSpeedBtn.Visible = isApp; _fontResetBtn.Visible = isApp;
            _lblTrans.Visible = isApp; _transPicker.Visible = isApp;
            _lblWidth.Visible = isApp; _autoWidthCheck.Visible = isApp; _widthStepper.Visible = isApp;
            _lblSpace.Visible = isApp; _lblSpaceCap.Visible = isApp; _spacingStepper.Visible = isApp; _lblGapCap.Visible = isApp; _gapStepper.Visible = isApp;

            foreach (var s in _sourceTiles) s.Visible = isSrc;
            _lblSrc.Visible = isSrc;
            _viewLyricsBtn.Visible = isSrc;

            _resetStatsBtn.Visible = isSet;
            _taskMgrBtn.Visible = isSet;
            _checkUpdateBtn.Visible = isSet;
            _sendLogsBtn.Visible = isSet;
            _startupCheck.Visible = isSet;
            _reduceAnimCheck.Visible = isSet;
            _autoUpdateCheck.Visible = isSet;
            _exitBtn.Visible = isSet;

            var capFont = ThemePalette.MakeFont(ThemePalette.UiFamily, S(11.5f), false);
            var btnFont = ThemePalette.MakeFont(ThemePalette.UiFamily, S(12.25f), true);

            if (isHome)
            {
                _modeToggle.Bounds = new Rectangle(padX, S(16), innerW, S(42));
                _modeToggle.SetScale(_scale);

                // Clean stacked pill toggle rows inside the translucent tray
                int rowY = S(70);
                int rowH = S(34);
                int rowPad = S(10);
                _alwaysOnTop.Bounds = new Rectangle(padX + rowPad, rowY, innerW - rowPad * 2, rowH);
                _showInBits.Bounds = new Rectangle(padX + rowPad, rowY + rowH, innerW - rowPad * 2, rowH);
                _transport.Bounds = new Rectangle(padX + rowPad, rowY + rowH * 2, innerW - rowPad * 2, rowH);
                _alwaysOnTop.SetScale(_scale);
                _showInBits.SetScale(_scale);
                _transport.SetScale(_scale);

                int bannerY = S(186);
                int bannerH = S(54);
                int bannerGap = S(11);
                _appearanceCard.Bounds = new Rectangle(padX, bannerY, innerW, bannerH);
                _sourceCard.Bounds = new Rectangle(padX, bannerY + bannerH + bannerGap, innerW, bannerH);
                _settingsCard.Bounds = new Rectangle(padX, bannerY + (bannerH + bannerGap) * 2, innerW, bannerH);
                _appearanceCard.SetScale(_scale);
                _sourceCard.SetScale(_scale);
                _settingsCard.SetScale(_scale);

                _footer.Bounds = new Rectangle(padX, cardH - S(48), innerW, S(36));
                _footer.SetScale(_scale);
            }
            else
            {
                _backButton.SetScale(_scale);
                _backButton.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(11.5f), true);
                _backButton.Bounds = new Rectangle(padX, S(16), S(80), S(32));
                int logsW = isSet ? S(82) : 0;
                _subTitle.Bounds = new Rectangle(padX + S(92), S(16), innerW - S(92) - (isSet ? logsW + S(8) : 0), S(32));
                _subTitle.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(17.5f), true);
                _subTitle.Text = _page.ToString();
                if (isSet)
                {
                    _sendLogsBtn.SetScale(_scale);
                    _sendLogsBtn.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(10.5f), true);
                    _sendLogsBtn.Bounds = new Rectangle(rightEdge - logsW, S(18), logsW, S(28));
                }

                int y = S(58);

                if (isApp)
                {
                    // Tray 1: 3x3 Theme Preset Grid (matching Home's clean translucent tray style)
                    int tPad = S(8);
                    int gap = S(7);
                    int gridW = innerW - tPad * 2;
                    int tileW = (gridW - gap * 2) / 3;
                    int tileH = S(46);
                    int gridY = y + S(10);
                    for (int i = 0; i < 8; i++)
                    {
                        int col = i % 3, row = i / 3;
                        int x = padX + tPad + col * (tileW + gap);
                        int w = (col == 2) ? (rightEdge - tPad - x) : tileW;
                        _themeTiles[i].SetScale(_scale);
                        _themeTiles[i].Bounds = new Rectangle(x, gridY + row * (tileH + gap), w, tileH);
                    }
                    int custX = padX + tPad + 2 * (tileW + gap);
                    _customizeTile.SetScale(_scale);
                    _customizeTile.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(12f), true);
                    _customizeTile.Bounds = new Rectangle(custX, gridY + 2 * (tileH + gap), rightEdge - tPad - custX, tileH);

                    // Tray 2: Taskbar position & Text appearance
                    int tray2Y = gridY + tileH * 3 + gap * 2 + S(20);
                    int inX = padX + S(12);
                    int inW = innerW - S(24);
                    int inR = rightEdge - S(12);
                    int colW = (inW - S(12)) / 2;
                    _lblPos.Font = capFont; _lblPos.Bounds = new Rectangle(inX, tray2Y + S(8), inW, S(16));
                    _posLeft.SetScale(_scale); _posRight.SetScale(_scale);
                    _posLeft.Bounds = new Rectangle(inX, tray2Y + S(26), colW, S(28));
                    _posRight.Bounds = new Rectangle(inR - colW, tray2Y + S(26), colW, S(28));

                    _lblFonts.Font = capFont; _lblFonts.Bounds = new Rectangle(inX, tray2Y + S(62), inW, S(16));
                    int fw = (inW - S(14)) / 3;
                    foreach (var fb in new[] { _fontLyricsBtn, _fontSpeedBtn, _fontResetBtn }) { fb.SetScale(_scale); fb.Font = btnFont; }
                    _fontLyricsBtn.Bounds = new Rectangle(inX, tray2Y + S(82), fw, S(30));
                    _fontSpeedBtn.Bounds = new Rectangle(inX + fw + S(7), tray2Y + S(82), fw, S(30));
                    _fontResetBtn.Bounds = new Rectangle(inX + (fw + S(7)) * 2, tray2Y + S(82), inR - (inX + (fw + S(7)) * 2), S(30));

                    // Tray 3: Transition, Width & Spacing
                    int tray3Y = tray2Y + S(132);
                    _lblTrans.Font = capFont; _lblTrans.Bounds = new Rectangle(inX, tray3Y + S(8), inW, S(16));
                    _transPicker.SetScale(_scale);
                    _transPicker.Bounds = new Rectangle(inX, tray3Y + S(28), inW, S(32));

                    _lblWidth.Font = capFont; _lblWidth.Bounds = new Rectangle(inX, tray3Y + S(68), inW, S(16));
                    _autoWidthCheck.SetScale(_scale);
                    _autoWidthCheck.Bounds = new Rectangle(inX, tray3Y + S(88), inW - S(116), S(30));
                    _widthStepper.SetScale(_scale);
                    _widthStepper.Bounds = new Rectangle(inR - S(108), tray3Y + S(88), S(108), S(30));

                    _lblSpace.Font = capFont; _lblSpace.Bounds = new Rectangle(inX, tray3Y + S(126), inW, S(16));
                    var smallCap = ThemePalette.MakeFont(ThemePalette.UiFamily, S(10.5f), false);
                    _lblSpaceCap.Font = smallCap;
                    _lblSpaceCap.Bounds = new Rectangle(inX, tray3Y + S(146), S(56), S(28));
                    _spacingStepper.SetScale(_scale);
                    _spacingStepper.Bounds = new Rectangle(inX + S(56), tray3Y + S(146), S(78), S(28));
                    _lblGapCap.Font = smallCap;
                    _lblGapCap.Bounds = new Rectangle(inR - S(124), tray3Y + S(146), S(46), S(28));
                    _gapStepper.SetScale(_scale);
                    _gapStepper.Bounds = new Rectangle(inR - S(78), tray3Y + S(146), S(78), S(28));
                }
                else if (isSrc)
                {
                    _lblSrc.Font = capFont; _lblSrc.Bounds = new Rectangle(padX, y, innerW, S(18)); y += S(22);
                    int gap = S(9);
                    int tileW = (innerW - gap) / 2;
                    int tileH = S(42);
                    for (int i = 0; i < _sourceTiles.Length; i++)
                    {
                        int col = i % 2, row = i / 2;
                        int x = padX + col * (tileW + gap);
                        int w = (col == 1) ? (rightEdge - x) : tileW;
                        _sourceTiles[i].SetScale(_scale);
                        _sourceTiles[i].Bounds = new Rectangle(x, y + row * (tileH + gap), w, tileH);
                    }
                    int rows = (_sourceTiles.Length + 1) / 2;
                    y += rows * tileH + (rows - 1) * gap + S(16);
                    _viewLyricsBtn.SetScale(_scale);
                    _viewLyricsBtn.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(13f), true);
                    _viewLyricsBtn.Bounds = new Rectangle(padX, y, innerW, S(40));
                }
                else if (isSet)
                {
                    foreach (var b in new[] { _resetStatsBtn, _taskMgrBtn, _checkUpdateBtn, _exitBtn })
                    {
                        b.SetScale(_scale);
                        b.Font = ThemePalette.MakeFont(ThemePalette.UiFamily, S(13f), true);
                    }
                    _resetStatsBtn.Bounds = new Rectangle(padX, y, innerW, S(42)); y += S(52);
                    _taskMgrBtn.Bounds = new Rectangle(padX, y, innerW, S(42)); y += S(52);
                    _checkUpdateBtn.Bounds = new Rectangle(padX, y, innerW, S(42)); y += S(56);
                    _startupCheck.SetScale(_scale);
                    _startupCheck.Bounds = new Rectangle(padX + S(10), y, innerW - S(20), S(34)); y += S(36);
                    _reduceAnimCheck.SetScale(_scale);
                    _reduceAnimCheck.Bounds = new Rectangle(padX + S(10), y, innerW - S(20), S(34)); y += S(36);
                    _autoUpdateCheck.SetScale(_scale);
                    _autoUpdateCheck.Bounds = new Rectangle(padX + S(10), y, innerW - S(20), S(34)); y += S(48);
                    _exitBtn.Bounds = new Rectangle(padX, y, innerW, S(42));
                }
            }

            Invalidate();
        }

        private int S(float px) { return (int)Math.Round(px * _scale); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var full = new RectangleF(0, 0, Width, Height);

            using (var bg = new LinearGradientBrush(full, CardBgTop, CardBgBot, 130f))
                g.FillRectangle(bg, full);

            // Atmospheric twilight landscape artwork anchored at the bottom so mountains & fireflies frame every page
            if (_bgArt != null)
            {
                float imgScale = Math.Max((float)Width / _bgArt.Width, (float)Height / _bgArt.Height);
                float drawW = _bgArt.Width * imgScale;
                float drawH = _bgArt.Height * imgScale;
                float drawX = (Width - drawW) * 0.5f;
                float drawY = Height - drawH;
                var prevInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_bgArt, drawX, drawY, drawW, drawH);
                g.InterpolationMode = prevInterp;

                using (var veil = new SolidBrush(Color.FromArgb(54, 10, 10, 22)))
                    g.FillRectangle(veil, full);
            }

            // Soft ambient twilight aura harmonizing with every page
            using (var topGlow = new GraphicsPath())
            {
                float d = Width * 1.2f;
                topGlow.AddEllipse(Width * 0.18f, -d * 0.56f, d, d);
                using (var pgb = new PathGradientBrush(topGlow))
                {
                    Color c = _page == Page.Source ? Color.FromArgb(36, 62, 188, 138)
                        : _page == Page.Settings ? Color.FromArgb(36, 58, 176, 224)
                        : Color.FromArgb(40, 152, 98, 232);
                    pgb.CenterColor = c;
                    pgb.SurroundColors = new[] { Color.Transparent };
                    g.FillPath(pgb, topGlow);
                }
            }

            if (_page == Page.Home)
            {
                // Soft translucent tray unifying the 3 toggle rows
                var tray = new RectangleF(S(18), S(70), Width - S(36), S(102));
                using (var tp = LiquidGlass.RoundedRect(tray, S(14)))
                using (var tf = new SolidBrush(Color.FromArgb(72, 16, 14, 30)))
                using (var tr = new Pen(Color.FromArgb(52, 224, 214, 255), Math.Max(1f, _scale)))
                {
                    g.FillPath(tf, tp);
                    g.DrawPath(tr, tp);
                }
                using (var sep = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
                {
                    g.DrawLine(sep, S(28), S(104), Width - S(28), S(104));
                    g.DrawLine(sep, S(28), S(138), Width - S(28), S(138));
                    // Subtle divider above footer
                    g.DrawLine(sep, S(18), Height - S(55), Width - S(18), Height - S(55));
                }
            }
            else if (_page == Page.Appearance)
            {
                int gap = S(7), tileH = S(46);
                int tray1H = S(10) + tileH * 3 + gap * 2 + S(10);
                var tray1 = new RectangleF(S(18), S(58), Width - S(36), tray1H);
                int tray2Y = S(58) + tray1H + S(10);
                var tray2 = new RectangleF(S(18), tray2Y, Width - S(36), S(122));
                int tray3Y = tray2Y + S(122) + S(10);
                var tray3 = new RectangleF(S(18), tray3Y, Width - S(36), S(184));
                using (var tf = new SolidBrush(Color.FromArgb(74, 16, 14, 30)))
                using (var tr = new Pen(Color.FromArgb(52, 224, 214, 255), Math.Max(1f, _scale)))
                {
                    foreach (var r in new[] { tray1, tray2, tray3 })
                    {
                        using (var tp = LiquidGlass.RoundedRect(r, S(14)))
                        {
                            g.FillPath(tf, tp);
                            g.DrawPath(tr, tp);
                        }
                    }
                }
                using (var sep = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
                {
                    g.DrawLine(sep, S(30), tray2Y + S(58), Width - S(30), tray2Y + S(58));
                    g.DrawLine(sep, S(30), tray3Y + S(64), Width - S(30), tray3Y + S(64));
                    g.DrawLine(sep, S(30), tray3Y + S(122), Width - S(30), tray3Y + S(122));
                }
            }
            else if (_page == Page.Settings)
            {
                var tray = new RectangleF(S(18), S(214), Width - S(36), S(110));
                using (var tp = LiquidGlass.RoundedRect(tray, S(14)))
                using (var tf = new SolidBrush(Color.FromArgb(72, 16, 14, 30)))
                using (var tr = new Pen(Color.FromArgb(52, 224, 214, 255), Math.Max(1f, _scale)))
                { g.FillPath(tf, tp); g.DrawPath(tr, tp); }
                using (var sep = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
                {
                    g.DrawLine(sep, S(28), S(251), Width - S(28), S(251));
                    g.DrawLine(sep, S(28), S(287), Width - S(28), S(287));
                }
            }

            // Refined hairline glass rim instead of heavy neon border
            float stroke = Math.Max(1f, 1.25f * _scale);
            var rect = new RectangleF(stroke / 2f + 0.5f, stroke / 2f + 0.5f, Width - stroke - 1f, Height - stroke - 1f);
            float rad = Math.Max(4f, 20f * _scale - stroke / 2f);
            using (var path = LiquidGlass.RoundedRect(rect, rad))
            using (var rimBrush = new LinearGradientBrush(rect, Color.White, FrameBorderBot, 132f))
            {
                ColorBlend rb = new ColorBlend(4);
                rb.Colors = new[] {
                    Color.FromArgb(148, 238, 232, 255),
                    Color.FromArgb(72, 198, 214, 255),
                    Color.FromArgb(62, 196, 164, 248),
                    Color.FromArgb(88, 164, 152, 210)
                };
                rb.Positions = new[] { 0f, 0.34f, 0.68f, 1f };
                rimBrush.InterpolationColors = rb;
                using (var border = new Pen(rimBrush, stroke))
                    g.DrawPath(border, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
                if (_logoBitmap != null) _logoBitmap.Dispose();
                if (_appearanceArt != null) _appearanceArt.Dispose();
                if (_sourceArt != null) _sourceArt.Dispose();
                if (_settingsArt != null) _settingsArt.Dispose();
                if (_knitArt != null) _knitArt.Dispose();
                if (_bgArt != null) _bgArt.Dispose();
            }
            base.Dispose(disposing);
        }

        // Intentional asymmetric capsule bar matching user mockup:
        // Speed = rounded left cap, Both = crisp sharp rectangle, Lyrics = rounded right cap.
        private sealed class ModeToggle : Control
        {
            private static readonly string[] Labels = { "Speed", "Both", "Lyrics" };
            private int _selected = 1;
            private int _hover = -1;
            private float _scale = 1f;
            internal event Action<int> SelectionChanged;

            internal ModeToggle()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
            }

            internal void SetSelectedImmediate(int value)
            {
                int clamped = Math.Max(0, Math.Min(2, value));
                if (_selected != clamped) { _selected = clamped; Invalidate(); }
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }

            private void SegmentRects(out RectangleF r0, out RectangleF r1, out RectangleF r2)
            {
                float gap = 2.5f * _scale;
                float total = Width - 2f - gap * 2f;
                float midW = total * 0.36f;
                float sideW = (total - midW) / 2f;
                float h = Height - 2f;
                r0 = new RectangleF(1f, 1f, sideW, h);
                r1 = new RectangleF(r0.Right + gap, 1f, midW, h);
                r2 = new RectangleF(r1.Right + gap, 1f, Width - 1f - (r1.Right + gap), h);
            }

            private static GraphicsPath LeftCap(RectangleF r)
            {
                float rad = Math.Min(r.Width * 0.6f, r.Height / 2f);
                float d = rad * 2f;
                var p = new GraphicsPath();
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddLine(r.X + rad, r.Y, r.Right, r.Y);
                p.AddLine(r.Right, r.Y, r.Right, r.Bottom);
                p.AddLine(r.Right, r.Bottom, r.X + rad, r.Bottom);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }

            private static GraphicsPath RightCap(RectangleF r)
            {
                float rad = Math.Min(r.Width * 0.6f, r.Height / 2f);
                float d = rad * 2f;
                var p = new GraphicsPath();
                p.AddLine(r.X, r.Y, r.Right - rad, r.Y);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddLine(r.Right - rad, r.Bottom, r.X, r.Bottom);
                p.CloseFigure();
                return p;
            }

            private int HitSegment(int x)
            {
                RectangleF r0, r1, r2;
                SegmentRects(out r0, out r1, out r2);
                if (x <= r0.Right) return 0;
                if (x >= r2.Left) return 2;
                return 1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int h = HitSegment(e.X);
                if (h != _hover) { _hover = h; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (_hover != -1) { _hover = -1; Invalidate(); }
                base.OnMouseLeave(e);
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                int index = HitSegment(e.X);
                _selected = index;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(index);
                base.OnMouseClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // Unified rounded-pill glass track with a smooth pill active segment
                var track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                float trackRad = track.Height * 0.5f;
                using (var tp = LiquidGlass.RoundedRect(track, trackRad))
                using (var tf = new LinearGradientBrush(track, Color.FromArgb(168, 24, 20, 42), Color.FromArgb(192, 16, 14, 30), 90f))
                using (var tr = new Pen(Color.FromArgb(92, 212, 202, 255), Math.Max(1f, 1.05f * _scale)))
                {
                    g.FillPath(tf, tp);
                    g.DrawPath(tr, tp);
                }

                float pad = 3.2f * _scale;
                float segW = (track.Width - pad * 2f) / 3f;
                float segH = track.Height - pad * 2f;

                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, true))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var r = new RectangleF(track.X + pad + segW * i, track.Y + pad, segW, segH);
                        bool active = (i == _selected);
                        bool hov = (i == _hover);
                        if (active)
                        {
                            using (var ap = LiquidGlass.RoundedRect(r, segH * 0.5f))
                            using (var af = new LinearGradientBrush(r, Color.FromArgb(252, 250, 255), Color.FromArgb(220, 214, 240), 90f))
                            using (var ar = new Pen(Color.FromArgb(215, 255, 255, 255), Math.Max(1f, _scale)))
                            {
                                g.FillPath(af, ap);
                                g.DrawPath(ar, ap);
                            }
                        }
                        else if (hov)
                        {
                            using (var hp = LiquidGlass.RoundedRect(r, segH * 0.5f))
                            using (var hf = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                                g.FillPath(hf, hp);
                        }

                        Color fg = active ? SegActiveText : Color.FromArgb(hov ? 255 : 226, 236, 234, 250);
                        using (var tb = new SolidBrush(fg))
                            g.DrawString(Labels[i], font, tb, r, sf);
                    }
                }
            }
        }

        // Bubbly Aero glossy button with springy hover lift & press squish
        private sealed class AeroButton : Control
        {
            private Color _topColor;
            private Color _botColor;
            private Color _rimColor;
            private bool _hover, _pressed, _activeRing;
            private float _anim, _pressAnim;
            private float _scale = 1f;
            private readonly Timer _timer = new Timer { Interval = 16 };

            internal void SetAccent(Color topColor, Color botColor, Color rimColor)
            {
                if (_topColor == topColor && _botColor == botColor && _rimColor == rimColor) return;
                _topColor = topColor;
                _botColor = botColor;
                _rimColor = rimColor;
                Invalidate();
            }

            internal AeroButton(string text, Color topColor, Color botColor, Color rimColor)
            {
                Text = text;
                _topColor = topColor;
                _botColor = botColor;
                _rimColor = rimColor;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                ForeColor = Color.White;
                Cursor = Cursors.Hand;
                _timer.Tick += (s, e) =>
                {
                    float ht = _hover ? 1f : 0f;
                    float pt = _pressed ? 1f : 0f;
                    _anim += (ht - _anim) * 0.25f;
                    _pressAnim += (pt - _pressAnim) * 0.35f;
                    if (Math.Abs(ht - _anim) < 0.02f && Math.Abs(pt - _pressAnim) < 0.02f)
                    {
                        _anim = ht;
                        _pressAnim = pt;
                        _timer.Stop();
                    }
                    Invalidate();
                };
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            internal void SetActiveRing(bool active) { _activeRing = active; Invalidate(); }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; _timer.Start(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; _timer.Start(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; _timer.Start(); } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; _timer.Start(); base.OnMouseUp(e); }
            protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
            protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

            private static Color Brighten(Color c, int delta)
            {
                return Color.FromArgb(c.A, Math.Max(0, Math.Min(255, c.R + delta)), Math.Max(0, Math.Min(255, c.G + delta)), Math.Max(0, Math.Min(255, c.B + delta)));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float inset = 2f * _scale + _pressAnim * 1.6f * _scale - _anim * 0.6f * _scale;
                float radius = Math.Min(13f * _scale, (Height - inset * 2f) / 2f);
                var rect = new RectangleF(inset, inset + _pressAnim * 0.8f * _scale, Math.Max(4f, Width - inset * 2f), Math.Max(4f, Height - inset * 2f));

                if (!Enabled)
                {
                    using (var p = LiquidGlass.RoundedRect(rect, radius))
                    using (var f = new SolidBrush(Color.FromArgb(26, 24, 36)))
                    using (var b = new Pen(Color.FromArgb(62, 58, 82), 1.2f))
                    { g.FillPath(f, p); g.DrawPath(b, p); }
                    using (var tb = new SolidBrush(Color.FromArgb(118, 114, 138)))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        g.DrawString(Text, Font, tb, rect, sf);
                    return;
                }

                // Soft Aero outer glow on hover or active ring
                if (_anim > 0.05f || _activeRing)
                {
                    var gr = RectangleF.Inflate(rect, 1.5f * _scale, 1.5f * _scale);
                    using (var gp = LiquidGlass.RoundedRect(gr, radius + 1.5f * _scale))
                    using (var pen = new Pen(Color.FromArgb(_activeRing ? 150 : (int)(92 * _anim), _rimColor), (_activeRing ? 2.6f : 2.2f) * _scale))
                        g.DrawPath(pen, gp);
                }

                Color topCol = Brighten(_topColor, (int)(26 * _anim - 16 * _pressAnim));
                Color botCol = Brighten(_botColor, (int)(18 * _anim - 12 * _pressAnim));
                LiquidGlass.DrawGlassBody(g, rect, radius,
                    Color.FromArgb(212, topCol), Color.FromArgb(228, botCol),
                    Brighten(_rimColor, 18), Color.FromArgb(255, 214, 188, 255),
                    false, _activeRing ? 1.1f : (0.86f + 0.24f * _anim), _scale);

                if (_activeRing)
                {
                    using (var p = LiquidGlass.RoundedRect(rect, radius))
                    using (var ring = new Pen(Color.FromArgb(220, 255, 240, 200), 2f * _scale))
                        g.DrawPath(ring, p);
                }

                using (var tb = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(Text, Font, tb, rect, sf);
            }
        }

        // 3x3 Theme Preset Tile with live swatch preview + Aero gloss + bounce
        private sealed class ThemeTile : Control
        {
            private readonly int _presetIndex;
            private readonly Bitmap _knitArt;
            private bool _selected, _hover, _pressed;
            private float _anim, _scale = 1f;
            private readonly Timer _timer = new Timer { Interval = 16 };

            internal ThemeTile(string name, int presetIndex, Bitmap knitArt)
            {
                Text = name;
                _presetIndex = presetIndex;
                _knitArt = knitArt;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                _timer.Tick += (s, e) =>
                {
                    float target = _hover ? 1f : 0f;
                    _anim += (target - _anim) * 0.25f;
                    if (Math.Abs(target - _anim) < 0.02f) { _anim = target; _timer.Stop(); }
                    Invalidate();
                };
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            internal void SetSelected(bool selected) { if (_selected != selected) { _selected = selected; Invalidate(); } }

            internal bool ReduceAnimations;
            private bool _showBadge;
            internal bool ShowBadge { get { return _showBadge; } set { if (_showBadge != value) { _showBadge = value; Invalidate(); } } }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; if (ReduceAnimations) { _anim = 1f; Invalidate(); } else _timer.Start(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; if (ReduceAnimations) { _anim = 0f; Invalidate(); } else _timer.Start(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
            protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                var pal = ThemePalette.For(_presetIndex, false);
                float inset = 2f * _scale + (_pressed ? 1.0f : 0f) * _scale;
                float rad = 11f * _scale;
                var rect = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);

                if (_selected || _anim > 0.05f)
                {
                    var gr = RectangleF.Inflate(rect, 1.4f * _scale, 1.4f * _scale);
                    using (var gp = LiquidGlass.RoundedRect(gr, rad + 1.4f * _scale))
                    using (var pen = new Pen(Color.FromArgb(_selected ? 198 : (int)(92 * _anim), _selected ? Color.FromArgb(248, 238, 214) : pal.Down), (_selected ? 2.2f : 1.6f) * _scale))
                        g.DrawPath(pen, gp);
                }

                using (var path = LiquidGlass.RoundedRect(rect, rad))
                {
                    var saved = g.Save();
                    g.SetClip(path);
                    if (_presetIndex == 7 && _knitArt != null)
                    {
                        g.DrawImage(_knitArt, rect);
                        using (var wash = new SolidBrush(Color.FromArgb(95, 255, 235, 240))) g.FillRectangle(wash, rect);
                    }
                    else if (_presetIndex == 6) // Anime golden-hour Sunset swatch
                    {
                        using (var sky = new LinearGradientBrush(rect, SunsetAnimeCard.SkyTop, SunsetAnimeCard.SkyBot, 90f))
                        {
                            sky.InterpolationColors = new ColorBlend
                            {
                                Positions = new[] { 0f, 0.5f, 1f },
                                Colors = new[] { SunsetAnimeCard.SkyTop, SunsetAnimeCard.SkyMid, SunsetAnimeCard.SkyBot }
                            };
                            g.FillRectangle(sky, rect);
                        }
                        float sd = rect.Height * 0.62f;
                        using (var sun = new SolidBrush(SunsetAnimeCard.SunCore))
                            g.FillEllipse(sun, rect.Right - sd * 0.85f, rect.Y + 6f * _scale, sd, sd);
                    }
                    else
                    {
                        Color top = _presetIndex == 0 ? Color.FromArgb(22, 24, 30) : pal.CardTop;
                        Color bot = _presetIndex == 0 ? Color.FromArgb(10, 12, 16) : pal.CardBottom;
                        using (var fill = new LinearGradientBrush(rect, top, bot, 125f))
                            g.FillRectangle(fill, rect);

                        using (var orb = new GraphicsPath())
                        {
                            float d = rect.Height * 1.4f;
                            orb.AddEllipse(rect.Right - d * 0.72f, rect.Y - d * 0.3f, d, d);
                            using (var pgb = new PathGradientBrush(orb))
                            {
                                pgb.CenterColor = Color.FromArgb(_presetIndex == 0 ? 70 : 125, pal.Down);
                                pgb.SurroundColors = new[] { Color.Transparent };
                                g.FillPath(pgb, orb);
                            }
                        }

                        if (_presetIndex == 2) // Glyph mini radio dial strip
                        {
                            var dial = new RectangleF(rect.X, rect.Bottom - 19f * _scale, rect.Width, 19f * _scale);
                            using (var db = new SolidBrush(Color.FromArgb(228, 22, 24, 28))) g.FillRectangle(db, dial);
                            using (var nd = new SolidBrush(RadioGlyphCard.NeedleBright)) g.FillRectangle(nd, dial.X + dial.Width * 0.62f, dial.Y + 2f, 2.2f * _scale, dial.Height - 4f);
                        }
                        else if (_presetIndex == 4) // Aurora mini vinyl disc
                        {
                            float vd = rect.Height * 0.58f;
                            using (var vb = new SolidBrush(Color.FromArgb(220, 102, 51, 153))) g.FillEllipse(vb, rect.Right - vd * 0.78f, rect.Y + 5f * _scale, vd, vd);
                            using (var vh = new SolidBrush(Color.White)) g.FillEllipse(vh, rect.Right - vd * 0.42f, rect.Y + 5f * _scale + vd * 0.34f, vd * 0.28f, vd * 0.28f);
                        }
                        else if (_presetIndex == 5) // Cyber acid-violet diagonal stripe
                        {
                            using (var cp = new Pen(Color.FromArgb(145, CyberDiscCard.NeonViolet), 6f * _scale))
                                g.DrawLine(cp, rect.Right - 22f * _scale, rect.Y - 4f, rect.Right - 6f * _scale, rect.Bottom + 4f);
                        }
                    }

                    // Glossy Aero top shine
                    var dome = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height * 0.42f);
                    using (var gloss = new LinearGradientBrush(dome, Color.FromArgb(_presetIndex == 2 || _presetIndex == 3 || _presetIndex == 4 || _presetIndex == 7 ? 95 : 54, Color.White), Color.Transparent, 90f))
                        g.FillRectangle(gloss, dome);

                    g.Restore(saved);

                    using (var rim = new Pen(_selected ? Color.White : Color.FromArgb(170, pal.Down), Math.Max(1.2f, (_selected ? 1.9f : 1.15f) * _scale)))
                        g.DrawPath(rim, path);
                }

                // Accent swatch dots top-left
                using (var d1 = new SolidBrush(pal.Down))
                using (var d2 = new SolidBrush(pal.Up))
                {
                    g.FillEllipse(d1, rect.X + 7f * _scale, rect.Y + 7f * _scale, 6f * _scale, 6f * _scale);
                    g.FillEllipse(d2, rect.X + 15f * _scale, rect.Y + 7f * _scale, 6f * _scale, 6f * _scale);
                }

                Color labelCol = (_presetIndex == 2 || _presetIndex == 3 || _presetIndex == 4 || _presetIndex == 7) ? Color.FromArgb(24, 20, 32) : Color.White;
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 10.6f * _scale, true))
                using (var tb = new SolidBrush(labelCol))
                using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    if (_presetIndex == 2)
                        g.DrawString(Text, font, Brushes.White, new RectangleF(rect.X + 8f * _scale, rect.Y, rect.Width - 12f * _scale, rect.Height - 4f * _scale), sf);
                    else
                        g.DrawString(Text, font, tb, new RectangleF(rect.X + 7f * _scale, rect.Y, rect.Width - 10f * _scale, rect.Height - 5f * _scale), sf);
                }
            }
        }

        // Clean bubbly 2-column Source selection tile
        private sealed class SourceTile : Control
        {
            private bool _selected, _hover, _pressed;
            private float _anim, _scale = 1f;
            private readonly Timer _timer = new Timer { Interval = 16 };

            internal SourceTile(string name)
            {
                Text = name;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                _timer.Tick += (s, e) =>
                {
                    float target = _hover ? 1f : 0f;
                    _anim += (target - _anim) * 0.25f;
                    if (Math.Abs(target - _anim) < 0.02f) { _anim = target; _timer.Stop(); }
                    Invalidate();
                };
            }

            internal bool ReduceAnimations;
            private bool _showBadge;
            internal bool ShowBadge { get { return _showBadge; } set { if (_showBadge != value) { _showBadge = value; Invalidate(); } } }
            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            internal void SetSelected(bool selected) { if (_selected != selected) { _selected = selected; Invalidate(); } }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; if (ReduceAnimations) { _anim = 1f; Invalidate(); } else _timer.Start(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; if (ReduceAnimations) { _anim = 0f; Invalidate(); } else _timer.Start(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
            protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float inset = 1.5f * _scale + (_pressed ? 1.2f : 0f) * _scale;
                var rect = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);
                float rad = Math.Min(12f * _scale, rect.Height / 2f);

                Color top = _selected ? Color.FromArgb(218, 42, 114, 94) : Color.FromArgb((int)(168 + 26 * _anim), (int)(32 + 20 * _anim), (int)(40 + 22 * _anim), (int)(54 + 22 * _anim));
                Color bot = _selected ? Color.FromArgb(232, 20, 62, 52) : Color.FromArgb(204, 18, 22, 34);
                LiquidGlass.DrawGlassBody(g, rect, rad, top, bot,
                    _selected ? Color.FromArgb(134, 246, 192) : Color.FromArgb(148, 178, 232),
                    _selected ? Color.FromArgb(110, 226, 200) : Color.FromArgb(174, 148, 224),
                    false, _selected ? 1.08f : (0.68f + 0.25f * _anim), _scale);

                float dotD = 8f * _scale;
                float dotX = rect.X + 12f * _scale;
                float dotY = rect.Y + (rect.Height - dotD) / 2f;
                using (var db = new SolidBrush(_selected ? Color.FromArgb(144, 250, 200) : Color.FromArgb(108, 128, 152)))
                    g.FillEllipse(db, dotX, dotY, dotD, dotD);

                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, _selected))
                using (var tb = new SolidBrush(Color.White))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(Text, font, tb, new RectangleF(dotX + dotD + 9f * _scale, rect.Y, rect.Width - (dotX + dotD + 14f * _scale), rect.Height), sf);
            }
        }

        // Custom Liquid Glass dropdown popup replacing flat native slate ToolStripDropDown
        private sealed class PickerPopup : Form
        {
            private readonly string[] _items;
            private readonly int _selected;
            private readonly float _scale;
            private int _hover = -1;
            internal event Action<int> ItemPicked;

            internal PickerPopup(string[] items, int selected, int width, float scale)
            {
                _items = items;
                _selected = selected;
                _scale = scale;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                TopMost = true;
                DoubleBuffered = true;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                BackColor = Color.FromArgb(16, 14, 28);
                int pad = (int)Math.Round(6 * scale);
                int rowH = (int)Math.Round(29 * scale);
                int h = pad * 2 + items.Length * rowH;
                ClientSize = new Size(width, h);
                using (var p = LiquidGlass.RoundedRect(new RectangleF(0, 0, width, h), 14f * scale))
                    Region = new Region(p);
                Deactivate += (s, e) => Close();
            }

            private int HitRow(int y)
            {
                int pad = (int)Math.Round(6 * _scale);
                int rowH = (int)Math.Round(29 * _scale);
                int idx = (y - pad) / rowH;
                return (idx >= 0 && idx < _items.Length) ? idx : -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int r = HitRow(e.Y);
                if (r != _hover) { _hover = r; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (_hover != -1) { _hover = -1; Invalidate(); }
                base.OnMouseLeave(e);
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                int idx = HitRow(e.Y);
                if (idx >= 0)
                {
                    var cb = ItemPicked;
                    Close();
                    if (cb != null) cb(idx);
                }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var full = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                LiquidGlass.DrawGlassBody(g, full, 14f * _scale,
                    Color.FromArgb(245, 24, 21, 40), Color.FromArgb(250, 14, 13, 24),
                    Color.FromArgb(164, 198, 255), Color.FromArgb(182, 138, 248),
                    false, 0.96f, _scale);

                int pad = (int)Math.Round(6 * _scale);
                int rowH = (int)Math.Round(29 * _scale);
                for (int i = 0; i < _items.Length; i++)
                {
                    var row = new RectangleF(pad, pad + i * rowH, Width - pad * 2, rowH);
                    bool sel = (i == _selected);
                    bool hov = (i == _hover);
                    if (sel || hov)
                    {
                        var pill = RectangleF.Inflate(row, -1f * _scale, -1.5f * _scale);
                        LiquidGlass.DrawGlassBody(g, pill, 9f * _scale,
                            sel ? Color.FromArgb(190, 96, 72, 168) : Color.FromArgb(118, 66, 56, 114),
                            sel ? Color.FromArgb(204, 54, 42, 108) : Color.FromArgb(118, 38, 32, 72),
                            Color.FromArgb(170, 224, 255), Color.FromArgb(198, 152, 252),
                            false, sel ? 0.92f : 0.62f, _scale);
                    }
                    if (sel)
                    {
                        float d = 6f * _scale;
                        using (var dot = new SolidBrush(Color.FromArgb(248, 238, 214)))
                            g.FillEllipse(dot, row.X + 10f * _scale, row.Y + (row.Height - d) / 2f, d, d);
                    }
                    using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, sel))
                    using (var tb = new SolidBrush(sel ? Color.White : Color.FromArgb(228, 226, 242)))
                    using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(_items[i], font, tb, new RectangleF(row.X + (sel ? 22f : 12f) * _scale, row.Y, row.Width - 28f * _scale, row.Height), sf);
                }
            }
        }

        // Custom Liquid Glass pill dropdown replacing ugly native white ComboBox
        private sealed class AeroPicker : Control
        {
            private string[] _items = new string[0];
            private int _selected;
            private bool _hover;
            private float _scale = 1f;
            private PickerPopup _popup;
            internal event Action<int> SelectedIndexChanged;

            internal bool HasOpenMenu { get { return _popup != null && !_popup.IsDisposed && _popup.Visible; } }

            internal AeroPicker(string[] items)
            {
                _items = items ?? new string[0];
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            internal void SetItems(string[] items) { _items = items ?? new string[0]; Invalidate(); }
            internal void SetSelectedIndex(int idx)
            {
                if (_items.Length == 0) return;
                _selected = Math.Max(0, Math.Min(_items.Length - 1, idx));
                Invalidate();
            }

            internal bool ContainsOpenMenu(Point screenPoint)
            {
                return HasOpenMenu && _popup.Bounds.Contains(screenPoint);
            }

            internal void CloseMenu()
            {
                if (HasOpenMenu) _popup.Close();
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || _items.Length == 0) return;
                if (HasOpenMenu) { _popup.Close(); return; }
                _popup = new PickerPopup(_items, _selected, Width, _scale);
                _popup.ItemPicked += idx =>
                {
                    _selected = idx;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(idx);
                };
                Point screen = PointToScreen(new Point(0, Height + (int)Math.Round(4 * _scale)));
                var wa = Screen.FromPoint(screen).WorkingArea;
                if (screen.Y + _popup.Height > wa.Bottom - 6)
                    screen.Y = PointToScreen(Point.Empty).Y - _popup.Height - (int)Math.Round(4 * _scale);
                screen.X = Math.Max(wa.Left + 4, Math.Min(screen.X, wa.Right - _popup.Width - 4));
                screen.Y = Math.Max(wa.Top + 4, screen.Y);
                _popup.Location = screen;
                var host = FindForm();
                if (host != null) _popup.Owner = host;
                _popup.Show();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
                float rad = Math.Min(11f * _scale, rect.Height / 2f);
                Color top = _hover ? Color.FromArgb(206, 62, 52, 102) : Color.FromArgb(182, 36, 31, 60);
                Color bot = _hover ? Color.FromArgb(224, 34, 28, 60) : Color.FromArgb(212, 20, 18, 36);
                LiquidGlass.DrawGlassBody(g, rect, rad, top, bot,
                    Color.FromArgb(174, 224, 255), Color.FromArgb(198, 152, 252),
                    false, _hover ? 0.96f : 0.78f, _scale);

                string label = (_selected >= 0 && _selected < _items.Length) ? _items[_selected] : "";
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, true))
                using (var tb = new SolidBrush(Color.White))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(label, font, tb, new RectangleF(14f * _scale, rect.Y, rect.Width - 40f * _scale, rect.Height), sf);

                // Clean chevron
                float cx = rect.Right - 16f * _scale;
                float cy = rect.Y + rect.Height / 2f;
                using (var pen = new Pen(Color.FromArgb(236, 232, 252), Math.Max(1.6f, 1.8f * _scale)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] {
                        new PointF(cx - 4.5f * _scale, cy - 2f * _scale),
                        new PointF(cx, cy + 2.6f * _scale),
                        new PointF(cx + 4.5f * _scale, cy - 2f * _scale)
                    });
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _popup != null && !_popup.IsDisposed) _popup.Dispose();
                base.Dispose(disposing);
            }
        }

        // Custom Aero glossy pill numeric stepper (-  190  +) replacing native white NumericUpDown
        private sealed class AeroStepper : Control
        {
            private readonly int _min, _max, _step;
            private int _value;
            private int _hoverPart = -1; // 0 = minus, 1 = plus
            private float _scale = 1f;
            internal event Action<int> ValueChanged;

            internal int Value { get { return _value; } }

            internal AeroStepper(int min, int max, int step, int value)
            {
                _min = min; _max = max; _step = step; _value = Math.Max(min, Math.Min(max, value));
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            internal void SetValue(int v) { _value = Math.Max(_min, Math.Min(_max, v)); Invalidate(); }
            protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

            private int HitPart(int x)
            {
                float btnW = Height * 0.92f;
                if (x <= btnW) return 0;
                if (x >= Width - btnW) return 1;
                return -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int p = Enabled ? HitPart(e.X) : -1;
                if (p != _hoverPart) { _hoverPart = p; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e) { if (_hoverPart != -1) { _hoverPart = -1; Invalidate(); } base.OnMouseLeave(e); }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (!Enabled || e.Button != MouseButtons.Left) return;
                int p = HitPart(e.X);
                int next = _value;
                if (p == 0) next = Math.Max(_min, _value - _step);
                else if (p == 1) next = Math.Min(_max, _value + _step);
                if (next != _value)
                {
                    _value = next;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(_value);
                }
                base.OnMouseClick(e);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (!Enabled) return;
                int next = Math.Max(_min, Math.Min(_max, _value + (e.Delta > 0 ? _step : -_step)));
                if (next != _value) { _value = next; Invalidate(); if (ValueChanged != null) ValueChanged(_value); }
                base.OnMouseWheel(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                var rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
                float rad = rect.Height / 2f;
                using (var path = LiquidGlass.RoundedRect(rect, rad))
                {
                    Color top = Enabled ? Color.FromArgb(40, 35, 62) : Color.FromArgb(24, 22, 34);
                    Color bot = Enabled ? Color.FromArgb(24, 20, 38) : Color.FromArgb(18, 17, 26);
                    using (var fill = new LinearGradientBrush(rect, top, bot, 90f)) g.FillPath(fill, path);

                    var saved = g.Save();
                    g.SetClip(path);
                    float btnW = Height * 0.92f;
                    if (Enabled && _hoverPart == 0)
                        using (var h = new SolidBrush(Color.FromArgb(65, 196, 148, 255))) g.FillRectangle(h, rect.X, rect.Y, btnW, rect.Height);
                    if (Enabled && _hoverPart == 1)
                        using (var h = new SolidBrush(Color.FromArgb(65, 196, 148, 255))) g.FillRectangle(h, rect.Right - btnW, rect.Y, btnW, rect.Height);
                    var dome = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height * 0.45f);
                    using (var gloss = new LinearGradientBrush(dome, Color.FromArgb(Enabled ? 52 : 20, Color.White), Color.Transparent, 90f))
                        g.FillRectangle(gloss, dome);
                    g.Restore(saved);

                    using (var rim = new Pen(Enabled ? Color.FromArgb(132, 112, 190) : Color.FromArgb(64, 58, 86), 1.3f * _scale))
                        g.DrawPath(rim, path);
                }

                Color fg = Enabled ? Color.White : Color.FromArgb(122, 118, 144);
                float bw = Height * 0.92f;
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, true))
                using (var btnFont = ThemePalette.MakeFont(ThemePalette.UiFamily, 14.5f * _scale, true))
                using (var tb = new SolidBrush(fg))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("\u2212", btnFont, tb, new RectangleF(rect.X, rect.Y - 1f, bw, rect.Height), sf);
                    g.DrawString("+", btnFont, tb, new RectangleF(rect.Right - bw, rect.Y - 1f, bw, rect.Height), sf);
                    g.DrawString(_value.ToString(), font, tb, new RectangleF(rect.X + bw, rect.Y, rect.Width - bw * 2f, rect.Height), sf);
                }
            }
        }

        // Larger 22x22 bubbly Aero checkbox with bouncy overshoot, aura, and draw-on checkmark
        private sealed class StyledCheck : Control
        {
            private bool _checked;
            private bool _hover;
            private float _scale = 1f;
            private float _anim;
            private readonly Timer _timer = new Timer { Interval = 16 };
            internal event EventHandler CheckedChanged;

            internal bool Checked
            {
                get { return _checked; }
                set { if (_checked != value) { _checked = value; _timer.Start(); } }
            }

            internal void SetCheckedImmediate(bool value)
            {
                _checked = value;
                _anim = value ? 1f : 0f;
                _timer.Stop();
                Invalidate();
            }

            internal StyledCheck(string text)
            {
                Text = text;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                ForeColor = Color.FromArgb(245, 243, 252);
                Cursor = Cursors.Hand;
                _timer.Tick += (s, e) =>
                {
                    float target = _checked ? 1f : 0f;
                    float delta = target - _anim;
                    if (Math.Abs(delta) < 0.03f) { _anim = target; _timer.Stop(); }
                    else _anim += delta * 0.28f;
                    Invalidate();
                };
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                _checked = !_checked;
                _timer.Start();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                base.OnMouseClick(e);
            }
            protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

            private static Color Lerp(Color a, Color b, float t)
            {
                t = Math.Max(0f, Math.Min(1f, t));
                return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // Sleek modern pill toggle switch aligned neatly to the right
                bool fullRow = Width > 150f * _scale;
                float sw = 34f * _scale, sh = 19f * _scale;
                float sx = fullRow ? (Width - sw - 2f * _scale) : 2f * _scale;
                float sy = (Height - sh) / 2f;
                var pill = new RectangleF(sx, sy, sw, sh);

                using (var path = LiquidGlass.RoundedRect(pill, sh * 0.5f))
                {
                    Color offBg = _hover ? Color.FromArgb(110, 62, 54, 96) : Color.FromArgb(112, 34, 30, 56);
                    Color onBg = Color.FromArgb(236, 190, 148, 255);
                    using (var fill = new SolidBrush(Lerp(offBg, onBg, _anim)))
                        g.FillPath(fill, path);

                    Color rimCol = Lerp(Color.FromArgb(_hover ? 140 : 88, 214, 206, 244), Color.FromArgb(220, 248, 240, 255), _anim);
                    using (var rim = new Pen(rimCol, Math.Max(1f, 1.05f * _scale)))
                        g.DrawPath(rim, path);
                }

                float thumbD = sh - 5f * _scale;
                float travel = sw - thumbD - 5f * _scale;
                float tx = sx + 2.5f * _scale + travel * _anim;
                float ty = sy + 2.5f * _scale;
                using (var shb = new SolidBrush(Color.FromArgb(56, 0, 0, 0)))
                    g.FillEllipse(shb, tx, ty + 0.9f * _scale, thumbD, thumbD);
                using (var tb = new SolidBrush(Lerp(Color.FromArgb(218, 214, 232), Color.White, _anim)))
                    g.FillEllipse(tb, tx, ty, thumbD, thumbD);

                RectangleF textRect = fullRow
                    ? new RectangleF(2f * _scale, 0, Math.Max(10f, sx - 10f * _scale), Height)
                    : new RectangleF(sx + sw + 8f * _scale, 0, Math.Max(10f, Width - (sx + sw + 8f * _scale)), Height);
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 12f * _scale, false))
                using (var fb = new SolidBrush(_hover ? Color.White : ForeColor))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(Text, font, fb, textRect, sf);
            }
        }

        // Anime nature artwork banner card — rock-solid, crisp, still (no shaking/drift)
        private sealed class BannerCard : Control
        {
            private readonly Bitmap _art;
            private readonly Color _borderLeft;
            private readonly Color _borderRight;
            private readonly Color _scrimLeft;
            private readonly Color _scrimRight;
            private bool _hover;
            private float _hoverAmt;
            private float _scale = 1f;
            private readonly Timer _hoverTimer = new Timer { Interval = 16 };

            internal BannerCard(string title, Bitmap art, Color borderLeft, Color borderRight, Color scrimLeft, Color scrimRight)
            {
                Text = title;
                _art = art;
                _borderLeft = borderLeft;
                _borderRight = borderRight;
                _scrimLeft = scrimLeft;
                _scrimRight = scrimRight;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                _hoverTimer.Tick += (s, e) =>
                {
                    float target = _hover ? 1f : 0f;
                    float d = target - _hoverAmt;
                    if (Math.Abs(d) < 0.03f) { _hoverAmt = target; _hoverTimer.Stop(); }
                    else _hoverAmt += d * 0.2f;
                    Invalidate();
                };
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }

            internal bool ReduceAnimations;
            private bool _showBadge;
            internal bool ShowBadge { get { return _showBadge; } set { if (_showBadge != value) { _showBadge = value; Invalidate(); } } }
            protected override void OnMouseEnter(EventArgs e) { _hover = true; if (ReduceAnimations) { _hoverAmt = 1f; Invalidate(); } else _hoverTimer.Start(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; if (ReduceAnimations) { _hoverAmt = 0f; Invalidate(); } else _hoverTimer.Start(); base.OnMouseLeave(e); }
            protected override void Dispose(bool disposing) { if (disposing) _hoverTimer.Dispose(); base.Dispose(disposing); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // Delicate hairline translucent rim instead of harsh neon stroke
                float stroke = Math.Max(1f, 1.15f * _scale);
                var rect = new RectangleF(stroke / 2f, stroke / 2f, Width - stroke, Height - stroke);
                using (var path = LiquidGlass.RoundedRect(rect, rect.Height / 2f))
                {
                    var state = g.Save();
                    g.SetClip(path);

                    if (_art != null)
                    {
                        // Fixed integer-snapped framing (zero hover zoom/jitter!)
                        float drawW = rect.Width;
                        float drawH = Math.Max(rect.Height, drawW * (_art.Height / (float)_art.Width));
                        int ox = (int)Math.Round(rect.X);
                        int oy = (int)Math.Round(rect.Y - (drawH - rect.Height) * 0.5f);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_art, new Rectangle(ox, oy, (int)Math.Ceiling(drawW), (int)Math.Ceiling(drawH)));
                    }
                    else
                    {
                        using (var fallback = new LinearGradientBrush(rect, _scrimLeft, _borderLeft, 10f))
                            g.FillRectangle(fallback, rect);
                    }

                    using (var scrim = new LinearGradientBrush(rect, _scrimLeft, _scrimRight, 0f))
                        g.FillRectangle(scrim, rect);

                    if (_hoverAmt > 0.01f)
                        using (var wash = new SolidBrush(Color.FromArgb((int)(24 * _hoverAmt), 255, 255, 255)))
                            g.FillRectangle(wash, rect);

                    using (var sheen = new LinearGradientBrush(
                        new RectangleF(rect.X, rect.Y, rect.Width, rect.Height * 0.44f),
                        Color.FromArgb((int)(34 + 18 * _hoverAmt), 255, 255, 255),
                        Color.Transparent, 90f))
                        g.FillRectangle(sheen, rect.X, rect.Y, rect.Width, rect.Height * 0.44f);

                    g.Restore(state);

                    Color bl = Color.FromArgb((int)(120 + 60 * _hoverAmt), _borderLeft.R, _borderLeft.G, _borderLeft.B);
                    Color br = Color.FromArgb((int)(96 + 56 * _hoverAmt), 232, 228, 252);
                    using (var borderBrush = new LinearGradientBrush(rect, bl, br, 8f))
                    using (var pen = new Pen(borderBrush, stroke))
                        g.DrawPath(pen, path);
                }

                var textRect = new RectangleF(22f * _scale, 0, Width - 74f * _scale, Height);
                using (var font = ThemePalette.MakeFont(ThemePalette.UiFamily, 14f * _scale, true))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                {
                    using (var sh = new SolidBrush(Color.FromArgb(120, 8, 6, 16)))
                        g.DrawString(Text, font, sh, new RectangleF(textRect.X, textRect.Y + 0.9f * _scale, textRect.Width, textRect.Height), sf);
                    using (var tb = new SolidBrush(Color.White))
                        g.DrawString(Text, font, tb, textRect, sf);
                }

                // Frosted circular arrow badge on right (rock-steady, zero hover shift!)
                float badgeD = 26f * _scale;
                float bx = (float)Math.Round(Width - badgeD - 14f * _scale);
                float by = (float)Math.Round((Height - badgeD) / 2f);
                var badge = new RectangleF(bx, by, badgeD, badgeD);
                using (var bb = new SolidBrush(Color.FromArgb((int)(56 + 44 * _hoverAmt), 18, 16, 30)))
                using (var br = new Pen(Color.FromArgb((int)(96 + 64 * _hoverAmt), 255, 255, 255), Math.Max(0.9f, _scale)))
                { g.FillEllipse(bb, badge); g.DrawEllipse(br, badge); }
                float ax = bx + badgeD / 2f, ay = by + badgeD / 2f;
                using (var arrowPen = new Pen(Color.White, Math.Max(1.4f, 1.6f * _scale)))
                {
                    arrowPen.StartCap = arrowPen.EndCap = LineCap.Round;
                    arrowPen.LineJoin = LineJoin.Round;
                    g.DrawLine(arrowPen, ax - 4.2f * _scale, ay, ax + 4.2f * _scale, ay);
                    g.DrawLine(arrowPen, ax + 0.8f * _scale, ay - 3.2f * _scale, ax + 4.2f * _scale, ay);
                    g.DrawLine(arrowPen, ax + 0.8f * _scale, ay + 3.2f * _scale, ax + 4.2f * _scale, ay);
                }
                if (_showBadge)
                {
                    float dotD = 9f * _scale;
                    float dx = bx + badgeD - dotD * 0.65f;
                    float dy = by - dotD * 0.15f;
                    using (var ring = new Pen(Color.FromArgb(220, 20, 18, 30), Math.Max(1.4f, 1.8f * _scale)))
                    using (var dot = new SolidBrush(Color.FromArgb(245, 72, 82)))
                    {
                        g.FillEllipse(dot, dx, dy, dotD, dotD);
                        g.DrawEllipse(ring, dx, dy, dotD, dotD);
                    }
                }
            }
        }

        // Footer bar: app icon + LyricsMeter + yellow bolt ONLY when update available + version
        private sealed class FooterBar : Control
        {
            private readonly Bitmap _logo;
            private float _scale = 1f;
            private RectangleF _boltBounds;
            private RectangleF _verBounds;
            private bool _boltHover;
            private bool _verHover;
            internal string VersionText = "v0.4";
            internal string UpdateVersion;
            internal event EventHandler BoltClicked;
            internal event EventHandler VersionClicked;

            internal FooterBar(Bitmap logo)
            {
                _logo = logo;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            internal void SetScale(float scale) { _scale = scale; Invalidate(); }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                bool hitBolt = !string.IsNullOrEmpty(UpdateVersion) && _boltBounds.Contains(e.Location);
                bool hitVer = _verBounds.Contains(e.Location);
                if (hitBolt != _boltHover || hitVer != _verHover)
                {
                    _boltHover = hitBolt;
                    _verHover = hitVer;
                    Cursor = (hitBolt || hitVer) ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                if (_boltHover || _verHover) { _boltHover = false; _verHover = false; Cursor = Cursors.Default; Invalidate(); }
                base.OnMouseLeave(e);
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (!string.IsNullOrEmpty(UpdateVersion) && _boltBounds.Contains(e.Location))
                    { if (BoltClicked != null) BoltClicked(this, EventArgs.Empty); }
                    else if (_verBounds.Contains(e.Location))
                    { if (VersionClicked != null) VersionClicked(this, EventArgs.Empty); }
                }
                base.OnMouseClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float iconSize = 30f * _scale;
                float iy = (Height - iconSize) / 2f;
                if (_logo != null)
                {
                    var ls = g.Save();
                    using (var clip = LiquidGlass.RoundedRect(new RectangleF(0f, iy, iconSize, iconSize), 7f * _scale))
                    {
                        g.SetClip(clip);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_logo, 0f, iy, iconSize, iconSize);
                    }
                    g.Restore(ls);
                }

                float textX = iconSize + 10f * _scale;
                SizeF nameSize;
                using (var titleFont = ThemePalette.MakeFont(ThemePalette.UiFamily, 19f * _scale, true))
                using (var tb = new SolidBrush(Color.White))
                {
                    nameSize = g.MeasureString("LyricsMeter", titleFont);
                    g.DrawString("LyricsMeter", titleFont, tb, textX, (Height - nameSize.Height) / 2f);
                }

                if (!string.IsNullOrEmpty(UpdateVersion))
                {
                    float bx = textX + nameSize.Width - 1f * _scale;
                    float by = (Height - nameSize.Height) / 2f;
                    float bs = 18f * _scale;
                    _boltBounds = new RectangleF(bx - 4f * _scale, by - 4f * _scale, bs + 8f * _scale, bs + 8f * _scale);
                    if (_boltHover)
                        using (var glow = new SolidBrush(Color.FromArgb(56, BoltYellow)))
                            g.FillEllipse(glow, _boltBounds);
                    var bolt = new[] {
                        new PointF(bx + bs * 0.56f, by + bs * 0.04f),
                        new PointF(bx + bs * 0.14f, by + bs * 0.54f),
                        new PointF(bx + bs * 0.46f, by + bs * 0.54f),
                        new PointF(bx + bs * 0.34f, by + bs * 0.96f),
                        new PointF(bx + bs * 0.86f, by + bs * 0.42f),
                        new PointF(bx + bs * 0.52f, by + bs * 0.42f)
                    };
                    using (var fill = new SolidBrush(_boltHover ? Color.FromArgb(255, 236, 94) : BoltYellow))
                        g.FillPolygon(fill, bolt);
                }
                else
                {
                    _boltBounds = RectangleF.Empty;
                }

                // Version micro-pill badge on the right (clickable: checks/opens update, shows red dot when update exists)
                string ver = VersionText ?? "v0.4";
                bool hasUpdate = !string.IsNullOrEmpty(UpdateVersion);
                using (var verFont = ThemePalette.MakeFont(ThemePalette.UiFamily, 10.5f * _scale, hasUpdate))
                {
                    SizeF vs = g.MeasureString(ver, verFont);
                    float dotSpace = hasUpdate ? 12f * _scale : 0f;
                    float vw = vs.Width + 14f * _scale + dotSpace, vh = 20f * _scale;
                    var badge = new RectangleF(Width - vw, (Height - vh) / 2f, vw, vh);
                    _verBounds = RectangleF.Inflate(badge, 4f * _scale, 4f * _scale);
                    Color bgCol = hasUpdate
                        ? Color.FromArgb(_verHover ? 112 : 84, 232, 72, 82)
                        : Color.FromArgb(_verHover ? 88 : 52, 255, 255, 255);
                    Color rimCol = hasUpdate
                        ? Color.FromArgb(190, 255, 132, 138)
                        : Color.FromArgb(_verHover ? 110 : 64, 255, 255, 255);
                    using (var bp = LiquidGlass.RoundedRect(badge, vh * 0.5f))
                    using (var bf = new SolidBrush(bgCol))
                    using (var br = new Pen(rimCol, Math.Max(0.8f, _scale)))
                    { g.FillPath(bf, bp); g.DrawPath(br, bp); }
                    if (hasUpdate)
                    {
                        float dotD = 6.5f * _scale;
                        using (var dot = new SolidBrush(Color.FromArgb(255, 92, 98)))
                            g.FillEllipse(dot, badge.X + 7f * _scale, badge.Y + (badge.Height - dotD) / 2f, dotD, dotD);
                    }
                    var textRect = new RectangleF(badge.X + dotSpace, badge.Y, badge.Width - dotSpace, badge.Height);
                    using (var vb = new SolidBrush(hasUpdate ? Color.White : Color.FromArgb(230, 232, 248)))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(ver, verFont, vb, textRect, sf);
                }
            }
        }
    }
}
