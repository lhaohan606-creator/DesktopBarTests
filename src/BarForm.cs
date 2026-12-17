using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DesktopBar
{
    public class BarForm : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_LAYERED = 0x00080000;

        private Screen _screen;
        private BarConfig _cfg;
        private readonly string _desktopDir;
        private readonly Func<string, int, Bitmap> _getIconFn;
        private readonly Action<List<string>> _saveOrderFn;
        private readonly Action _refreshAllFn;
        private readonly Action _openSettingsFn;
        private readonly Action _exitAppFn;
        private readonly Action<string> _logFn;
        private readonly int _ownPid;

        private List<DesktopEntry> _items = new List<DesktopEntry>();
        private readonly Timer _pollTimer = new Timer();
        private readonly Timer _animTimer = new Timer();
        private readonly HoverCardForm _hoverCard = new HoverCardForm();
        private ContextMenuStrip _activeMenu;
        private Font _labelFont;
        private float _cachedLabelDpi = -1f;

        private bool _expanded;
        private bool _menuOpen;
        private bool _dragging;
        private bool _oleDragOver;
        private bool _loggedInitialLayout;
        private float _dpiScale = 1.0f;
        private float _expandAnim;
        private float[] _hoverAlphas = new float[0];
        private DateTime _lastAnimUtc = DateTime.UtcNow;
        private Rectangle _currentRect;
        private Rectangle _triggerHoverRect;
        private int _hoverIndex = -1;
        private int _hoverCardTargetIndex = -1;
        private DateTime? _hoverCardSince;
        private int _dropFolderIndex = -1;
        private int _dropInsertIndex = -1;
        private int _mouseDownIndex = -1;
        private Point _mouseDownPt;
        private DateTime? _hoverTriggerStart;
        private DateTime? _outsideStart;

        public static DesktopEntry ActiveInternalDragItem;

        public BarForm(
            Screen screen,
            BarConfig cfg,
            string desktopDir,
            Func<List<DesktopEntry>> getItemsFn,
            Func<string, int, Bitmap> getIconFn,
            Action<List<string>> saveOrderFn,
            Action refreshAllFn,
            Action openSettingsFn,
            Action exitAppFn,
            int ownPid,
            Action<string> logFn)
        {
            _screen = screen;
            _cfg = cfg;
            _desktopDir = desktopDir;
            _getIconFn = getIconFn;
            _saveOrderFn = saveOrderFn;
            _refreshAllFn = refreshAllFn;
            _openSettingsFn = openSettingsFn;
            _exitAppFn = exitAppFn;
            _ownPid = ownPid;
            _logFn = logFn;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = _screen.Bounds.Location;
            Size = new Size(1, 1);
            TopMost = true;
            ShowInTaskbar = false;
            AllowDrop = true;
            KeyPreview = true;

            _pollTimer.Interval = 60;
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();

            _animTimer.Interval = 16;
            _animTimer.Tick += OnAnimTick;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
                _animTimer.Stop();
                _animTimer.Dispose();
                _hoverCard.Dispose();
                if (_labelFont != null)
                {
                    _labelFont.Dispose();
                    _labelFont = null;
                }
                if (_activeMenu != null)
                {
                    _activeMenu.Dispose();
                    _activeMenu = null;
                }
            }
            base.Dispose(disposing);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RenderLayered();
        }

        public void UpdateData(Screen screen, BarConfig cfg, List<DesktopEntry> items)
        {
            _screen = screen;
            _cfg = cfg;
            _dpiScale = ShellInterop.GetMonitorDpiScale(_screen);
            _items = items ?? new List<DesktopEntry>();
            SyncHoverAlphas();
            if (!_cfg.AutoHide)
            {
                _expanded = true;
                _expandAnim = 1.0f;
            }
            else if (_expanded)
            {
                _expandAnim = Math.Max(_expandAnim, 1.0f);
            }
            RenderLayered();
        }

        private void SyncHoverAlphas()
        {
            if (_hoverAlphas.Length == _items.Count) return;
            float[] next = new float[_items.Count];
            int keep = Math.Min(_hoverAlphas.Length, next.Length);
            for (int i = 0; i < keep; i++) next[i] = _hoverAlphas[i];
            _hoverAlphas = next;
        }

        private void EnsureLabelFont()
        {
            if (_labelFont != null && Math.Abs(_cachedLabelDpi - _dpiScale) < 0.01f) return;
            if (_labelFont != null) _labelFont.Dispose();
            _labelFont = new Font("Microsoft YaHei UI", 11.5f * _dpiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _cachedLabelDpi = _dpiScale;
        }

        private void StartAnimation()
        {
            SyncHoverAlphas();
            _lastAnimUtc = DateTime.UtcNow;
            if (!_animTimer.Enabled && !IsDisposed)
            {
                _animTimer.Start();
            }
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                _animTimer.Stop();
                return;
            }
            SyncHoverAlphas();
            DateTime now = DateTime.UtcNow;
            float dt = (float)(now - _lastAnimUtc).TotalSeconds;
            _lastAnimUtc = now;
            if (dt <= 0f || dt > 0.1f) dt = 0.016f;

            float expTarget = (_expanded || !_cfg.AutoHide) ? 1.0f : 0.0f;
            float expStep = (expTarget > _expandAnim) ? (dt / 0.18f) : (dt / 0.15f);
            _expandAnim = UiEffects.Approach(_expandAnim, expTarget, expStep);

            bool anyHoverMoving = false;
            float hoverStep = dt / 0.12f;
            for (int i = 0; i < _hoverAlphas.Length; i++)
            {
                float ht = (i == _hoverIndex && (_expanded || !_cfg.AutoHide)) ? 1.0f : 0.0f;
                if (Math.Abs(_hoverAlphas[i] - ht) > 0.001f)
                {
                    _hoverAlphas[i] = UiEffects.Approach(_hoverAlphas[i], ht, hoverStep);
                    if (Math.Abs(_hoverAlphas[i] - ht) > 0.001f) anyHoverMoving = true;
                }
            }

            RenderLayered();

            bool expMoving = Math.Abs(_expandAnim - expTarget) > 0.001f;
            if (!expMoving && !anyHoverMoving)
            {
                _expandAnim = expTarget;
                _animTimer.Stop();
            }
        }

        private static int ScalePx(int px, float dpiScale) { return Math.Max(1, (int)Math.Round(px * dpiScale)); }
        private int S(int px) { return ScalePx(px, _dpiScale); }
        private int ScaledIconSize { get { return S(_cfg.IconSize); } }
        private int ScaledMarginX { get { return S(_cfg.MarginX); } }
        private int ScaledMarginY { get { return S(_cfg.MarginY); } }
        private int SlotWidth { get { return ComputeSlotSize(_cfg, _dpiScale).Width; } }
        private int SlotHeight { get { return ComputeSlotSize(_cfg, _dpiScale).Height; } }

        public static Size ComputeSlotSize(BarConfig cfg, float dpiScale)
        {
            int iconSize = ScalePx(cfg.IconSize, dpiScale);
            int marginX = ScalePx(cfg.MarginX, dpiScale);
            int marginY = ScalePx(cfg.MarginY, dpiScale);
            if (!cfg.ShowLabels)
            {
                return new Size(iconSize + 2 * marginX, iconSize + 2 * marginY);
            }
            int slotW = Math.Max(iconSize + 2 * marginX, ScalePx(Math.Max(70, cfg.IconSize + 28), dpiScale));
            int labelGap = ScalePx(4, dpiScale);
            int labelH = ScalePx(18, dpiScale);
            int slotH = marginY + iconSize + labelGap + labelH + Math.Max(4, marginY / 2);
            return new Size(slotW, slotH);
        }

        private static int ComputeColsForBar(Rectangle screenBounds, BarConfig cfg, float dpiScale, int itemCount)
        {
            Size slotSize = ComputeSlotSize(cfg, dpiScale);
            int padX = ScalePx(12, dpiScale);
            int maxBarW = Math.Max(ScalePx(180, dpiScale), screenBounds.Width - ScalePx(40, dpiScale));
            int maxCols = Math.Max(1, (maxBarW - 2 * padX) / Math.Max(1, slotSize.Width));
            return Math.Min(Math.Max(1, itemCount), maxCols);
        }

        public static Rectangle ComputeTriggerStripRect(Rectangle screenBounds, BarConfig cfg, float dpiScale)
        {
            int leftGap = Math.Min(screenBounds.Width / 3, ScalePx(cfg.CornerLeftGap, dpiScale));
            int rightGap = Math.Min(screenBounds.Width / 3, ScalePx(cfg.CornerRightGap, dpiScale));
            int tw = Math.Max(120, screenBounds.Width - leftGap - rightGap);
            return new Rectangle(screenBounds.Left + leftGap, screenBounds.Top, tw, 2);
        }

        public static Rectangle ComputeTriggerHoverRect(Rectangle screenBounds, BarConfig cfg, float dpiScale)
        {
            Rectangle strip = ComputeTriggerStripRect(screenBounds, cfg, dpiScale);
            int th = Math.Max(6, ScalePx(5, dpiScale));
            return new Rectangle(strip.X, strip.Y, strip.Width, th);
        }

        public static Rectangle ComputeExpandedRect(Rectangle screenBounds, BarConfig cfg, float dpiScale, int itemCount)
        {
            Size slotSize = ComputeSlotSize(cfg, dpiScale);
            int padX = ScalePx(12, dpiScale);
            int padY = ScalePx(8, dpiScale);
            int maxBarW = Math.Max(ScalePx(180, dpiScale), screenBounds.Width - ScalePx(40, dpiScale));
            int cols = ComputeColsForBar(screenBounds, cfg, dpiScale, itemCount);
            int rows = Math.Max(1, (itemCount + cols - 1) / cols);
            int barW = Math.Min(maxBarW, Math.Max(ScalePx(130, dpiScale), cols * slotSize.Width + 2 * padX));
            int barH = rows * slotSize.Height + 2 * padY;
            int barX = screenBounds.Left + (screenBounds.Width - barW) / 2;
            int barY = screenBounds.Top;
            return new Rectangle(barX, barY, barW, barH);
        }

        public static bool ShouldKeepExpanded(Point cursor, Rectangle expandedRect, Rectangle triggerHoverRect)
        {
            Rectangle safe = expandedRect;
            safe.Inflate(18, 18);
            if (safe.Contains(cursor)) return true;
            if (!triggerHoverRect.IsEmpty)
            {
                Rectangle triggerSafe = triggerHoverRect;
                triggerSafe.Inflate(4, 4);
                if (triggerSafe.Contains(cursor)) return true;
            }
            return false;
        }

        private void RenderLayered()
        {
            if (IsDisposed || !IsHandleCreated) return;

            Rectangle sb = _screen.Bounds;
            _triggerHoverRect = ComputeTriggerHoverRect(sb, _cfg, _dpiScale);

            if (!_expanded && _cfg.AutoHide && _expandAnim <= 0.001f)
            {
                _hoverCardTargetIndex = -1;
                _hoverCardSince = null;
                _hoverCard.HideAnimated();

                Rectangle stripRect = ComputeTriggerStripRect(sb, _cfg, _dpiScale);
                bool ok;
                using (Bitmap strip = new Bitmap(stripRect.Width, stripRect.Height, PixelFormat.Format32bppPArgb))
                using (Graphics g = Graphics.FromImage(strip))
                {
                    g.Clear(Color.FromArgb(1, 0, 0, 0));
                    ok = ShellInterop.UpdateLayeredForm(Handle, strip, stripRect.X, stripRect.Y, 255);
                }
                _currentRect = stripRect;
                ShellInterop.EnsureTopMostNoActivate(Handle);
                if ((!_loggedInitialLayout || !ok) && _logFn != null)
                {
                    _logFn(string.Format("BarForm {0} dpi={1:F2} collapsed strip={2} hover={3} ok={4}", _screen.DeviceName, _dpiScale, stripRect, _triggerHoverRect, ok));
                    if (ok) _loggedInitialLayout = true;
                }
                return;
            }

            SyncHoverAlphas();
            EnsureLabelFont();

            Rectangle expRect = ComputeExpandedRect(sb, _cfg, _dpiScale, _items.Count);
            int cols = ComputeColsForBar(sb, _cfg, _dpiScale, _items.Count);
            int barW = expRect.Width;
            int barH = expRect.Height;
            int barX = expRect.X;
            int barY = expRect.Y;

            float eased = (_cfg.AutoHide) ? UiEffects.EaseOutCubic(_expandAnim) : 1.0f;
            byte masterAlpha = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(eased * 255f)));
            int slideY = _cfg.AutoHide ? -(int)Math.Round((1f - eased) * S(10)) : 0;

            int bgAlpha = Math.Max(1, Math.Min(255, (int)Math.Round(_cfg.BackgroundOpacity * 255.0)));

            bool expOk;
            using (Bitmap canvas = new Bitmap(barW, barH, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(0, 0, 0, 0));

                RectangleF barBgRect = new RectangleF(0.5f, 0.5f, barW - 1f, barH - 1f);
                float barRadius = S(14);
                using (GraphicsPath barPath = UiEffects.CreateRoundedRect(barBgRect, barRadius))
                {
                    if (bgAlpha > 4)
                    {
                        using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                            new Rectangle(0, 0, barW, barH),
                            Color.FromArgb(bgAlpha, 34, 38, 52),
                            Color.FromArgb(bgAlpha, 18, 20, 30),
                            LinearGradientMode.Vertical))
                        {
                            g.FillPath(bgBrush, barPath);
                        }
                        using (Pen border = new Pen(Color.FromArgb(Math.Min(130, bgAlpha + 30), 220, 228, 245), 1f))
                        {
                            g.DrawPath(border, barPath);
                        }
                    }
                    else
                    {
                        using (SolidBrush transBrush = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                        {
                            g.FillPath(transBrush, barPath);
                        }
                        using (Pen rim = new Pen(Color.FromArgb(28, 255, 255, 255), 1f))
                        {
                            g.DrawPath(rim, barPath);
                        }
                    }
                }

                int padX = S(12);
                int padY = S(8);
                int slotW = SlotWidth;
                int slotH = SlotHeight;
                float slotRadius = S(10);

                for (int i = 0; i < _items.Count; i++)
                {
                    Rectangle slot = GetSlotRect(i);
                    if (slot.Bottom > barH || slot.Right > barW) continue;

                    float h = (i < _hoverAlphas.Length) ? UiEffects.EaseOutCubic(_hoverAlphas[i]) : 0f;
                    RectangleF pillRc = new RectangleF(slot.X + 1.5f, slot.Y + 1.5f, slot.Width - 3f, slot.Height - 3f);

                    if (i == _dropFolderIndex)
                    {
                        using (GraphicsPath fpPath = UiEffects.CreateRoundedRect(pillRc, slotRadius))
                        {
                            using (SolidBrush fb = new SolidBrush(Color.FromArgb(148, 46, 118, 230)))
                            {
                                g.FillPath(fb, fpPath);
                            }
                            using (Pen fp = new Pen(Color.FromArgb(225, 130, 195, 255), 2f))
                            {
                                g.DrawPath(fp, fpPath);
                            }
                        }
                    }
                    else if (h > 0.01f)
                    {
                        int fillA = Math.Max(1, Math.Min(72, (int)Math.Round(56f * h)));
                        int rimA = Math.Max(1, Math.Min(96, (int)Math.Round(78f * h)));
                        using (GraphicsPath hpPath = UiEffects.CreateRoundedRect(pillRc, slotRadius))
                        {
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(fillA, 255, 255, 255)))
                            {
                                g.FillPath(hb, hpPath);
                            }
                            using (Pen hp = new Pen(Color.FromArgb(rimA, 255, 255, 255), 1f))
                            {
                                g.DrawPath(hp, hpPath);
                            }
                        }
                    }

                    Bitmap bmp = _getIconFn(_items[i].FullPath, ScaledIconSize);
                    if (bmp != null)
                    {
                        float baseIcon = ScaledIconSize;
                        float drawSize = baseIcon * (1f + 0.06f * h);
                        float lift = 2f * _dpiScale * h;
                        float iconX = slot.X + (slot.Width - drawSize) * 0.5f;
                        float iconY = slot.Y + ScaledMarginY + (baseIcon - drawSize) * 0.5f - lift;
                        g.DrawImage(bmp, iconX, iconY, drawSize, drawSize);
                    }

                    if (_cfg.ShowLabels)
                    {
                        RectangleF labelRc = new RectangleF(
                            slot.X + S(3),
                            slot.Y + ScaledMarginY + ScaledIconSize + S(4),
                            Math.Max(8, slot.Width - S(6)),
                            S(18));
                        UiEffects.DrawShadowedLabel(g, _items[i].DisplayName, _labelFont, labelRc, 0.90f + 0.10f * h);
                    }
                }

                if (_dropInsertIndex >= 0 && _dropInsertIndex <= _items.Count)
                {
                    int idxClamped = Math.Min(_dropInsertIndex, _items.Count);
                    int col = idxClamped == _items.Count && _items.Count > 0 && (_items.Count % cols) == 0 ? cols : (idxClamped % cols);
                    int row = idxClamped == _items.Count && _items.Count > 0 && (_items.Count % cols) == 0 ? (_items.Count / cols) - 1 : (idxClamped / cols);
                    int lineX = padX + col * slotW - 1;
                    int lineY0 = padY + row * slotH + S(4);
                    int lineY1 = lineY0 + slotH - S(8);
                    using (Pen ins = new Pen(Color.FromArgb(230, 96, 175, 255), 3f))
                    {
                        ins.StartCap = LineCap.Round;
                        ins.EndCap = LineCap.Round;
                        g.DrawLine(ins, lineX, lineY0, lineX, lineY1);
                    }
                }

                expOk = ShellInterop.UpdateLayeredForm(Handle, canvas, barX, barY + slideY, masterAlpha);
            }
            _currentRect = expRect;
            ShellInterop.EnsureTopMostNoActivate(Handle);
            if ((!_loggedInitialLayout || !expOk) && _logFn != null)
            {
                _logFn(string.Format("BarForm {0} dpi={1:F2} expanded rect={2} ok={3}", _screen.DeviceName, _dpiScale, expRect, expOk));
                if (expOk) _loggedInitialLayout = true;
            }
        }

        private Rectangle GetSlotRect(int index)
        {
            Size slotSize = ComputeSlotSize(_cfg, _dpiScale);
            int padX = S(12);
            int padY = S(8);
            int cols = ComputeColsForBar(_screen.Bounds, _cfg, _dpiScale, _items.Count);
            int col = index % cols;
            int row = index / cols;
            return new Rectangle(padX + col * slotSize.Width, padY + row * slotSize.Height, slotSize.Width, slotSize.Height);
        }

        private int HitTestSlot(Point localPt)
        {
            if (!_expanded && _cfg.AutoHide) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (GetSlotRect(i).Contains(localPt)) return i;
            }
            return -1;
        }

        private void ShowHoverCardForIndex(int index)
        {
            if (index < 0 || index >= _items.Count || !_cfg.ShowTooltips) return;
            Rectangle localSlot = GetSlotRect(index);
            Rectangle anchorScreen = new Rectangle(_currentRect.Left + localSlot.Left, _currentRect.Top + localSlot.Top, localSlot.Width, localSlot.Height);
            HoverDetailInfo details = DesktopModel.BuildHoverDetails(_items[index]);
            _hoverCard.ShowDetails(details, anchorScreen, _screen.Bounds, _dpiScale);
        }

        private void HideHoverCard()
        {
            _hoverCardTargetIndex = -1;
            _hoverCardSince = null;
            _hoverCard.HideAnimated();
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (IsDisposed || _dragging || _oleDragOver || _menuOpen) return;
            if (!_cfg.AutoHide)
            {
                if (!_expanded)
                {
                    _expanded = true;
                    _expandAnim = 1.0f;
                    RenderLayered();
                }
                UpdateHoverCardState(DateTime.UtcNow);
                return;
            }

            Point cur = Cursor.Position;
            DateTime now = DateTime.UtcNow;

            if (!_expanded)
            {
                if (_triggerHoverRect.IsEmpty)
                {
                    RenderLayered();
                    return;
                }
                Rectangle trigger = _triggerHoverRect;
                if (trigger.Contains(cur))
                {
                    if (_cfg.DisableInFullscreen && ShellInterop.IsMonitorInTrueFullscreen(_screen, _ownPid))
                    {
                        _hoverTriggerStart = null;
                        return;
                    }
                    if (!_hoverTriggerStart.HasValue) _hoverTriggerStart = now;
                    if ((now - _hoverTriggerStart.Value).TotalMilliseconds >= _cfg.AutoShowDelayMs)
                    {
                        _hoverTriggerStart = null;
                        _outsideStart = null;
                        _expanded = true;
                        if (_expandAnim < 0.05f) _expandAnim = 0.05f;
                        RenderLayered();
                        StartAnimation();
                    }
                }
                else
                {
                    _hoverTriggerStart = null;
                }
            }
            else
            {
                if (_currentRect.IsEmpty)
                {
                    RenderLayered();
                    return;
                }
                if (ShouldKeepExpanded(cur, _currentRect, _triggerHoverRect))
                {
                    _outsideStart = null;
                    UpdateHoverCardState(now);
                }
                else
                {
                    if (!_outsideStart.HasValue) _outsideStart = now;
                    if ((now - _outsideStart.Value).TotalMilliseconds >= _cfg.AutoHideDelayMs)
                    {
                        _outsideStart = null;
                        _hoverIndex = -1;
                        HideHoverCard();
                        _expanded = false;
                        StartAnimation();
                    }
                }
            }
        }

        private void UpdateHoverCardState(DateTime now)
        {
            if (_expanded && !_dragging && !_oleDragOver && !_menuOpen && _cfg.ShowTooltips && _hoverIndex >= 0 && _hoverIndex < _items.Count)
            {
                if (_hoverCardTargetIndex != _hoverIndex)
                {
                    _hoverCardTargetIndex = _hoverIndex;
                    if (_hoverCard.IsShowing)
                    {
                        _hoverCardSince = null;
                        ShowHoverCardForIndex(_hoverIndex);
                    }
                    else
                    {
                        _hoverCardSince = now;
                    }
                }
                else if (_hoverCardSince.HasValue && (now - _hoverCardSince.Value).TotalMilliseconds >= 220)
                {
                    _hoverCardSince = null;
                    ShowHoverCardForIndex(_hoverIndex);
                }
            }
            else
            {
                HideHoverCard();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_expanded && _cfg.AutoHide) return;

            if (_mouseDownIndex >= 0 && e.Button == MouseButtons.Left && !_dragging)
            {
                int dx = Math.Abs(e.X - _mouseDownPt.X);
                int dy = Math.Abs(e.Y - _mouseDownPt.Y);
                if (dx >= 6 || dy >= 6)
                {
                    DesktopEntry item = _items[_mouseDownIndex];
                    _mouseDownIndex = -1;
                    StartShellDrag(item);
                    return;
                }
            }

            int idx = HitTestSlot(e.Location);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                StartAnimation();
                RenderLayered();
                if (idx < 0 || !_cfg.ShowTooltips)
                {
                    HideHoverCard();
                }
                else if (_hoverCard.IsShowing)
                {
                    _hoverCardTargetIndex = idx;
                    _hoverCardSince = null;
                    ShowHoverCardForIndex(idx);
                }
                else
                {
                    _hoverCardTargetIndex = idx;
                    _hoverCardSince = DateTime.UtcNow;
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_expanded && _cfg.AutoHide) return;
            if (e.Button == MouseButtons.Left)
            {
                _mouseDownIndex = HitTestSlot(e.Location);
                _mouseDownPt = e.Location;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_expanded && _cfg.AutoHide) return;

            if (e.Button == MouseButtons.Left && _mouseDownIndex >= 0)
            {
                int upIdx = HitTestSlot(e.Location);
                if (upIdx == _mouseDownIndex && upIdx < _items.Count)
                {
                    try { FileOps.OpenItem(_items[upIdx].FullPath); }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "打开失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
                _mouseDownIndex = -1;
            }
            else if (e.Button == MouseButtons.Right)
            {
                int idx = HitTestSlot(e.Location);
                ShowContextMenu(idx, e.Location);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            HideHoverCard();
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                StartAnimation();
                RenderLayered();
            }
        }

        private void StartShellDrag(DesktopEntry item)
        {
            if (item == null || (!File.Exists(item.FullPath) && !Directory.Exists(item.FullPath))) return;
            _dragging = true;
            ActiveInternalDragItem = item;
            HideHoverCard();
            try
            {
                ShellInterop.DoNativeShellDrag(Handle, new string[] { item.FullPath });
            }
            finally
            {
                ActiveInternalDragItem = null;
                _dragging = false;
                _dropFolderIndex = -1;
                _dropInsertIndex = -1;
                RenderLayered();
            }
        }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            _oleDragOver = true;
            if (!_expanded)
            {
                _expanded = true;
                _expandAnim = 1.0f;
                RenderLayered();
            }
            UpdateDragTarget(drgevent);
        }

        protected override void OnDragOver(DragEventArgs drgevent)
        {
            base.OnDragOver(drgevent);
            UpdateDragTarget(drgevent);
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _oleDragOver = false;
            if (_dropFolderIndex != -1 || _dropInsertIndex != -1)
            {
                _dropFolderIndex = -1;
                _dropInsertIndex = -1;
                RenderLayered();
            }
        }

        private void UpdateDragTarget(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.None;
                return;
            }

            Point local = new Point(e.X - _currentRect.Left, e.Y - _currentRect.Top);
            int slotIdx = HitTestSlot(local);
            int newFolder = -1;
            int newInsert = -1;

            if (slotIdx >= 0 && slotIdx < _items.Count && _items[slotIdx].IsDirectory)
            {
                Rectangle slot = GetSlotRect(slotIdx);
                int edgeZone = Math.Max(6, slot.Width / 6);
                bool inCenter = local.X >= slot.Left + edgeZone && local.X <= slot.Right - edgeZone;
                if (inCenter && (ActiveInternalDragItem == null || !string.Equals(ActiveInternalDragItem.FullPath, _items[slotIdx].FullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    newFolder = slotIdx;
                }
            }

            if (newFolder < 0)
            {
                if (ActiveInternalDragItem != null)
                {
                    int padX = S(12);
                    int padY = S(8);
                    int cols = ComputeColsForBar(_screen.Bounds, _cfg, _dpiScale, _items.Count);
                    int row = Math.Max(0, (local.Y - padY) / Math.Max(1, SlotHeight));
                    int col = Math.Max(0, Math.Min(cols, (local.X - padX + SlotWidth / 2) / Math.Max(1, SlotWidth)));
                    newInsert = Math.Min(_items.Count, row * cols + col);
                    e.Effect = DragDropEffects.Move;
                }
                else
                {
                    e.Effect = ((e.KeyState & 8) != 0) ? DragDropEffects.Copy : DragDropEffects.Move;
                }
            }
            else
            {
                e.Effect = ((e.KeyState & 8) != 0 && ActiveInternalDragItem == null) ? DragDropEffects.Copy : DragDropEffects.Move;
            }

            if (newFolder != _dropFolderIndex || newInsert != _dropInsertIndex)
            {
                _dropFolderIndex = newFolder;
                _dropInsertIndex = newInsert;
                RenderLayered();
            }
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            _oleDragOver = false;
            int folderIdx = _dropFolderIndex;
            int insertIdx = _dropInsertIndex;
            _dropFolderIndex = -1;
            _dropInsertIndex = -1;
            RenderLayered();

            if (!drgevent.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] paths = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0) return;

            if (folderIdx >= 0 && folderIdx < _items.Count && _items[folderIdx].IsDirectory)
            {
                string destFolder = _items[folderIdx].FullPath;
                string err;
                if (ActiveInternalDragItem != null)
                {
                    if (!FileOps.MoveToFolder(ActiveInternalDragItem.FullPath, destFolder, out err) && !string.IsNullOrEmpty(err))
                    {
                        MessageBox.Show(err, "移动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                else
                {
                    bool forceCopy = (drgevent.KeyState & 8) != 0;
                    if (!FileOps.CopyOrMoveExternalDrop(paths, destFolder, forceCopy, out err) && !string.IsNullOrEmpty(err))
                    {
                        MessageBox.Show(err, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                _refreshAllFn();
                return;
            }

            if (ActiveInternalDragItem != null)
            {
                if (insertIdx >= 0 && !_cfg.SortAlphabetically)
                {
                    List<string> order = new List<string>();
                    foreach (DesktopEntry entry in _items) order.Add(entry.Name);
                    int oldIdx = order.FindIndex(delegate(string n) { return string.Equals(n, ActiveInternalDragItem.Name, StringComparison.OrdinalIgnoreCase); });
                    if (oldIdx >= 0)
                    {
                        string movedName = order[oldIdx];
                        order.RemoveAt(oldIdx);
                        int target = insertIdx > oldIdx ? insertIdx - 1 : insertIdx;
                        target = Math.Max(0, Math.Min(order.Count, target));
                        order.Insert(target, movedName);
                        _saveOrderFn(order);
                    }
                }
                return;
            }

            string dropErr;
            FileOps.CopyOrMoveExternalDrop(paths, _desktopDir, (drgevent.KeyState & 8) != 0, out dropErr);
            _refreshAllFn();
        }

        private void ShowContextMenu(int idx, Point loc)
        {
            HideHoverCard();
            if (_activeMenu != null)
            {
                _activeMenu.Dispose();
                _activeMenu = null;
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            _activeMenu = menu;
            _menuOpen = true;
            menu.Closed += delegate { _menuOpen = false; _outsideStart = null; };

            if (idx >= 0 && idx < _items.Count)
            {
                DesktopEntry item = _items[idx];
                menu.Items.Add("打开", null, delegate { try { FileOps.OpenItem(item.FullPath); } catch { } });
                menu.Items.Add("复制文件 (Ctrl+C 可直接发微信)", null, delegate { FileOps.CopyFilesToClipboard(new string[] { item.FullPath }); });

                ToolStripMenuItem moveMenu = new ToolStripMenuItem("移动到文件夹");
                foreach (DesktopEntry cand in _items)
                {
                    if (cand.IsDirectory && !string.Equals(cand.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        string tgt = cand.FullPath;
                        moveMenu.DropDownItems.Add(cand.DisplayName, null, delegate
                        {
                            string err;
                            if (!FileOps.MoveToFolder(item.FullPath, tgt, out err) && !string.IsNullOrEmpty(err))
                            {
                                MessageBox.Show(err, "移动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                            _refreshAllFn();
                        });
                    }
                }
                if (moveMenu.DropDownItems.Count > 0) menu.Items.Add(moveMenu);

                menu.Items.Add("在资源管理器中显示", null, delegate { FileOps.RevealInExplorer(item.FullPath); });
                menu.Items.Add("重命名", null, delegate { PromptRename(item); });
                menu.Items.Add("属性", null, delegate { ShellInterop.ShowFileProperties(Handle, item.FullPath); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("删除（移至回收站）", null, delegate
                {
                    string err;
                    if (!FileOps.MoveToRecycleBin(item.FullPath, _desktopDir, out err) && !string.IsNullOrEmpty(err))
                    {
                        MessageBox.Show(err, "删除失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    _refreshAllFn();
                });
                menu.Items.Add(new ToolStripSeparator());
            }

            menu.Items.Add("设置...", null, delegate
            {
                BeginInvoke((MethodInvoker)delegate { _openSettingsFn(); });
            });
            menu.Items.Add("打开桌面文件夹", null, delegate { FileOps.OpenItem(_desktopDir); });
            menu.Items.Add("刷新", null, delegate { _refreshAllFn(); });
            menu.Items.Add("退出 DesktopBar", null, delegate { _exitAppFn(); });

            ShellInterop.ForceForeground(Handle);
            menu.Show(new Point(_currentRect.Left + loc.X, _currentRect.Top + loc.Y));
        }

        private void PromptRename(DesktopEntry item)
        {
            using (Form dlg = new Form())
            using (TextBox tb = new TextBox())
            using (Button ok = new Button())
            using (Button cancel = new Button())
            {
                dlg.Text = "重命名";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.TopMost = true;
                dlg.AutoScaleDimensions = new SizeF(96F, 96F);
                dlg.AutoScaleMode = AutoScaleMode.Dpi;
                dlg.ClientSize = new Size(340, 92);
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;

                tb.Text = item.Name;
                tb.SetBounds(12, 14, 316, 25);
                ok.Text = "确定";
                ok.DialogResult = DialogResult.OK;
                ok.SetBounds(168, 50, 75, 28);
                cancel.Text = "取消";
                cancel.DialogResult = DialogResult.Cancel;
                cancel.SetBounds(253, 50, 75, 28);
                dlg.Controls.AddRange(new Control[] { tb, ok, cancel });
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                _menuOpen = true;
                try
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        string err;
                        if (!FileOps.RenameItem(item.FullPath, tb.Text, out err) && !string.IsNullOrEmpty(err))
                        {
                            MessageBox.Show(err, "重命名失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        _refreshAllFn();
                    }
                }
                finally
                {
                    _menuOpen = false;
                }
            }
        }
    }
}
