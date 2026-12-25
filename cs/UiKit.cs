using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NcmTool
{
    /// <summary>轻量 UI 工具：圆角路径、圆角裁剪</summary>
    public static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(245, 245, 247);
        public static readonly Color Card = Color.White;
        public static readonly Color Line = Color.FromArgb(229, 229, 234);
        public static readonly Color Ink = Color.FromArgb(29, 29, 31);
        public static readonly Color Sub = Color.FromArgb(134, 134, 139);
        public static readonly Color Accent = Color.FromArgb(0, 113, 227);
        public static readonly Color AccentHover = Color.FromArgb(0, 122, 255);

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;
            int d = radius * 2;
            if (d <= 0)
            {
                p.AddRectangle(r);
                return p;
            }
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void SetRoundRegion(Control c, int radius)
        {
            if (c == null || c.Width <= 0 || c.Height <= 0) return;
            using (var p = Round(new Rectangle(0, 0, c.Width, c.Height), radius))
            {
                var old = c.Region;
                c.Region = new Region(p);
                if (old != null) old.Dispose();
            }
        }
    }

    /// <summary>圆角扁平按钮</summary>
    public class RoundButton : Button
    {
        public int Radius = 9;
        public Color Fill = Color.White;
        public Color FillHover = Color.FromArgb(250, 250, 252);
        public Color FillDown = Color.FromArgb(238, 238, 242);
        public Color Border = Color.FromArgb(214, 214, 219);
        public Color TextColor = Color.FromArgb(29, 29, 31);

        bool hover, down;

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Ui.Bg;
            Font = new Font("Microsoft YaHei UI", 9F);
            Cursor = Cursors.Hand;
            Height = 34;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Bg);

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill;
            Color border;
            Color text;
            if (!Enabled)
            {
                fill = Color.FromArgb(246, 246, 248);
                border = Color.FromArgb(232, 232, 237);
                text = Color.FromArgb(180, 180, 185);
            }
            else
            {
                fill = down ? FillDown : (hover ? FillHover : Fill);
                border = Border;
                text = TextColor;
            }
            using (var path = Ui.Round(r, Radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>白色圆角卡片容器</summary>
    public class CardPanel : Panel
    {
        public int Radius = 12;
        public bool ShowBorder = true;
        public Color FillColor = Color.White;
        public Color BorderColor = Color.FromArgb(229, 229, 234);

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Bg;
            Padding = new Padding(1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, Radius))
            {
                using (var b = new SolidBrush(FillColor)) g.FillPath(b, path);
                if (ShowBorder)
                {
                    using (var p = new Pen(BorderColor)) g.DrawPath(p, path);
                }
            }
        }
    }

    /// <summary>细圆角进度条</summary>
    public class SlimBar : Control
    {
        int max = 1;
        int val = 0;

        public Color Track = Color.FromArgb(232, 232, 237);
        public Color BarColor = Color.FromArgb(0, 113, 227);

        public SlimBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Bg;
            Height = 6;
        }

        public int Maximum
        {
            get { return max; }
            set
            {
                int v = value < 1 ? 1 : value;
                if (v == max) return;
                max = v;
                if (val > max) val = max;
                Invalidate();
            }
        }

        public int Value
        {
            get { return val; }
            set
            {
                int v = value;
                if (v < 0) v = 0;
                if (v > max) v = max;
                if (v == val) return;
                val = v;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            int h = Height;
            if (h < 2) return;
            var track = new Rectangle(0, 0, Width - 1, h - 1);
            using (var path = Ui.Round(track, h / 2))
            using (var b = new SolidBrush(Track)) g.FillPath(b, path);
            if (val <= 0) return;
            int w = (int)Math.Round((Width - 1) * (double)val / max);
            if (w < h) w = h;
            if (w > Width - 1) w = Width - 1;
            var fill = new Rectangle(0, 0, w, h - 1);
            using (var path = Ui.Round(fill, h / 2))
            using (var b = new SolidBrush(BarColor)) g.FillPath(b, path);
        }
    }
}
