using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DesktopBar
{
    public static class UiEffects
    {
        public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0.5f || bounds.Height <= 0.5f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float maxR = Math.Min(bounds.Width, bounds.Height) * 0.5f;
            float r = Math.Max(0f, Math.Min(radius, maxR));
            if (r <= 0.5f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float d = r * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static float Approach(float current, float target, float maxDelta)
        {
            if (maxDelta <= 0f) return current;
            if (current < target) return Math.Min(target, current + maxDelta);
            if (current > target) return Math.Max(target, current - maxDelta);
            return target;
        }

        public static void DrawShadowedLabel(Graphics g, string text, Font font, RectangleF rect, float textAlpha)
        {
            if (g == null || font == null || string.IsNullOrEmpty(text)) return;
            int alpha = Math.Max(0, Math.Min(255, (int)Math.Round(textAlpha * 255f)));
            if (alpha <= 2) return;

            TextRenderingHint prevHint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            try
            {
                using (StringFormat fmt = new StringFormat(StringFormatFlags.NoWrap))
                {
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    fmt.Trimming = StringTrimming.EllipsisCharacter;

                    RectangleF shadowRect = new RectangleF(rect.X + 0.8f, rect.Y + 1.0f, rect.Width, rect.Height);
                    int shadowA = Math.Max(0, Math.Min(210, (int)Math.Round(alpha * 0.72)));
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(shadowA, 8, 10, 16)))
                    {
                        g.DrawString(text, font, shadowBrush, shadowRect, fmt);
                    }

                    using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(alpha, 246, 248, 255)))
                    {
                        g.DrawString(text, font, textBrush, rect, fmt);
                    }
                }
            }
            finally
            {
                g.TextRenderingHint = prevHint;
            }
        }
    }
}
