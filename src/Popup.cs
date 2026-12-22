using System;
using System.Drawing;
using System.Windows.Forms;

namespace HeadphoneToggle
{
    // The small message above the taskbar. It never takes the focus or a click.
    public sealed class Popup : Form
    {
        readonly Timer timer = new Timer();
        readonly float scale;
        readonly Font titleFont, detailFont;
        Role role;
        string title = "", detail = "";
        int ticks;

        const int ShowTicks = 70, FadeTicks = 12;   // 25 ms each

        public Popup()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            titleFont = new Font("Segoe UI", 15f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            detailFont = new Font("Segoe UI", 12.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(32, 32, 32);
            DoubleBuffered = true;
            TopMost = true;
            Text = "HeadphoneToggle popup";
            timer.Interval = 25;
            timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                // no activation, tool window, topmost, click-through
                p.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x20;
                return p;
            }
        }

        public void Display(Role newRole, string newTitle, string newDetail)
        {
            role = newRole;
            title = newTitle;
            detail = newDetail;
            Size = Measure();
            using (System.Drawing.Drawing2D.GraphicsPath p =
                Icons.Round(new RectangleF(0, 0, Width, Height), 10 * scale)) Region = new Region(p);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - S(28));
            ticks = 0;
            Opacity = 0.97;
            Invalidate();
            if (!Visible) Show();
            timer.Start();
        }

        void Tick()
        {
            ticks++;
            if (ticks > ShowTicks) Opacity = Math.Max(0, 0.97 * (1 - (ticks - ShowTicks) / (double)FadeTicks));
            if (ticks < ShowTicks + FadeTicks) return;
            timer.Stop();
            Hide();
            if (Finished != null) Finished(this, EventArgs.Empty);
        }

        public event EventHandler Finished;

        Size Measure()
        {
            int text = Math.Max(TextRenderer.MeasureText(title, titleFont).Width,
                TextRenderer.MeasureText(detail, detailFont).Width);
            return new Size(Math.Max(S(220), Math.Min(S(560), S(68) + text + S(16))), S(68));
        }

        int S(int px) { return (int)Math.Round(px * scale); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color accent = role == Role.Ignore ? Color.FromArgb(255, 185, 90) : Color.White;
            Icons.Draw(e.Graphics, role, new RectangleF(S(18), S(19), S(30), S(30)), accent);
            Rectangle line = new Rectangle(S(64), S(13), Width - S(76), S(22));
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(e.Graphics, title, titleFont, line, Color.White, flags);
            line.Offset(0, S(21));
            TextRenderer.DrawText(e.Graphics, detail, detailFont, line, Color.FromArgb(190, 190, 190), flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); titleFont.Dispose(); detailFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
