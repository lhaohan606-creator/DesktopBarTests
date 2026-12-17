using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DesktopBar
{
    public class HoverCardForm : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_LAYERED = 0x00080000;

        private readonly Timer _animTimer = new Timer();
        private HoverDetailInfo _info;
        private Rectangle _anchorSlotScreen;
        private Rectangle _screenBounds;
        private float _dpiScale = 1.0f;
        private float _cachedFontDpi = -1f;
        private Font _titleFont;
        private Font _metaFont;
        private float _alpha;
        private float _targetAlpha;
        private DateTime _lastTickUtc;

        public bool IsShowing
        {
            get { return _targetAlpha > 0.01f || _alpha > 0.01f; }
        }

        public HoverCardForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Size = new Size(1, 1);

            _animTimer.Interval = 16;
            _animTimer.Tick += OnAnimTick;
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
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
                if (_titleFont != null) { _titleFont.Dispose(); _titleFont = null; }
                if (_metaFont != null) { _metaFont.Dispose(); _metaFont = null; }
            }
            base.Dispose(disposing);
        }

        private static int ScalePx(int px, float dpiScale)
        {
            return Math.Max(1, (int)Math.Round(px * dpiScale));
        }

        public static Rectangle ComputeCardRect(Rectangle anchorSlotScreen, Rectangle screenBounds, Size cardSize, float dpiScale)
        {
            int pad = ScalePx(8, dpiScale);
            int gap = ScalePx(8, dpiScale);
            int cx = anchorSlotScreen.Left + (anchorSlotScreen.Width - cardSize.Width) / 2;
            int minX = screenBounds.Left + pad;
            int maxX = Math.Max(minX, screenBounds.Right - cardSize.Width - pad);
            int x = Math.Max(minX, Math.Min(maxX, cx));

            int y = anchorSlotScreen.Bottom + gap;
            int maxY = Math.Max(screenBounds.Top + pad, screenBounds.Bottom - cardSize.Height - pad);
            if (y > maxY)
            {
                y = Math.Max(screenBounds.Top + pad, anchorSlotScreen.Top - cardSize.Height - gap);
            }
            return new Rectangle(x, y, cardSize.Width, cardSize.Height);
        }

        public void ShowDetails(HoverDetailInfo info, Rectangle anchorSlotScreen, Rectangle screenBounds, float dpiScale)
        {
            if (IsDisposed || info == null) return;
            _info = info;
            _anchorSlotScreen = anchorSlotScreen;
            _screenBounds = screenBounds;
            _dpiScale = Math.Max(0.75f, dpiScale);
            _targetAlpha = 1.0f;
            if (_alpha < 0.08f) _alpha = 0.08f;

            if (!Visible)
            {
                Location = screenBounds.Location;
                Show();
            }
            _lastTickUtc = DateTime.UtcNow;
            RenderCard();
            if (!_animTimer.Enabled) _animTimer.Start();
        }

        public void HideAnimated()
        {
            if (IsDisposed) return;
            _targetAlpha = 0f;
            if (_alpha <= 0.001f)
            {
                _animTimer.Stop();
                if (Visible) Hide();
                return;
            }
            _lastTickUtc = DateTime.UtcNow;
            if (!_animTimer.Enabled) _animTimer.Start();
        }

        private void EnsureFonts()
        {
            if (_titleFont != null && Math.Abs(_cachedFontDpi - _dpiScale) < 0.01f) return;
            if (_titleFont != null) _titleFont.Dispose();
            if (_metaFont != null) _metaFont.Dispose();
            _titleFont = new Font("Microsoft YaHei UI", 14f * _dpiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            _metaFont = new Font("Microsoft YaHei UI", 12f * _dpiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _cachedFontDpi = _dpiScale;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                _animTimer.Stop();
                return;
            }
            DateTime now = DateTime.UtcNow;
            float dt = (float)(now - _lastTickUtc).TotalSeconds;
            _lastTickUtc = now;
            if (dt <= 0f || dt > 0.1f) dt = 0.016f;

            float speed = (_targetAlpha > _alpha) ? (dt / 0.14f) : (dt / 0.11f);
            _alpha = UiEffects.Approach(_alpha, _targetAlpha, speed);

            if (_alpha <= 0.001f && _targetAlpha <= 0f)
            {
                _alpha = 0f;
                _animTimer.Stop();
                if (Visible) Hide();
                return;
            }

            RenderCard();
            if (Math.Abs(_alpha - _targetAlpha) < 0.001f)
            {
                _alpha = _targetAlpha;
                _animTimer.Stop();
            }
        }

        private void RenderCard()
        {
            if (IsDisposed || !IsHandleCreated || _info == null) return;
            EnsureFonts();

            int padX = ScalePx(13, _dpiScale);
            int padY = ScalePx(10, _dpiScale);
            int minW = ScalePx(196, _dpiScale);
            int maxW = ScalePx(308, _dpiScale);
            int textMaxW = maxW - 2 * padX;

            bool hasSummary = !string.IsNullOrEmpty(_info.SummaryLine);
            bool hasModified = !string.IsNullOrEmpty(_info.ModifiedLine);

            float titleW;
            int titleH;
            int summaryH = hasSummary ? ScalePx(18, _dpiScale) : 0;
            int modifiedH = hasModified ? ScalePx(18, _dpiScale) : 0;

            using (Bitmap tmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (Graphics mg = Graphics.FromImage(tmp))
            using (StringFormat measureFmt = new StringFormat())
            {
                mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                measureFmt.Trimming = StringTrimming.EllipsisCharacter;
                SizeF measured = mg.MeasureString(_info.Title ?? string.Empty, _titleFont, new SizeF(textMaxW, ScalePx(52, _dpiScale)), measureFmt);
                titleW = measured.Width;
                titleH = Math.Max(ScalePx(18, _dpiScale), (int)Math.Ceiling(measured.Height));

                if (hasSummary)
                {
                    titleW = Math.Max(titleW, mg.MeasureString(_info.SummaryLine, _metaFont).Width);
                }
                if (hasModified)
                {
                    titleW = Math.Max(titleW, mg.MeasureString(_info.ModifiedLine, _metaFont).Width);
                }
            }

            int cardW = Math.Max(minW, Math.Min(maxW, (int)Math.Ceiling(titleW) + 2 * padX + 4));
            int gapAfterTitle = (hasSummary || hasModified) ? ScalePx(5, _dpiScale) : 0;
            int gapBetweenMeta = (hasSummary && hasModified) ? ScalePx(2, _dpiScale) : 0;
            int cardH = padY * 2 + titleH + gapAfterTitle + summaryH + gapBetweenMeta + modifiedH;

            Rectangle rc = ComputeCardRect(_anchorSlotScreen, _screenBounds, new Size(cardW, cardH), _dpiScale);
            float eased = UiEffects.EaseOutCubic(_alpha);
            int floatOffset = (int)Math.Round((1f - eased) * ScalePx(5, _dpiScale));
            byte masterAlpha = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(eased * 246f)));

            using (Bitmap bmp = new Bitmap(cardW, cardH, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(0, 0, 0, 0));

                RectangleF bgRect = new RectangleF(0.5f, 0.5f, cardW - 1f, cardH - 1f);
                float radius = ScalePx(12, _dpiScale);
                using (GraphicsPath path = UiEffects.CreateRoundedRect(bgRect, radius))
                {
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        new Rectangle(0, 0, cardW, cardH),
                        Color.FromArgb(234, 34, 38, 50),
                        Color.FromArgb(238, 20, 23, 32),
                        LinearGradientMode.Vertical))
                    {
                        g.FillPath(bgBrush, path);
                    }
                    using (Pen borderPen = new Pen(Color.FromArgb(72, 255, 255, 255), 1f))
                    {
                        g.DrawPath(borderPen, path);
                    }
                }

                int curY = padY;
                using (StringFormat titleFmt = new StringFormat())
                using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(250, 248, 250, 255)))
                {
                    titleFmt.Trimming = StringTrimming.EllipsisCharacter;
                    RectangleF tRect = new RectangleF(padX, curY, cardW - 2 * padX, titleH + 2);
                    g.DrawString(_info.Title ?? string.Empty, _titleFont, titleBrush, tRect, titleFmt);
                }
                curY += titleH + gapAfterTitle;

                using (SolidBrush metaBrush = new SolidBrush(Color.FromArgb(215, 192, 202, 224)))
                {
                    if (hasSummary)
                    {
                        g.DrawString(_info.SummaryLine, _metaFont, metaBrush, new PointF(padX, curY));
                        curY += summaryH + gapBetweenMeta;
                    }
                    if (hasModified)
                    {
                        g.DrawString(_info.ModifiedLine, _metaFont, metaBrush, new PointF(padX, curY));
                    }
                }

                ShellInterop.UpdateLayeredForm(Handle, bmp, rc.X, rc.Y + floatOffset, masterAlpha);
            }
            ShellInterop.EnsureTopMostNoActivate(Handle);
        }
    }
}
