using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// ---------------- 列表行 ----------------

// 受管程序一行：名字 + 路径 + 右侧「移除」
class AppRow : Panel
{
    static readonly Font FName = Ui.F(10f, true);
    static readonly Font FPath = Ui.F(8.5f, false);

    public string AppPath;
    public event EventHandler RemoveClick;
    bool hover, missing;

    public AppRow(string path, bool missing)
    {
        AppPath = path;
        this.missing = missing;
        Height = 54;
        BackColor = Ui.Card;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        Label n = new Label();
        n.Text = Path.GetFileName(path);
        n.Font = FName;
        n.ForeColor = missing ? Ui.Danger : Ui.Ink;
        n.AutoSize = true;
        n.BackColor = Color.Transparent;
        n.Location = new Point(16, 9);
        Controls.Add(n);

        Label p = new Label();
        p.Text = missing ? path + "    （文件已不存在，这条规则不起作用）" : path;
        p.Font = FPath;
        p.ForeColor = missing ? Ui.Danger : Ui.Faint;
        p.AutoSize = false;
        p.AutoEllipsis = true;
        p.BackColor = Color.Transparent;
        p.Location = new Point(16, 30);
        p.Size = new Size(760, 18);
        Controls.Add(p);

        Label x = new Label();
        x.Text = "移除";
        x.Font = Ui.F(9f, false);
        x.ForeColor = Ui.Primary;
        x.AutoSize = true;
        x.BackColor = Color.Transparent;
        x.Cursor = Cursors.Hand;
        x.Location = new Point(0, 18);
        x.Click += delegate { if (RemoveClick != null) RemoveClick(this, EventArgs.Empty); };
        x.MouseEnter += delegate { x.ForeColor = Color.FromArgb(20, 70, 190); };
        x.MouseLeave += delegate { x.ForeColor = Ui.Primary; };
        Controls.Add(x);
        x.Left = 0;
        xAnchor = x;

        MouseEnter += HoverIn;
        MouseLeave += HoverOut;
        n.MouseEnter += HoverIn; n.MouseLeave += HoverOut;
        p.MouseEnter += HoverIn; p.MouseLeave += HoverOut;
    }

    Label xAnchor;

    void HoverIn(object s, EventArgs e) { hover = true; Invalidate(); }
    void HoverOut(object s, EventArgs e) { hover = false; Invalidate(); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (xAnchor != null) xAnchor.Left = Width - xAnchor.Width - 22;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(hover ? Ui.Hover : Ui.Card);
        using (Pen p = new Pen(Color.FromArgb(243, 244, 247)))
            g.DrawLine(p, 16, Height - 1, Width - 16, Height - 1);
    }
}

// 触发网络一行：勾选框 + 网络名 + 「当前」标记 + 右侧网段
class WifiRow : Control
{
    static readonly Font FTxt = Ui.F(9.5f, false);
    static readonly Font FSub = Ui.F(8f, false);

    public string Ssid;
    public string Subnet;
    public bool Current;
    public bool Checked;
    public bool Wired;          // 有线网络：没有 WiFi 名字，用系统的连接名（以太网）
    public event EventHandler Changed;
    bool hover;

    public WifiRow(string ssid, string subnet, bool current, bool on, bool wired)
    {
        Ssid = ssid;
        Subnet = subnet;
        Current = current;
        Checked = on;
        Wired = wired;
        Height = 44;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Card;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Checked = !Checked;
        Invalidate();
        if (Changed != null) Changed(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(hover ? Ui.Hover : Ui.Card);
        using (Pen p = new Pen(Color.FromArgb(243, 244, 247)))
            g.DrawLine(p, 16, Height - 1, Width - 16, Height - 1);

        Box.Draw(g, new Rectangle(18, (Height - 16) / 2, 16, 16), Checked, true);

        int ty = (Height - 20) / 2;
        int right = 150;
        TextRenderer.DrawText(g, Ssid, FTxt, new Rectangle(48, ty, Width - 48 - right - 70, 20), Ui.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Wired || Current)
        {
            string tagText = Wired ? "有线" : "当前";
            Color tagBg = Wired ? Color.FromArgb(238, 240, 245) : Color.FromArgb(226, 237, 255);
            Color tagInk = Wired ? Ui.Faint : Ui.Primary;
            int w;
            Size sz = TextRenderer.MeasureText(Ssid, FTxt);
            w = Math.Min(sz.Width, Width - 48 - right - 70);
            Rectangle tag = new Rectangle(48 + w + 8, (Height - 17) / 2, 34, 17);
            using (SolidBrush b = new SolidBrush(tagBg)) g.FillRectangle(b, tag);
            TextRenderer.DrawText(g, tagText, FSub, tag, tagInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // 右侧只留「已勾选」提示，不再显示地址段：判定只看网络名
        if (Checked)
            TextRenderer.DrawText(g, "已勾选", FSub, new Rectangle(Width - right, ty + 2, right - 18, 18),
                Ui.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

// ---------------- 主窗口 ----------------

public partial class MainForm : Form
{
    Panel hd, pgMain, pgApps, pgWifi, pgSet, body;

    UiDot dotState;
    Label lBig, lLine1, lLine2;
    Label lAppsCount, lAppsSub, lWifiCount, lWifiSub;
    Label lCheckTitle, lCheck1, lCheck2, lCheck3, lCheck4;
    Label lFootAside, lVer;

    ToggleSwitch chkEnabled, chkBoot, tgWired;
    UiBtn btnSelfTest, btnLog, btnSet, btnHide, btnAddApp, btnRefreshList, btnAddManual,
        btnOpenLog, btnSelfTest2, btnUninstall, btnOpenData;

    Panel appsHost, wifiHost;
    Label lAppsEmpty, lWifiEmpty, lSubBoot;

    NotifyIcon tray;
    System.Windows.Forms.Timer uiTimer;
    bool reallyExit = false;
    bool applyingUi = false;
    string curPage = "main";
    Icon dotGray, dotRed, dotYellow;

    public static bool startGuide = false;

    static Icon MakeDot(Color c)
    {
        using (Bitmap bmp = new Bitmap(16, 16))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, 2, 2, 12, 12);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    public MainForm(bool startHidden)
    {
        Text = "WiFiGuard";
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(960, 700);
        StartPosition = FormStartPosition.CenterScreen;
        Font = Ui.F(9f, false);
        BackColor = Ui.Bg;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;

        dotGray = MakeDot(Color.FromArgb(163, 170, 180));
        dotRed = MakeDot(Color.FromArgb(214, 60, 60));
        dotYellow = MakeDot(Color.FromArgb(226, 160, 40));
        Icon = dotGray;

        BuildHeader();
        body = new Panel();
        body.Location = new Point(0, 64);
        body.Size = new Size(960, 636);
        body.BackColor = Ui.Bg;
        Controls.Add(body);

        BuildMainPage();
        BuildAppsPage();
        BuildWifiPage();
        BuildSetPage();
        ShowPage("main");

        BuildTray();

        uiTimer = new System.Windows.Forms.Timer();
        uiTimer.Interval = 800;
        uiTimer.Tick += delegate { RefreshUi(); };
        uiTimer.Start();

        LoadCfg();
        ApplyCfgToUi();
        RefreshUi();

        StartNetWatcher();

        // 没有管理员权限时不跑守护：改不了防火墙，跑了只会一直失败刷日志
        if (isAdmin)
        {
            Thread w = new Thread(Worker);
            w.IsBackground = true;
            w.Start();
            RepairAutoStart();
        }

        if (startHidden)
        {
            WindowState = FormWindowState.Minimized;
            ShowInTaskbar = false;
            Hide();
        }

        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (!reallyExit) { e.Cancel = true; Hide(); }
        };

        Shown += delegate
        {
            if (snapshotMode) return;
            if (!isAdmin)
            {
                if (MessageBox.Show(this,
                    "现在没有管理员权限，只能看状态，改不了防火墙规则。\n\n要以管理员身份重新打开吗？",
                    "WiFiGuard", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    RestartElevated();
            }
            else if (startGuide || (snap.Apps.Count == 0 && snap.Ssids.Count == 0))
            {
                startGuide = false;
                RunGuide();
            }
        };
    }

    // ---------------- 顶部 ----------------

    void BuildHeader()
    {
        hd = new Panel();
        hd.Location = new Point(0, 0);
        hd.Size = new Size(960, 64);
        hd.BackColor = Ui.Bg;
        Controls.Add(hd);

        Label t = new Label();
        t.Text = "WiFiGuard";
        t.Font = Ui.F(15f, true);
        t.ForeColor = Ui.Primary;
        t.AutoSize = true;
        t.BackColor = Color.Transparent;
        t.Location = new Point(22, 12);
        hd.Controls.Add(t);

        Label s = new Label();
        s.Text = "连上指定网络时，让选中的程序断网";
        s.Font = Ui.F(8.5f, false);
        s.ForeColor = Ui.Faint;
        s.AutoSize = true;
        s.BackColor = Color.Transparent;
        s.Location = new Point(24, 40);
        hd.Controls.Add(s);

        Label min = TitleBtn("—");
        min.Location = new Point(860, 12);
        min.Click += delegate { WindowState = FormWindowState.Minimized; };
        hd.Controls.Add(min);

        Label cls = TitleBtn("×");
        cls.Location = new Point(902, 12);
        cls.Click += delegate { Hide(); };
        hd.Controls.Add(cls);

        Point drag = Point.Empty;
        MouseEventHandler md = delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) drag = e.Location; };
        MouseEventHandler mm = delegate(object o, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Point sc = PointToScreen(e.Location);
                Location = new Point(sc.X - drag.X, sc.Y - drag.Y);
            }
        };
        hd.MouseDown += md; hd.MouseMove += mm;
        t.MouseDown += md; t.MouseMove += mm;
        s.MouseDown += md; s.MouseMove += mm;
    }

    Label TitleBtn(string txt)
    {
        Label l = new Label();
        l.Text = txt;
        l.Size = new Size(36, 30);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Font = Ui.F(10f, false);
        l.ForeColor = Color.FromArgb(120, 128, 140);
        l.BackColor = Color.Transparent;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.ForeColor = Ui.Ink; };
        l.MouseLeave += delegate { l.ForeColor = Color.FromArgb(120, 128, 140); };
        return l;
    }

    // ---------------- 主页面 ----------------

    void BuildMainPage()
    {
        pgMain = NewPage();

        // 状态卡
        UiCard cs = NewCard(16, 6, 928, 150);
        pgMain.Controls.Add(cs);

        dotState = new UiDot();
        dotState.Location = new Point(22, 24);
        dotState.ForeColor = dotGray == null ? Color.Gray : Color.FromArgb(163, 170, 180);
        cs.Controls.Add(dotState);

        Ui.Lt(cs, "当前状态", 8.5f, false, Ui.Faint, 42, 18);

        lBig = new Label();
        lBig.Text = "正在读取…";
        lBig.Font = Ui.F(16.5f, true);
        lBig.ForeColor = Ui.Ink;
        lBig.AutoSize = true;
        lBig.BackColor = Color.Transparent;
        lBig.Location = new Point(42, 44);
        cs.Controls.Add(lBig);

        lLine1 = Ui.Lt(cs, "", 9.5f, false, Ui.Body, 42, 90);
        lLine2 = Ui.Lt(cs, "", 9f, false, Ui.Faint, 42, 116);

        // 三个入口
        UiCard c1 = NewCard(16, 168, 300, 118);
        UiCard c2 = NewCard(330, 168, 300, 118);
        UiCard c3 = NewCard(644, 168, 300, 118);
        pgMain.Controls.Add(c1);
        pgMain.Controls.Add(c2);
        pgMain.Controls.Add(c3);

        Ui.Lt(c1, "拦截", 8.5f, false, Ui.Faint, 20, 14);
        Ui.Lt(c1, "总开关", 12.5f, true, Ui.Ink, 20, 34);
        Ui.Lt(c1, "关掉后所有程序都正常联网", 8.5f, false, Ui.Body, 20, 76);

        chkEnabled = new ToggleSwitch();
        chkEnabled.Size = new Size(48, 26);
        chkEnabled.OnColor = Ui.Primary;
        chkEnabled.OffColor = Color.FromArgb(203, 210, 220);
        chkEnabled.Location = new Point(232, 44);
        chkEnabled.CheckedChanged += delegate { OnEnabledChanged(); };
        c1.Controls.Add(chkEnabled);

        Ui.Lt(c2, "受管程序", 8.5f, false, Ui.Faint, 20, 14);
        lAppsCount = Ui.Lt(c2, "0 个程序", 12.5f, true, Ui.Ink, 20, 34);
        lAppsSub = new Label();
        lAppsSub.Text = "";
        lAppsSub.Font = Ui.F(8.5f, false);
        lAppsSub.ForeColor = Ui.Body;
        lAppsSub.AutoSize = false;
        lAppsSub.AutoEllipsis = true;
        lAppsSub.BackColor = Color.Transparent;
        lAppsSub.Location = new Point(20, 76);
        lAppsSub.Size = new Size(190, 18);
        c2.Controls.Add(lAppsSub);
        Label l2 = Ui.Link(c2, "管理 ›", 240, 86);
        l2.Click += delegate { ShowPage("apps"); };
        ClickCard(c2, "apps");

        Ui.Lt(c3, "触发网络", 8.5f, false, Ui.Faint, 20, 14);
        lWifiCount = Ui.Lt(c3, "未选择", 12.5f, true, Ui.Ink, 20, 34);
        lWifiSub = new Label();
        lWifiSub.Text = "";
        lWifiSub.Font = Ui.F(8.5f, false);
        lWifiSub.ForeColor = Ui.Body;
        lWifiSub.AutoSize = false;
        lWifiSub.AutoEllipsis = true;
        lWifiSub.BackColor = Color.Transparent;
        lWifiSub.Location = new Point(20, 76);
        lWifiSub.Size = new Size(190, 18);
        c3.Controls.Add(lWifiSub);
        Label l3 = Ui.Link(c3, "管理 ›", 240, 86);
        l3.Click += delegate { ShowPage("wifi"); };
        ClickCard(c3, "wifi");

        // 检查清单
        UiCard ck = NewCard(16, 298, 928, 112);
        pgMain.Controls.Add(ck);
        lCheckTitle = Ui.Lt(ck, "还差几步就能用了", 11f, true, Ui.Ink, 22, 12);
        lCheck1 = Ui.Lt(ck, "", 9.5f, false, Ui.Primary, 22, 48);
        lCheck2 = Ui.Lt(ck, "", 9.5f, false, Ui.Primary, 470, 48);
        lCheck3 = Ui.Lt(ck, "", 9.5f, false, Ui.Primary, 22, 78);
        lCheck4 = Ui.Lt(ck, "", 9.5f, false, Ui.Primary, 470, 78);
        lCheck1.Cursor = Cursors.Hand;
        lCheck2.Cursor = Cursors.Hand;
        lCheck3.Cursor = Cursors.Hand;
        lCheck4.Cursor = Cursors.Hand;
        lCheck1.Click += delegate { ShowPage("apps"); };
        lCheck2.Click += delegate { ShowPage("wifi"); };
        lCheck3.Click += delegate { ShowPage("wifi"); };
        lCheck4.Click += delegate { SelfTest(); };

        // 工具行
        btnSelfTest = NewBtn("一键自检", true, 16, 424, 120, 42);
        btnSelfTest.Click += delegate { SelfTest(); };
        pgMain.Controls.Add(btnSelfTest);

        btnLog = NewBtn("查看记录", false, 148, 424, 104, 42);
        btnLog.Click += delegate { OpenLog(); };
        pgMain.Controls.Add(btnLog);

        btnSet = NewBtn("设置", false, 264, 424, 88, 42);
        btnSet.Click += delegate { ShowPage("set"); };
        pgMain.Controls.Add(btnSet);

        btnHide = NewBtn("最小化到托盘", false, 806, 424, 138, 42);
        btnHide.Click += delegate { Hide(); };
        pgMain.Controls.Add(btnHide);

        Ui.Lt(pgMain, "· 只对上面这几个程序生效，不关网卡，也不影响别的软件上网", 9f, false, Ui.Faint, 18, 492);
        Ui.Lt(pgMain, "· 换到别的网络会自动恢复联网，不用手动关", 9f, false, Ui.Faint, 18, 516);

        lFootAside = Ui.Lt(pgMain, "", 8.5f, false, Color.FromArgb(174, 180, 190), 18, 588);
        lVer = new Label();
        lVer.Text = "v2.3";
        lVer.Font = Ui.F(8.5f, false);
        lVer.ForeColor = Color.FromArgb(174, 180, 190);
        lVer.AutoSize = true;
        lVer.BackColor = Color.Transparent;
        lVer.Location = new Point(906, 588);
        pgMain.Controls.Add(lVer);
    }

    void ClickCard(Control card, string page)
    {
        MouseEventHandler h = delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowPage(page); };
        card.MouseUp += h;
    }

    // ---------------- 受管程序页 ----------------

    void BuildAppsPage()
    {
        pgApps = NewPage();
        Header(pgApps, "受管程序", "这些程序在触发网络下连不上网，连别的网络照常");

        UiCard card = NewCard(16, 92, 928, 412);
        pgApps.Controls.Add(card);

        appsHost = new Panel();
        appsHost.Location = new Point(12, 12);
        appsHost.Size = new Size(904, 388);
        appsHost.BackColor = Ui.Card;
        appsHost.AutoScroll = true;
        card.Controls.Add(appsHost);

        lAppsEmpty = new Label();
        lAppsEmpty.AutoSize = false;
        lAppsEmpty.TextAlign = ContentAlignment.MiddleCenter;
        lAppsEmpty.ForeColor = Color.FromArgb(178, 186, 198);
        lAppsEmpty.BackColor = Ui.Card;
        lAppsEmpty.Font = Ui.F(9.5f, false);
        lAppsEmpty.Location = new Point(12, 12);
        lAppsEmpty.Size = new Size(904, 388);
        lAppsEmpty.Text = "还没有添加任何程序\r\n点下面的「添加程序」，选一个 exe 文件";
        lAppsEmpty.Visible = false;
        card.Controls.Add(lAppsEmpty);
        lAppsEmpty.BringToFront();

        btnAddApp = NewBtn("添加程序", true, 16, 520, 120, 42);
        btnAddApp.Click += delegate { AddApps(); };
        pgApps.Controls.Add(btnAddApp);

        Ui.Lt(pgApps, "可以一次多选。浏览器、游戏平台这类程序，建议把它们一起加进来", 9f, false, Ui.Faint, 150, 532);
    }

    // ---------------- 触发网络页 ----------------

    void BuildWifiPage()
    {
        pgWifi = NewPage();
        Header(pgWifi, "触发网络", "连上这些网络才会拦（WiFi、网线都算）");

        UiCard card = NewCard(16, 92, 928, 412);
        pgWifi.Controls.Add(card);

        // 有线没有像 WiFi 那样的“名字”，所以单独给一个总开关：插上就拦
        Ui.Lt(card, "有线网络一律拦", 10.5f, true, Ui.Ink, 20, 12);
        Label wiredSub = Ui.Lt(card, "打开后只要插着网线就触发拦截，不用管连接名叫什么", 8.5f, false, Ui.Faint, 20, 38);
        wiredSub.AutoSize = false;
        wiredSub.Size = new Size(700, 18);

        tgWired = new ToggleSwitch();
        tgWired.Size = new Size(48, 26);
        tgWired.OnColor = Ui.Primary;
        tgWired.OffColor = Color.FromArgb(203, 210, 220);
        tgWired.Location = new Point(858, 16);
        tgWired.CheckedChanged += delegate { OnWiredAnyChanged(); };
        card.Controls.Add(tgWired);

        wifiHost = new Panel();
        wifiHost.Location = new Point(12, 68);
        wifiHost.Size = new Size(904, 332);
        wifiHost.BackColor = Ui.Card;
        wifiHost.AutoScroll = true;
        card.Controls.Add(wifiHost);

        lWifiEmpty = new Label();
        lWifiEmpty.AutoSize = false;
        lWifiEmpty.TextAlign = ContentAlignment.MiddleCenter;
        lWifiEmpty.ForeColor = Color.FromArgb(178, 186, 198);
        lWifiEmpty.BackColor = Ui.Card;
        lWifiEmpty.Font = Ui.F(9.5f, false);
        lWifiEmpty.Location = new Point(12, 68);
        lWifiEmpty.Size = new Size(904, 332);
        lWifiEmpty.Text = "正在读取网络列表…";
        lWifiEmpty.Visible = false;
        card.Controls.Add(lWifiEmpty);

        btnRefreshList = NewBtn("刷新列表", false, 16, 520, 108, 42);
        btnRefreshList.Click += delegate { LoadWifiList(); };
        pgWifi.Controls.Add(btnRefreshList);

        btnAddManual = NewBtn("手动输入", false, 136, 520, 108, 42);
        btnAddManual.Click += delegate { AddWifiManual(); };
        pgWifi.Controls.Add(btnAddManual);

        Ui.Lt(pgWifi, "勾选就生效，不用保存；扫不到的网络用「手动输入」", 9f, false, Ui.Faint, 256, 534);
    }

    // ---------------- 设置页 ----------------

    void BuildSetPage()
    {
        pgSet = NewPage();
        Header(pgSet, "设置", "改完立刻生效，不用重启程序");

        UiCard card = NewCard(16, 92, 928, 292);
        pgSet.Controls.Add(card);

        int y = 0;
        Ui.Lt(card, "启用拦截", 10.5f, true, Ui.Ink, 22, y + 16);
        Ui.Lt(card, "总开关。关掉后所有程序都正常联网", 9f, false, Ui.Faint, 22, y + 40);

        ToggleSwitch tUse = new ToggleSwitch();
        tUse.Size = new Size(48, 26);
        tUse.OnColor = Ui.Primary;
        tUse.OffColor = Color.FromArgb(203, 210, 220);
        tUse.Location = new Point(858, y + 22);
        tUse.CheckedChanged += delegate { OnEnabledChangedFrom(tUse); };
        card.Controls.Add(tUse);
        tgUse = tUse;

        y += 72;
        Sep(card, y);
        Ui.Lt(card, "开机自动启动", 10.5f, true, Ui.Ink, 22, y + 12);
        lSubBoot = Ui.Lt(card, "", 9f, false, Ui.Faint, 22, y + 36);

        ToggleSwitch tBoot = new ToggleSwitch();
        tBoot.Size = new Size(48, 26);
        tBoot.OnColor = Ui.Primary;
        tBoot.OffColor = Color.FromArgb(203, 210, 220);
        tBoot.Location = new Point(858, y + 18);
        tBoot.CheckedChanged += delegate { OnAutoStartChanged(tBoot); };
        card.Controls.Add(tBoot);
        tgBoot = tBoot;

        y += 72;
        Sep(card, y);
        Ui.Lt(card, "运行记录", 10.5f, true, Ui.Ink, 22, y + 12);
        Ui.Lt(card, "每次拦截、切换、自检都写在这里，出问题时给别人看这个", 9f, false, Ui.Faint, 22, y + 36);
        btnOpenLog = NewBtn("打开", false, 792, y + 16, 88, 40);
        btnOpenLog.Click += delegate { OpenLog(); };
        card.Controls.Add(btnOpenLog);
        btnOpenData = NewBtn("配置目录", false, 690, y + 16, 94, 40);
        btnOpenData.Click += delegate { OpenDataDir(); };
        card.Controls.Add(btnOpenData);

        y += 76;
        Ui.Lt(card, "一键自检", 10.5f, true, Ui.Ink, 22, y + 8);
        Ui.Lt(card, "真的拦一次网络请求，确认这台机器的防火墙管用", 9f, false, Ui.Faint, 22, y + 32);
        btnSelfTest2 = NewBtn("开始检查", false, 780, y + 12, 100, 40);
        btnSelfTest2.Click += delegate { SelfTest(); };
        card.Controls.Add(btnSelfTest2);

        // 卸载
        UiCard danger = NewCard(16, 400, 928, 86);
        pgSet.Controls.Add(danger);
        Ui.Lt(danger, "卸载 WiFiGuard", 10.5f, true, Ui.Ink, 22, 18);
        Ui.Lt(danger, "会删掉规则、开机自启和程序文件；你选过的程序、网络会保留，重装后不用重选", 9f, false, Ui.Faint, 22, 44);
        btnUninstall = NewBtn("卸载", false, 816, 22, 88, 42);
        btnUninstall.DangerStyle = true;
        btnUninstall.Click += delegate { Uninstall(); };
        danger.Controls.Add(btnUninstall);

        Ui.Lt(pgSet, "版本 2.3  ·  Windows 桌面版", 8.5f, false, Color.FromArgb(174, 180, 190), 18, 516);
        Label cfgLink = Ui.Link(pgSet, "配置和记录保存在：" + cfgPath, 18, 540);
        cfgLink.Font = Ui.F(8.5f, false);
        cfgLink.Click += delegate { OpenDataDir(); };
    }

    ToggleSwitch tgUse, tgBoot;

    void Sep(Control card, int y)
    {
        Panel p = new Panel();
        p.BackColor = Color.FromArgb(243, 244, 247);
        p.Location = new Point(22, y);
        p.Size = new Size(card.Width - 44, 1);
        card.Controls.Add(p);
    }

    // ---------------- 页面公共 ----------------

    Panel NewPage()
    {
        Panel p = new Panel();
        p.Location = new Point(0, 0);
        p.Size = new Size(960, 636);
        p.BackColor = Ui.Bg;
        p.Visible = false;
        body.Controls.Add(p);
        return p;
    }

    UiCard NewCard(int x, int y, int w, int h)
    {
        UiCard c = new UiCard();
        c.Location = new Point(x, y);
        c.Size = new Size(w, h);
        return c;
    }

    UiBtn NewBtn(string text, bool primary, int x, int y, int w, int h)
    {
        UiBtn b = new UiBtn(text);
        b.PrimaryStyle = primary;
        b.Location = new Point(x, y);
        b.Size = new Size(w, h);
        return b;
    }

    // 子页统一头部：返回 + 标题 + 一句说明
    void Header(Panel page, string title, string desc)
    {
        Label back = Ui.Link(page, "‹ 返回", 16, 8);
        back.Font = Ui.F(9f, false);
        back.Click += delegate { ShowPage("main"); };

        Ui.Lt(page, title, 15f, true, Ui.Ink, 16, 30);
        Ui.Lt(page, desc, 9f, false, Ui.Body, 16, 66);
    }

    // 截图用：直接跳到某一页
    public void SnapPage(string p) { ShowPage(p); Application.DoEvents(); }

    void ShowPage(string p)
    {
        curPage = p;
        pgMain.Visible = (p == "main");
        pgApps.Visible = (p == "apps");
        pgWifi.Visible = (p == "wifi");
        pgSet.Visible = (p == "set");

        if (p == "apps") BuildAppRows();
        if (p == "wifi") LoadWifiList();
        if (p == "set") ApplyCfgToUi();
        RefreshUi();
    }

    // ---------------- 托盘 ----------------

    void BuildTray()
    {
        tray = new NotifyIcon();
        tray.Visible = true;
        tray.Icon = dotGray;
        tray.Text = "WiFiGuard";

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("打开主界面", null, delegate { ShowMain(); });
        menu.Items.Add("快速开始引导", null, delegate { ShowMain(); RunGuide(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("暂停拦截 1 小时", null, delegate { Suppress(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("查看记录", null, delegate { OpenLog(); });
        menu.Items.Add("退出", null, delegate { Quit(); });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowMain(); };
    }

    // ---------------- 数据到界面 ----------------

    // 列表来源（四合一，全部去重）：
    // ① 已勾选的目标网络 ② 当前连接 ③ 系统保存过的 ④ 附近能扫到的
    static List<string> WifiNames()
    {
        List<string> names = new List<string>();

        Cfg c = snap;
        if (c != null) foreach (string s in c.Ssids) if (!names.Contains(s)) names.Add(s);

        try
        {
            string cur = GetCurrentSsid();
            if (cur != null && cur.Length > 0 && !names.Contains(cur)) names.Add(cur);
        }
        catch { }

        string prof = RunNetshText("wlan show profiles");
        foreach (string line in prof.Split('\n'))
        {
            string t = line.Trim();
            if (t.Length == 0) continue;
            int idx = t.LastIndexOf(':');
            if (idx <= 0) continue;
            if (t.Contains("接口") || t.IndexOf("interface", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (t.Contains("组策略") || t.IndexOf("Group policy", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            string v = t.Substring(idx + 1).Trim();
            if (v.Length == 0 || v == "None" || v.StartsWith("<")) continue;
            if (!names.Contains(v)) names.Add(v);
        }

        string nets = RunNetshText("wlan show networks mode=bssid");
        foreach (string line in nets.Split('\n'))
        {
            string t = line.Trim();
            if (t.IndexOf("SSID", StringComparison.OrdinalIgnoreCase) != 0) continue;
            int idx = t.LastIndexOf(':');
            if (idx <= 0) continue;
            string head = t.Substring(4, idx - 4).Trim();
            int dummy;
            if (!int.TryParse(head, out dummy)) continue;
            string v = t.Substring(idx + 1).Trim();
            if (v.Length == 0) continue;
            if (!names.Contains(v)) names.Add(v);
        }
        return names;
    }

    void BuildAppRows()
    {
        if (appsHost == null) return;
        appsHost.SuspendLayout();
        appsHost.Controls.Clear();
        Cfg c = snap;
        int y = 0;
        foreach (string app in c.Apps)
        {
            AppRow row = new AppRow(app, !File.Exists(app));
            row.Width = appsHost.Width - 26;
            row.Location = new Point(0, y);
            row.RemoveClick += delegate(object s, EventArgs e) { RemoveApp(((AppRow)s).AppPath); };
            appsHost.Controls.Add(row);
            y += row.Height;
        }
        lAppsEmpty.Visible = (c.Apps.Count == 0);
        if (lAppsEmpty.Visible) lAppsEmpty.BringToFront();
        appsHost.ResumeLayout();
    }

    void LoadWifiList()
    {
        if (wifiHost == null) return;
        loadingRows = true;
        wifiHost.SuspendLayout();
        wifiHost.Controls.Clear();

        Cfg c = snap;
        List<string> wired = new List<string>();
        try { wired = WiredNames(); } catch { }

        List<string> names = WifiNames();
        // 有线网络排在 WiFi 后面；已经勾过、但现在没插线的「以太网」也要留着，否则取消不了勾
        if (!c.WiredAny) foreach (string w in wired) if (!names.Contains(w)) names.Add(w);
        foreach (string s in c.Ssids)
        {
            bool has = false;
            foreach (string n in names) if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase)) has = true;
            if (!has) names.Add(s);
        }

        int y = 0;
        foreach (string n in names)
        {
            bool on = false;
            foreach (string s in c.Ssids) if (string.Equals(s, n, StringComparison.OrdinalIgnoreCase)) on = true;
            bool isWired = wired.Contains(n);
            WifiRow row = new WifiRow(n, null, isWired, on, isWired);
            row.Width = wifiHost.Width - 26;
            row.Location = new Point(0, y);
            row.Changed += delegate(object s, EventArgs e) { OnWifiRowChanged(); };
            wifiHost.Controls.Add(row);
            y += row.Height;
        }
        lWifiEmpty.Visible = (names.Count == 0);
        if (lWifiEmpty.Visible)
        {
            lWifiEmpty.Text = c.WiredAny
                ? "没读到 WiFi。有线已交给上面的「有线网络一律拦」，不用勾。"
                : "没读到任何网络。插上网线、或打开无线网卡，也可以点「手动输入」自己填名字";
            lWifiEmpty.BringToFront();
        }
        wifiHost.ResumeLayout();
        loadingRows = false;
    }

    bool loadingRows = false;
    DateTime lastBootCheck = DateTime.MinValue;

    void OnWifiRowChanged()
    {
        if (loadingRows) return;
        Cfg c = snap.Clone();
        c.Ssids.Clear();
        foreach (Control ctl in wifiHost.Controls)
        {
            WifiRow r = ctl as WifiRow;
            if (r != null && r.Checked) c.Ssids.Add(r.Ssid);
        }
        snap = c;
        SaveCfg();

        // 正连在勾选的网络上：当场把它的地址段记下来（只用于界面显示）

        // 勾选集合变了，规则里的网段清单和条数都得跟着变。连续点选只重建最后一次，
        // 避免每点一下就把规则拆了重建一遍
        QueueRebuild();
        Log("触发网络已更新：" + (c.Ssids.Count == 0 ? "（空）" : string.Join("、", c.Ssids.ToArray())));
        ApplyCfgToUi();
    }

    // 有线总开关：插着网线就拦，和具体连接名无关
    void OnWiredAnyChanged()
    {
        if (applyingUi) return;
        Cfg c = snap.Clone();
        c.WiredAny = tgWired.Checked;
        snap = c;
        SaveCfg();
        Log("有线一律拦：" + (c.WiredAny ? "开" : "关"));
        QueueRebuild();
        LoadWifiList();
        ApplyCfgToUi();
    }

    System.Windows.Forms.Timer rebuildDebounce;

    // 350ms 内的多次改动合并成一次重建
    void QueueRebuild()
    {
        if (rebuildDebounce == null)
        {
            rebuildDebounce = new System.Windows.Forms.Timer();
            rebuildDebounce.Interval = 350;
            rebuildDebounce.Tick += delegate
            {
                rebuildDebounce.Stop();
                RebuildRules();
                ApplyCfgToUi();
                RefreshUi();
            };
        }
        rebuildDebounce.Stop();
        rebuildDebounce.Start();
    }

    void ApplyCfgToUi()
    {
        Cfg c = snap;
        if (c == null) return;

        applyingUi = true;
        if (chkEnabled != null) chkEnabled.Checked = c.Enabled;
        if (tgUse != null) tgUse.Checked = c.Enabled;
        if (tgBoot != null) tgBoot.Checked = c.AutoStart;
        if (tgWired != null) tgWired.Checked = c.WiredAny;
        applyingUi = false;

        lAppsCount.Text = c.Apps.Count == 0 ? "还没添加" : (c.Apps.Count + " 个程序");
        lAppsSub.Text = c.Apps.Count == 0 ? "点右边「管理」去添加" : FirstNames(c.Apps);
        if (c.Ssids.Count == 0 && !c.WiredAny)
        {
            lWifiCount.Text = "未选择";
            lWifiSub.Text = "点右边「管理」去选择";
        }
        else
        {
            lWifiCount.Text = (c.Ssids.Count == 0 ? "" : c.Ssids.Count + " 个网络")
                + (c.WiredAny ? (c.Ssids.Count == 0 ? "只看有线" : " + 有线") : "");
            string ws = string.Join("、", c.Ssids.ToArray());
            lWifiSub.Text = c.WiredAny ? (ws.Length == 0 ? "插着网线就拦" : ws + "、有线") : ws;
        }

        if (curPage == "apps") BuildAppRows();
    }

    string FirstNames(List<string> apps)
    {
        if (apps == null || apps.Count == 0) return "";
        string a = Path.GetFileName(apps[0]);
        if (apps.Count == 1) return a;
        return a + " 等 " + apps.Count + " 个";
    }

    // ---------------- 勾选 / 开关 ----------------

    void OnEnabledChanged() { OnEnabledChangedFrom(null); }

    void OnEnabledChangedFrom(ToggleSwitch src)
    {
        if (applyingUi || snap == null) return;
        bool on = (src != null) ? src.Checked : chkEnabled.Checked;

        applyingUi = true;
        if (chkEnabled != null && chkEnabled.Checked != on) chkEnabled.Checked = on;
        if (tgUse != null && tgUse.Checked != on) tgUse.Checked = on;
        applyingUi = false;

        Cfg c = snap.Clone();
        c.Enabled = on;
        snap = c;
        SaveCfg();
        // 开关变了就把规则对过去：开着但没有网段时不会建规则（宁可不拦，也不能乱拦）
        SyncRules(true);
        if (!on) stateMsg = "已关闭";
        RefreshUi();
    }

    void OnAutoStartChanged(ToggleSwitch src)
    {
        if (applyingUi || snap == null) return;
        bool want = src.Checked;
        bool ok;
        if (want)
        {
            if (!File.Exists(InstalledExe()))
            {
                MessageBox.Show(this,
                    "开机自启需要程序装在 C:\\ProgramData\\WiFiGuard。\n\n"
                    + "现在是从文件夹直接运行的（绿色模式），所以开不了自启。用安装包装一遍就有了。",
                    "WiFiGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                applyingUi = true;
                src.Checked = false;
                applyingUi = false;
                return;
            }
            ok = AutoStartOn();
        }
        else ok = AutoStartOff();

        Cfg c = snap.Clone();
        c.AutoStart = ok ? want : !want;
        snap = c;
        SaveCfg();
        if (!ok) MessageBox.Show(this, "修改开机自启失败，可能需要管理员权限。", "WiFiGuard",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);

        applyingUi = true;
        src.Checked = c.AutoStart;
        applyingUi = false;
        RefreshUi();
    }

    // ---------------- 程序增删 ----------------

    void AddApps()
    {
        OpenFileDialog dlg = new OpenFileDialog();
        dlg.Multiselect = true;
        dlg.Filter = "程序 (*.exe)|*.exe";
        dlg.Title = "选择要断网的程序";
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        Cfg c = snap.Clone();
        foreach (string f in dlg.FileNames)
        {
            bool exist = false;
            foreach (string a in c.Apps) if (string.Equals(a, f, StringComparison.OrdinalIgnoreCase)) exist = true;
            if (!exist) c.Apps.Add(f);
        }
        snap = c;
        SaveCfg();
        bool ok = RebuildRules();
        ApplyCfgToUi();
        Log("添加程序：" + string.Join("、", dlg.FileNames));
        if (!ok)
            MessageBox.Show(this, "规则没建成功，请确认已经以管理员身份运行。\n检测方法：点主页的「一键自检」。",
                "WiFiGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void RemoveApp(string path)
    {
        Cfg c = snap.Clone();
        c.Apps.RemoveAll(delegate(string s) { return string.Equals(s, path, StringComparison.OrdinalIgnoreCase); });
        snap = c;
        SaveCfg();
        RebuildRules();
        ApplyCfgToUi();
        Log("移除程序：" + path);
    }

    void AddWifiManual()
    {
        string name = PromptSsid();
        if (name == null || name.Length == 0) return;

        Cfg c = snap.Clone();
        bool has = false;
        foreach (string s in c.Ssids) if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) has = true;
        if (!has) c.Ssids.Add(name);
        snap = c;
        SaveCfg();
        LoadWifiList();
        QueueRebuild();
        ApplyCfgToUi();
        Log("手动添加触发网络：" + name);
        RefreshUi();
    }

    string PromptSsid()
    {
        using (Form f = new Form())
        {
            f.Text = "手动输入网络名";
            f.ClientSize = new Size(420, 190);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Ui.Bg;
            f.Font = Ui.F(9f, false);

            Ui.Lt(f, "输入网络名字（和手机上看到的一字不差）：", 9.5f, false, Ui.Ink, 20, 20);

            TextBox tb = new TextBox();
            tb.Location = new Point(20, 50);
            tb.Size = new Size(380, 26);
            tb.Font = Ui.F(10f, false);
            f.Controls.Add(tb);

            Ui.Lt(f, "校园网不在附近、列表里看不到时，用这个方法先加进来", 8.5f, false, Ui.Faint, 20, 88);

            UiBtn ok = new UiBtn("添加");
            ok.PrimaryStyle = true;
            ok.Location = new Point(196, 128);
            ok.Size = new Size(96, 38);
            ok.DialogResult = DialogResult.OK;
            f.Controls.Add(ok);

            UiBtn no = new UiBtn("取消");
            no.Location = new Point(304, 128);
            no.Size = new Size(96, 38);
            no.DialogResult = DialogResult.Cancel;
            f.Controls.Add(no);

            f.AcceptButton = ok;
            f.CancelButton = no;
            if (f.ShowDialog(this) != DialogResult.OK) return null;
            return tb.Text.Trim();
        }
    }

    // ---------------- 自检 ----------------

    int ProbeOnce(string exe, string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                if (!p.WaitForExit(12000)) { try { p.Kill(); } catch { } return -2; }
                return p.ExitCode;
            }
        }
        catch { return -1; }
    }

    // 返回给调用方看的结论文字（引导页里直接显示，不弹窗）
    string SelfTestCore()
    {
        if (!isAdmin)
            return "需要管理员权限才能测。\n用安装包装的程序会自动提权，绿色运行时请右键「以管理员身份运行」。";

        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string curl = Path.Combine(win, "System32\\curl.exe");
        string ps = Path.Combine(win, "System32\\WindowsPowerShell\\v1.0\\powershell.exe");
        string probeExe, probeArgs;
        if (File.Exists(curl))
        {
            probeExe = curl;
            probeArgs = "-s -m 6 -o NUL http://www.msftconnecttest.com/connecttest.txt";
        }
        else if (File.Exists(ps))
        {
            probeExe = ps;
            probeArgs = "-NoProfile -NonInteractive -Command \"try{(New-Object Net.WebClient).DownloadString('http://www.msftconnecttest.com/connecttest.txt')|Out-Null;exit 0}catch{exit 1}\"";
        }
        else
            return "这台机器上找不到可用的测试程序（curl 和 PowerShell 都没有）。";

        const string group = "WiFiGuard-Probe";
        string report;
        int baseline = ProbeOnce(probeExe, probeArgs);
        if (baseline != 0)
        {
            report = "现在连不上外网（返回 " + baseline + "），没条件自检。\n"
                + "先把网络弄通（校园网先完成认证），再点一次。";
        }
        else
        {
            DeleteGroupRules(group);
            bool built = AddRuleCom("WiFiGuard-Probe", probeExe, "", true, group);
            int enabled = built ? SetGroupEnabledCom(group, true) : 0;
            bool on = built && enabled > 0;
            int blockedCode = on ? ProbeOnce(probeExe, probeArgs) : -99;
            SetGroupEnabledCom(group, false);
            int restored = on ? ProbeOnce(probeExe, probeArgs) : -99;
            DeleteGroupRules(group);

            if (!built)
                report = "连测试规则都建不出来，防火墙多半被安全软件接管了。\n"
                    + "点「运行记录」看里面“建规则失败”那一行写的是什么。";
            else if (blockedCode == 0)
                report = "规则已经打开，这个请求却照样成功了。\n"
                    + "说明防火墙没真正拦流量：常见原因是安全软件接管了防火墙，"
                    + "或者开着系统代理 / VPN，流量走的不是这条规则管的路。";
            else if (restored != 0)
                report = "拦是拦住了（返回 " + blockedCode + "），但关掉规则后也没恢复（返回 " + restored + "）。\n"
                    + "网络本身在抖，结果不可信，等网络稳了再测。";
            else
            {
                report = "自检通过：正常时间能上网（0）→ 规则一开就断（" + blockedCode + "）→ 一关就恢复（0）。\n"
                    + "说明这台机器的防火墙确实在按规则拦流量。";

                Cfg c = snap.Clone();
                if (!c.SelfTested)
                {
                    c.SelfTested = true;
                    snap = c;
                    SaveCfg();
                }
                ApplyCfgToUi();
                RefreshUi();
            }
        }
        Log("自检：" + report.Replace("\r\n", " ").Replace("\n", " "));
        return report;
    }

    void SelfTest()
    {
        if (!isAdmin)
        {
            MessageBox.Show(this, "自检要动防火墙，需要管理员身份。\n用安装包装的程序会自动提权。",
                "一键自检", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Cursor old = Cursor;
        Cursor = Cursors.WaitCursor;
        btnSelfTest.Enabled = false;
        btnSelfTest2.Enabled = false;
        string report;
        try { report = SelfTestCore(); }
        finally
        {
            Cursor = old;
            btnSelfTest.Enabled = true;
            btnSelfTest2.Enabled = true;
        }
        MessageBox.Show(this, report, "一键自检", MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    // ---------------- 记录 / 目录 ----------------

    void OpenLog()
    {
        string p = Path.Combine(dataDir, "guard.log");
        if (!File.Exists(p))
        {
            MessageBox.Show(this, "还没有记录。用一段时间后再来看。", "WiFiGuard",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try { Process.Start("notepad.exe", "\"" + p + "\""); }
        catch { }
    }

    void OpenDataDir()
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            Process.Start("explorer.exe", "\"" + dataDir + "\"");
        }
        catch { }
    }

    // ---------------- 卸载 / 退出 ----------------

    void Uninstall()
    {
        if (MessageBox.Show(this,
            "会删除：防火墙规则、开机自启、程序文件。\n"
            + "会保留：你选过的程序 和 网络（存在用户目录，重装后不用重选）。\n\n确定卸载吗？",
            "卸载 WiFiGuard", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        AutoStartOff();
        Cfg c = snap;
        if (c != null) DeleteGroupRules(c.RuleGroup);
        DeleteGroupRules("WiFiGuard-Probe");
        RemoveUninstallEntry();

        reallyExit = true;
        if (tray != null) tray.Visible = false;

        bool inInstallDir = string.Equals(
            Path.GetFullPath(installDir).TrimEnd('\\'),
            Path.GetFullPath(@"C:\ProgramData\WiFiGuard").TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);
        if (inInstallDir)
        {
            try
            {
                string cmd = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }
        }
        Application.Exit();
    }

    void Quit()
    {
        reallyExit = true;
        SetBlock(false);
        if (tray != null) tray.Visible = false;
        Application.Exit();
    }

    void ShowMain()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    void Suppress()
    {
        suppressUntil = DateTime.Now.AddHours(1);
        SyncRules(true);
        tray.ShowBalloonTip(2500, "WiFiGuard", "已暂停拦截 1 小时，到点自动恢复。", ToolTipIcon.Info);
        RefreshUi();
        if (Visible) MessageBox.Show(this, "已暂停 1 小时，到点自动恢复拦截。", "WiFiGuard",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void RestartElevated()
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exePath);
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            Process.Start(psi);
            reallyExit = true;
            if (tray != null) tray.Visible = false;
            Application.Exit();
        }
        catch
        {
            MessageBox.Show(this, "提权被取消。\n你可以关掉这个窗口，右键程序选「以管理员身份运行」。",
                "WiFiGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // ---------------- 引导 ----------------

    void RunGuide()
    {
        using (GuideForm g = new GuideForm(WifiNames(), new List<string>(snap.Ssids)))
        {
            g.Tester = delegate { return SelfTestCore(); };
            DialogResult dr = g.ShowDialog(this);
            g.Tester = null;
            if (dr != DialogResult.OK) return;

            Cfg c = snap.Clone();
            foreach (string a in g.Apps)
            {
                bool has = false;
                foreach (string x in c.Apps) if (string.Equals(x, a, StringComparison.OrdinalIgnoreCase)) has = true;
                if (!has) c.Apps.Add(a);
            }
            foreach (string s in g.Ssids)
            {
                bool has = false;
                foreach (string x in c.Ssids) if (string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) has = true;
                if (!has) c.Ssids.Add(s);
            }
            c.Enabled = true;
            snap = c;
            SaveCfg();

            RebuildRules();

            LoadWifiList();
            ApplyCfgToUi();
            RefreshUi();
            Log("引导完成：程序 " + c.Apps.Count + " 个，网络 " + c.Ssids.Count + " 个");
        }
    }

    // ---------------- 状态刷新 ----------------

    void RefreshUi()
    {
        Cfg c = snap;
        if (c == null || lBig == null) return;

        List<string> names = null;
        try { names = CurrentNetworks(); } catch { }
        if (names == null) names = new List<string>();
        bool target = TargetNow(c);
        bool sup = DateTime.Now < suppressUntil;
        bool running = blocked && !sup;        // blocked 由后台按“规则真开着 + 正在触发网络上”算
        bool noNet = names.Count == 0;

        string big;
        Color dot;
        string tip;

        if (!c.Enabled)
        {
            big = "现在：拦截已关闭"; dot = Color.FromArgb(163, 170, 180); tip = "已关闭";
        }
        else if (sup)
        {
            big = "现在：暂停拦截中"; dot = Color.FromArgb(226, 160, 40); tip = "暂停拦截";
        }
        else if (c.Apps.Count == 0)
        {
            big = "现在：还没选要拦的程序"; dot = Color.FromArgb(226, 160, 40); tip = "未配置程序";
        }
        else if (c.Ssids.Count == 0 && !c.WiredAny)
        {
            big = "现在：还没选触发网络"; dot = Color.FromArgb(226, 160, 40); tip = "未配置网络";
        }
        else if (stateMsg.StartsWith("规则切换失败") || stateMsg.StartsWith("规则状态被外部改动"))
        {
            big = "现在：规则没生效，点「一键自检」看看"; dot = Color.FromArgb(226, 160, 40); tip = "规则异常";
        }
        else if (running)
        {
            big = "现在：" + FirstNames(c.Apps) + " 连不上网"; dot = Color.FromArgb(214, 60, 60); tip = "拦截中";
        }
        else if (target)
        {
            big = "现在：这个网络上规则没打开，点「一键自检」"; dot = Color.FromArgb(226, 160, 40); tip = "规则异常";
        }
        else
        {
            big = "现在：一切正常，程序照常上网"; dot = Color.FromArgb(120, 170, 140); tip = "监控中";
        }

        dotState.ForeColor = dot;
        lBig.Text = big;
        if (tip == "拦截中") tray.Icon = dotRed;
        else if (tip == "监控中") tray.Icon = dotGray;
        else tray.Icon = dotYellow;
        tray.Text = "WiFiGuard：" + tip;

        lLine1.Text = noNet
            ? "网络：没有连上任何网络"
            : "网络：" + string.Join("、", names.ToArray())
                + (target ? "（符合触发条件）" : "（不触发拦截）");

        if (c.Ssids.Count == 0)
            lLine2.Text = "范围：还没选网络，现在不会拦任何程序";
        else
            lLine2.Text = "范围：" + (c.WiredAny ? "插着网线就拦，" : "")
                + (c.Ssids.Count == 0 ? "" : "在这 " + c.Ssids.Count + " 个 WiFi 下拦，")
                + "连别的网络照常上网";

        // 检查清单
        int done = 0;
        if (c.Apps.Count > 0) done++;
        if (c.Ssids.Count > 0 || c.WiredAny) done++;
        if (c.SelfTested) done++;

        lCheckTitle.Text = done == 3 ? "全部就绪，可以正常用了" : "还差 " + (3 - done) + " 步就能用了";
        SetCheck(lCheck1, c.Apps.Count > 0, "选好要断网的程序");
        SetCheck(lCheck2, c.Ssids.Count > 0 || c.WiredAny, "选好触发网络（WiFi 或有线）");
        SetCheck(lCheck3, c.SelfTested, "跑一次自检，确认真的拦得住");
        if (lCheck4 != null) lCheck4.Visible = false;

        // 设置页的自启说明：查任务要起进程，别每 0.8 秒查一次，5 秒或切页时才查
        if (lSubBoot != null && ((DateTime.Now - lastBootCheck).TotalSeconds > 5 || curPage == "set"))
        {
            lastBootCheck = DateTime.Now;
            bool? taskOn = AutoStartState();
            string bootTxt;
            if (c.AutoStart)
                bootTxt = (taskOn == false) ? "系统里的自启任务丢了，关一下再打开可以修复" : "已开启，登录后在托盘静默运行";
            else
                bootTxt = (taskOn == true) ? "系统里还留着一个旧的自启任务，打开一次会接管" : "未开启，每次要手动打开程序";
            lSubBoot.Text = bootTxt;
        }

        bool green = !string.Equals(installDir, @"C:\ProgramData\WiFiGuard", StringComparison.OrdinalIgnoreCase);
        lFootAside.Text = (green ? "绿色模式（未安装）  ·  " : "") + "配置：" + cfgPath;

        // 影响拦截效果的问题，只显示最要紧的一条
        string warn = null;
        if (!isAdmin) warn = "没以管理员身份运行，只能看，改不了规则";
        else
        {
            int missing = 0;
            foreach (string a in c.Apps) if (!File.Exists(a)) missing++;
            if (missing > 0) warn = "有 " + missing + " 个程序的文件已经不在了，对应规则不起作用";
            else warn = ProxyWarning();
        }
        if (warn != null)
        {
            lLine2.Text = "注意：" + warn;
            lLine2.ForeColor = Ui.Warn;
        }
        else lLine2.ForeColor = Ui.Faint;
    }

    void SetCheck(Label l, bool ok, string text)
    {
        l.Text = (ok ? "✓  " : "○  ") + text;
        l.ForeColor = ok ? Ui.Faint : Ui.Primary;
    }

    // 配置说开了自启，但系统里任务没了（被清理、被安全软件删），就补建一次
    static void RepairAutoStart()
    {
        Cfg c = snap;
        if (c == null || !c.AutoStart) return;
        if (!File.Exists(InstalledExe())) return;
        bool? st = AutoStartState();
        if (st == false && AutoStartOn()) Log("自启任务缺失，已自动补建");
    }

    static void RemoveUninstallEntry()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WiFiGuard", true))
            {
                if (k != null)
                {
                    k.Close();
                    Registry.LocalMachine.DeleteSubKeyTree(
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WiFiGuard", false);
                }
            }
        }
        catch { }
    }

    // 给安装程序的卸载脚本用：只删防火墙规则，不碰界面
    public static void DropAllRules()
    {
        try
        {
            LoadCfg();
            Cfg c = snap;
            if (c != null) DeleteGroupRules(c.RuleGroup);
            DeleteGroupRules("WiFiGuard-Probe");
        }
        catch { }
    }
}