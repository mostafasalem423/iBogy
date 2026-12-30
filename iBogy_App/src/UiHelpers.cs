using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace iBogy
{
    internal static class UiHelpers
    {
        private static readonly object _fontLock = new object();
        private static readonly Dictionary<string, Font> _fontCache = new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);

        private static Font GetCachedFont(string family, float pt, FontStyle style)
        {
            string key = family + "|" + pt.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)style);
            lock (_fontLock)
            {
                Font f;
                if (_fontCache.TryGetValue(key, out f) && f != null) return f;
                f = new Font(family, pt, style);
                _fontCache[key] = f;
                return f;
            }
        }

        public static Font FontRegular(float pt) { return GetCachedFont("Segoe UI", pt, FontStyle.Regular); }
        public static Font FontSemibold(float pt) { return GetCachedFont("Segoe UI Semibold", pt, FontStyle.Bold); }

        public static Button MakeFlatButton(string text, int x, int y, int w, int h, Color bg, bool dark, bool ar, float fontPt = 8.8f, bool bold = true)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = bold ? FontSemibold(fontPt) : FontRegular(fontPt),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = dark ? Color.FromArgb(40, 44, 54) : Color.FromArgb(220, 224, 232);
                Color bdr = dark ? Color.FromArgb(62, 68, 82) : Color.FromArgb(192, 198, 210);
                Color txt = dark ? Color.FromArgb(154, 162, 178) : Color.FromArgb(112, 120, 134);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                using (SolidBrush tb = new SolidBrush(txt))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (ar) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    e.Graphics.DrawString(b.Text, b.Font, tb, b.ClientRectangle, sf);
                }
            };
            return b;
        }

        public static void ClearImageListSafe(ImageList il)
        {
            if (il == null) return;
            try
            {
                List<Image> old = new List<Image>();
                foreach (Image img in il.Images) old.Add(img);
                il.Images.Clear();
                foreach (Image img in old) { try { img.Dispose(); } catch { } }
            }
            catch { }
        }

        public static void DisposeImageListSafe(ref ImageList il)
        {
            if (il == null) return;
            ImageList tmp = il;
            il = null;
            ClearImageListSafe(tmp);
            try { tmp.Dispose(); } catch { }
        }
    }
}
