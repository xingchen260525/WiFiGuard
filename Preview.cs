using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 仅用于出方案草图：按真实 WinForms 渲染出图，确认风格后再改正式界面
static class Pv
{
    public static Color Bg = Color.FromArgb(246, 248, 251);
    public static Color Card = Color.White;
    public static Color Blue = Color.FromArgb(37, 99, 235);
    public static Color BlueSoft = Color.FromArgb(232, 238, 251);
    public static Color Ink = Color.FromArgb(17, 24, 39);
    public static Color Sub = Color.FromArgb(107, 114, 128);
    public static Color Faint = Color.FromArgb(156, 163, 175);
    public static Color Green = Color.FromArgb(16, 185, 129);
    public static Color Orange = Color.FromArgb(217, 119, 6);

    public static Font F(float s, bool bold)
    {
        return new Font("Microsoft YaHei UI", s, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    public static Label L(Control parent, string text, int x, int y, float size, bool bold, Color c)
    {
        Label l = new Label();
        l.Text = text;
        l.Font = F(size, bold);
        l.ForeColor = c;
        l.AutoSize = true;
        l.BackColor = Color.Transparent;
        l.Location = new Point(x, y);
        parent.Controls.Add(l);
        return l;
    }
}

class RCard : Panel
{
    public int Radius = 14;
    public Color Fill = Color.White;
    public Color Line = Color.FromArgb(234, 238, 244);

    public RCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Round(r, Radius))
        {
            using (SolidBrush b = new SolidBrush(Fill)) e.Graphics.FillPath(b, p);
            using (Pen pen = new Pen(Line)) e.Graphics.DrawPath(pen, p);
        }
    }

    public static GraphicsPath Round(Rectangle r, int rad)
    {
        int d = rad * 2;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

class PvToggle : Control
{
    public bool On = true;
    public PvToggle()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color back = On ? Pv.Blue : Color.FromArgb(203, 213, 225);
        int h = Height - 6;
        using (SolidBrush b = new SolidBrush(back))
            e.Graphics.FillPath(b, RCard.Round(new Rectangle(0, 3, Width - 1, h), h / 2));
        int d = h - 6;
        int x = On ? (Width - d - 6) : 6;
        using (SolidBrush w = new SolidBrush(Color.White)) e.Graphics.FillEllipse(w, x, 6, d, d);
    }
}

class PvBtn : Button
{
    public PvBtn(string t, bool primary, int w, int h)
    {
        Text = t;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = primary ? Pv.Blue : Pv.BlueSoft;
        ForeColor = primary ? Color.White : Pv.Blue;
        Font = Pv.F(9.5f, false);
        Size = new Size(w, h);
        Cursor = Cursors.Hand;
    }
}

class MainPreview : Form
{
    public MainPreview()
    {
        ClientSize = new Size(960, 704);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Pv.Bg;
        Font = Pv.F(9.5f, false);
        DoubleBuffered = true;

        Pv.L(this, "WiFiGuard", 26, 22, 14f, true, Pv.Blue);
        Pv.L(this, "连上指定网络时，让选中的程序断网", 26, 54, 9f, false, Pv.Sub);
        Pv.L(this, "—", 890, 26, 11f, false, Pv.Faint);
        Pv.L(this, "×", 924, 24, 12f, false, Pv.Faint);

        // 结论
        RCard now = new RCard();
        now.Location = new Point(22, 86);
        now.Size = new Size(916, 150);
        Controls.Add(now);

        Panel dot = new Panel();
        dot.Size = new Size(12, 12);
        dot.Location = new Point(28, 34);
        dot.BackColor = Pv.Orange;
        now.Controls.Add(dot);

        Pv.L(now, "当前状态", 50, 28, 8.5f, false, Pv.Faint);
        Pv.L(now, "现在：nano.exe 连不上网", 50, 50, 18f, true, Pv.Ink);
        Pv.L(now, "网络：SIAS-STU（符合触发条件）", 52, 92, 9.5f, false, Pv.Sub);
        Pv.L(now, "范围：只在这 1 个网络下生效，连别的网络照常上网", 52, 116, 9.5f, false, Pv.Sub);

        // 三个入口
        RCard t1 = Tile("拦截", 22, 258);
        Pv.L(t1, "总开关", 22, 44, 11f, true, Pv.Ink);
        Pv.L(t1, "关掉就完全放行", 22, 70, 9f, false, Pv.Sub);
        PvToggle tg = new PvToggle();
        tg.On = true;
        tg.Location = new Point(228, 44);
        tg.Size = new Size(46, 26);
        t1.Controls.Add(tg);

        RCard t2 = Tile("受管程序", 333, 258);
        Pv.L(t2, "1 个程序", 22, 44, 11f, true, Pv.Ink);
        Pv.L(t2, "nano.exe", 22, 70, 9f, false, Pv.Sub);
        Pv.L(t2, "管理 ›", 228, 74, 9f, false, Pv.Blue);

        RCard t3 = Tile("触发网络", 644, 258);
        Pv.L(t3, "SIAS-STU", 22, 44, 11f, true, Pv.Ink);
        Pv.L(t3, "1 个网络", 22, 70, 9f, false, Pv.Sub);
        Pv.L(t3, "管理 ›", 228, 74, 9f, false, Pv.Blue);

        // 检查清单
        RCard ck = new RCard();
        ck.Location = new Point(22, 396);
        ck.Size = new Size(916, 112);
        ck.Fill = Color.FromArgb(250, 251, 253);
        Controls.Add(ck);
        Pv.L(ck, "还差一步就能用了", 24, 18, 11f, true, Pv.Ink);
        Pv.L(ck, "✓  已选要拦的程序", 26, 52, 9.5f, false, Pv.Sub);
        Pv.L(ck, "✓  已选触发网络", 26, 78, 9.5f, false, Pv.Sub);
        Pv.L(ck, "○  连一次校园网，让程序记住这个网络", 250, 52, 9.5f, false, Pv.Ink);
        Pv.L(ck, "✓  做过一次自检", 250, 78, 9.5f, false, Pv.Sub);

        // 工具
        PvBtn b1 = new PvBtn("一键自检", true, 118, 40);
        b1.Location = new Point(22, 526);
        Controls.Add(b1);
        PvBtn b2 = new PvBtn("查看记录", false, 108, 40);
        b2.Location = new Point(150, 526);
        Controls.Add(b2);
        PvBtn b3 = new PvBtn("设置", false, 88, 40);
        b3.Location = new Point(268, 526);
        Controls.Add(b3);
        PvBtn b4 = new PvBtn("最小化到托盘", false, 148, 40);
        b4.Location = new Point(790, 526);
        Controls.Add(b4);

        Pv.L(this, "只作用于勾选的程序，不关网卡、不影响其他软件上网", 24, 584, 8.5f, false, Pv.Faint);

        // 列表页示意
        Pv.L(this, "点「管理」后进入的列表页（示意）", 24, 616, 9f, false, Pv.Faint);
        RCard list = new RCard();
        list.Location = new Point(22, 642);
        list.Size = new Size(916, 46);
        Controls.Add(list);
        Pv.L(list, "‹ 返回", 22, 13, 9.5f, false, Pv.Blue);
        Pv.L(list, "nano.exe", 110, 12, 9.5f, true, Pv.Ink);
        Pv.L(list, "D:\\Program Files\\Nano\\nano.exe", 210, 13, 9f, false, Pv.Faint);
        Pv.L(list, "移除", 846, 13, 9f, false, Pv.Blue);
    }

    RCard Tile(string title, int x, int y)
    {
        RCard c = new RCard();
        c.Location = new Point(x, y);
        c.Size = new Size(292, 118);
        Controls.Add(c);
        Pv.L(c, title, 22, 18, 8.5f, false, Pv.Faint);
        return c;
    }
}

class SetupPreview : Form
{
    public SetupPreview()
    {
        ClientSize = new Size(520, 470);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Pv.Bg;
        Font = Pv.F(9.5f, false);

        Pv.L(this, "WiFiGuard", 28, 26, 17f, true, Pv.Blue);
        Pv.L(this, "连上指定网络时，让选中的程序断网", 30, 68, 9.5f, false, Pv.Sub);
        Pv.L(this, "安装 · 第 1 步，共 2 步", 330, 34, 8.5f, false, Pv.Faint);

        RCard card = new RCard();
        card.Location = new Point(26, 102);
        card.Size = new Size(468, 226);
        Controls.Add(card);

        Pv.L(card, "安装会做这三件事", 22, 18, 10.5f, true, Pv.Ink);
        Pv.L(card, "1", 22, 52, 9f, true, Pv.Blue);
        Pv.L(card, "把程序装到 C:\\ProgramData\\WiFiGuard", 44, 51, 9.5f, false, Pv.Ink);
        Pv.L(card, "2", 22, 82, 9f, true, Pv.Blue);
        Pv.L(card, "注册开机自启，登录后静默运行在托盘", 44, 81, 9.5f, false, Pv.Ink);
        Pv.L(card, "3", 22, 112, 9f, true, Pv.Blue);
        Pv.L(card, "装完直接打开，带你做三步设置", 44, 111, 9.5f, false, Pv.Ink);

        CheckBox boot = new CheckBox();
        boot.Text = "开机自动启动（推荐）";
        boot.Checked = true;
        boot.Font = Pv.F(9.5f, false);
        boot.ForeColor = Pv.Ink;
        boot.BackColor = Color.Transparent;
        boot.AutoSize = true;
        boot.Location = new Point(22, 150);
        card.Controls.Add(boot);

        Pv.L(card, "出现蓝色安全提醒：点「更多信息」→「仍要运行」", 22, 184, 8.5f, false, Pv.Orange);

        Pv.L(this, "需要管理员权限，安装时会弹一次系统确认", 28, 340, 8.5f, false, Pv.Faint);
        Pv.L(this, "装完可选「先自己看看」或「带我设置一下」（直接进向导）", 28, 372, 8.5f, false, Pv.Faint);

        PvBtn go = new PvBtn("开始安装", true, 120, 42);
        go.Location = new Point(270, 402);
        Controls.Add(go);
        PvBtn no = new PvBtn("取消", false, 96, 42);
        no.Location = new Point(398, 402);
        Controls.Add(no);
    }
}

public static class PreviewEntry
{
    public static void Render(string what, string png)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Form f = what == "setup" ? (Form)new SetupPreview() : new MainPreview();
        f.Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(600);
        Application.DoEvents();
        using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
        {
            f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        }
        f.Close();
    }
}