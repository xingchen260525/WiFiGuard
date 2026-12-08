using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 统一的配色和控件外观（主程序与安装程序共用）
static class Ui
{
    public static readonly Color Bg = Color.FromArgb(245, 246, 248);
    public static readonly Color Card = Color.White;
    public static readonly Color Line = Color.FromArgb(229, 231, 235);
    public static readonly Color Ink = Color.FromArgb(17, 24, 39);
    public static readonly Color Body = Color.FromArgb(75, 85, 99);
    public static readonly Color Faint = Color.FromArgb(152, 160, 172);
    public static readonly Color Primary = Color.FromArgb(37, 99, 235);
    public static readonly Color Soft = Color.FromArgb(236, 241, 252);
    public static readonly Color Hover = Color.FromArgb(247, 249, 252);
    public static readonly Color Warn = Color.FromArgb(196, 126, 12);
    public static readonly Color Danger = Color.FromArgb(198, 58, 58);
    public static readonly Color Ok = Color.FromArgb(13, 148, 108);

    public static Font F(float pt, bool bold)
    {
        return new Font("Microsoft YaHei UI", pt, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    public static GraphicsPath Round(Rectangle r, int rad)
    {
        GraphicsPath p = new GraphicsPath();
        int d = rad * 2;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Dark(Color c)
    {
        return Color.FromArgb(Math.Max(0, (int)(c.R * 0.86)), Math.Max(0, (int)(c.G * 0.86)), Math.Max(0, (int)(c.B * 0.86)));
    }

    // 一行浅色文字
    public static Label Lt(Control parent, string text, float pt, bool bold, Color c, int x, int y)
    {
        Label l = new Label();
        l.Text = text;
        l.Font = F(pt, bold);
        l.ForeColor = c;
        l.AutoSize = true;
        l.BackColor = Color.Transparent;
        l.Location = new Point(x, y);
        parent.Controls.Add(l);
        return l;
    }

    // 可点击的文字链接（返回 Label，调用方自己挂 Click）
    public static Label Link(Control parent, string text, int x, int y)
    {
        Label l = Lt(parent, text, 9f, false, Primary, x, y);
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.ForeColor = Color.FromArgb(20, 70, 190); };
        l.MouseLeave += delegate { l.ForeColor = Primary; };
        return l;
    }
}

// 扁平按钮：圆角、有 hover / 按下两种反馈，比系统 Button 干净
class UiBtn : Control, IButtonControl
{
    public int Radius = 8;
    public bool PrimaryStyle = false;   // 实心蓝底
    public bool DangerStyle = false;    // 实心红字（浅底）
    DialogResult _dr = DialogResult.None;
    bool hover, down;

    public UiBtn(string text)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = text;
        Font = Ui.F(9.5f, false);
        Cursor = Cursors.Hand;
        Size = new Size(110, 40);
        BackColor = Ui.Card;
        Click += delegate
        {
            if (DialogResult == DialogResult.None) return;
            Form f = FindForm();
            if (f != null) f.DialogResult = DialogResult;
            if (f != null) f.Close();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent == null ? Ui.Card : Parent.BackColor);

        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

        Color face, text, border;
        if (PrimaryStyle)
        {
            face = down ? Color.FromArgb(24, 72, 186) : (hover ? Color.FromArgb(30, 88, 220) : Ui.Primary);
            text = Color.White;
            border = face;
        }
        else if (DangerStyle)
        {
            face = down ? Color.FromArgb(250, 226, 226) : (hover ? Color.FromArgb(253, 236, 236) : Color.FromArgb(252, 242, 242));
            text = Ui.Danger;
            border = Color.FromArgb(244, 214, 214);
        }
        else
        {
            face = down ? Color.FromArgb(232, 236, 243) : (hover ? Color.FromArgb(246, 248, 252) : Ui.Card);
            text = Ui.Body;
            border = Ui.Line;
        }
        if (!Enabled)
        {
            face = Color.FromArgb(246, 247, 249);
            text = Color.FromArgb(176, 182, 190);
            border = Color.FromArgb(232, 234, 238);
        }

        using (GraphicsPath p = Ui.Round(r, Radius))
        {
            using (SolidBrush b = new SolidBrush(face)) g.FillPath(b, p);
            using (Pen pen = new Pen(border)) g.DrawPath(pen, p);
        }

        TextRenderer.DrawText(g, Text, Font, r, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    // IButtonControl：让窗体的 AcceptButton / CancelButton 能接管回车和 Esc
    public DialogResult DialogResult
    {
        get { return _dr; }
        set { _dr = value; }
    }

    public void NotifyDefault(bool value) { }

    public void PerformClick() { OnClick(EventArgs.Empty); }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
}

// 白色圆角卡片
class UiCard : Panel
{
    public int Radius = 12;
    public bool Outline = true;

    public UiCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Ui.Round(r, Radius))
        {
            using (SolidBrush b = new SolidBrush(Ui.Card)) g.FillPath(b, p);
            if (Outline) using (Pen pen = new Pen(Ui.Line)) g.DrawPath(pen, p);
        }
    }
}

// 圆角勾选框（自绘，避免系统主题在 125% 缩放下画歪）
static class Box
{
    public static void Draw(Graphics g, Rectangle r, bool on, bool enabled)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color c = on ? Ui.Primary : Color.FromArgb(203, 210, 220);
        if (!enabled) c = Color.FromArgb(220, 224, 230);
        using (GraphicsPath p = Ui.Round(r, 4))
        {
            using (SolidBrush b = new SolidBrush(on ? c : Color.White)) g.FillPath(b, p);
            using (Pen pen = new Pen(c, 1.4f)) g.DrawPath(pen, p);
        }
        if (on)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen pen = new Pen(Color.White, 1.8f))
                g.DrawLines(pen, new PointF[] {
                    new PointF(cx - 3.2f, cy + 0.2f),
                    new PointF(cx - 1.0f, cy + 2.6f),
                    new PointF(cx + 3.4f, cy - 2.6f) });
        }
    }
}

// 圆形状态点
class UiDot : Control
{
    public UiDot()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(12, 12);
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent == null ? Ui.Card : Parent.BackColor);
        using (SolidBrush b = new SolidBrush(ForeColor))
            e.Graphics.FillEllipse(b, 1, 1, Width - 2, Height - 2);
    }
}
/// <summary>胶囊形开关，接口与 CheckBox 的 Checked/CheckedChanged 一致</summary>
class ToggleSwitch : Control
{
    public Color OnColor = Color.FromArgb(37, 99, 235);
    public Color OffColor = Color.FromArgb(203, 213, 225);

    private bool _checked;
    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get { return _checked; }
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(52, 28);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Ui.Round(track, Height / 2))
        using (SolidBrush b = new SolidBrush(_checked ? OnColor : OffColor))
        {
            g.FillPath(b, p);
        }
        int d = Height - 8;
        int x = _checked ? (Width - d - 4) : 4;
        using (SolidBrush wb = new SolidBrush(Color.White)) g.FillEllipse(wb, x, 4, d, d);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Checked = !Checked;
    }
}

