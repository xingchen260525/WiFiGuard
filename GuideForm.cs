using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 首次启动的四步引导：选程序 → 选网络 → 检查 → 完成
// 目的：装完不用看文档，跟着点四步就能用
class GuideForm : Form
{
    public List<string> Apps = new List<string>();
    public List<string> Ssids = new List<string>();

    // 第 3 步的「立即自检」用主程序提供的实现，这里只负责显示结果
    public Func<string> Tester;

    List<string> known = new List<string>();

    int step = 0;
    Label lblStep, lblTitle, lblDesc, lblNote, lblResult;
    Panel card;
    Panel host;
    UiBtn btnAdd, btnPrev, btnNext, btnSkip, btnTest;
    bool testing = false;

    public GuideForm(List<string> knownWifi, List<string> presetSsids)
    {
        Text = "WiFiGuard 快速开始";
        if (knownWifi != null) known.AddRange(knownWifi);
        ClientSize = new Size(560, 500);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Ui.Bg;
        Font = Ui.F(9f, false);

        lblStep = Ui.Lt(this, "", 8.5f, false, Ui.Faint, 28, 18);
        lblTitle = Ui.Lt(this, "", 15f, true, Ui.Ink, 28, 40);
        lblDesc = Ui.Lt(this, "", 9f, false, Ui.Body, 28, 76);

        card = new UiCard();
        card.Location = new Point(24, 104);
        card.Size = new Size(512, 306);
        Controls.Add(card);

        host = new Panel();
        host.Location = new Point(12, 12);
        host.Size = new Size(488, 282);
        host.BackColor = Ui.Card;
        host.AutoScroll = true;
        card.Controls.Add(host);

        lblNote = new Label();
        lblNote.AutoSize = false;
        lblNote.Location = new Point(28, 420);
        lblNote.Size = new Size(300, 44);
        lblNote.ForeColor = Ui.Faint;
        lblNote.BackColor = Color.Transparent;
        lblNote.Font = Ui.F(8.5f, false);
        Controls.Add(lblNote);

        btnSkip = new UiBtn("跳过");
        btnSkip.Location = new Point(24, 460);
        btnSkip.Size = new Size(76, 36);
        btnSkip.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnSkip);

        btnPrev = new UiBtn("上一步");
        btnPrev.Location = new Point(320, 456);
        btnPrev.Size = new Size(96, 40);
        btnPrev.Click += delegate { if (step > 0) { step--; ShowStep(); } };
        Controls.Add(btnPrev);

        btnNext = new UiBtn("下一步");
        btnNext.PrimaryStyle = true;
        btnNext.Location = new Point(424, 456);
        btnNext.Size = new Size(112, 40);
        btnNext.Click += delegate { Next(); };
        Controls.Add(btnNext);

        ShowStep();
    }

    // 截图用
    public void SnapStep(int s) { step = s; ShowStep(); }

    void ShowStep()
    {
        lblStep.Text = "第 " + (step + 1) + " 步，共 4 步";
        btnPrev.Enabled = (step > 0);
        btnNext.Text = (step == 3) ? "开始使用" : "下一步";
        btnSkip.Visible = (step == 0 || step == 1);
        lblResult = null;
        btnTest = null;

        host.SuspendLayout();
        host.Controls.Clear();

        if (step == 0)
        {
            lblTitle.Text = "① 先选要断网的程序";
            lblDesc.Text = "在触发网络下，这些程序连不上网；换个网络就恢复正常";
            lblNote.Text = "先从最容易分心的那个开始。";
            BuildAppStep();
        }
        else if (step == 1)
        {
            lblTitle.Text = "② 再选触发网络";
            lblDesc.Text = "连上这些网络时才拦；连别的网络完全不受影响";
            lblNote.Text = "勾好之后点「下一步」。";
            BuildWifiStep();
        }
        else if (step == 2)
        {
            lblTitle.Text = "③ 确认真的拦得住";
            lblDesc.Text = "这一步会真的拦一次网络请求，确认这台电脑的防火墙管用";
            lblNote.Text = "可以跳过，事后再测也行。";
            BuildCheckStep();
        }
        else
        {
            lblTitle.Text = "④ 好了，可以用了";
            lblDesc.Text = "点「开始使用」之后，程序会把这些设置保存下来并开始生效";
            lblNote.Text = "以后要改，双击托盘图标就能改。";
            BuildDoneStep();
        }

        host.ResumeLayout();
    }

    // ---- 第 1 步 ----
    void BuildAppStep()
    {
        btnAdd = new UiBtn("选择程序…");
        btnAdd.PrimaryStyle = true;
        btnAdd.Location = new Point(20, 16);
        btnAdd.Size = new Size(120, 40);
        btnAdd.Click += delegate { PickApps(); };
        host.Controls.Add(btnAdd);

        Label hint = new Label();
        hint.Text = "支持一次多选。选错了点行尾的「去掉」";
        hint.AutoSize = true;
        hint.ForeColor = Ui.Faint;
        hint.Font = Ui.F(8.5f, false);
        hint.BackColor = Color.Transparent;
        hint.Location = new Point(154, 28);
        host.Controls.Add(hint);

        Panel list = new Panel();
        list.Location = new Point(16, 68);
        list.Size = new Size(458, 204);
        list.BackColor = Ui.Card;
        list.AutoScroll = true;
        list.Name = "appList";
        host.Controls.Add(list);
        FillAppList(list);
    }

    Panel AppList()
    {
        foreach (Control c in host.Controls)
            if (c.Name == "appList") return c as Panel;
        return null;
    }

    void FillAppList(Panel list)
    {
        if (list == null) return;
        list.Controls.Clear();
        if (Apps.Count == 0)
        {
            Label empty = new Label();
            empty.AutoSize = false;
            empty.Size = new Size(450, 196);
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.ForeColor = Color.FromArgb(178, 186, 198);
            empty.Font = Ui.F(9.5f, false);
            empty.Text = "还没有选程序\r\n点左上角「选择程序…」挑一个 exe";
            list.Controls.Add(empty);
            return;
        }

        int y = 0;
        foreach (string a in Apps)
        {
            string path = a;
            Panel row = new Panel();
            row.Height = 40;
            row.Width = 452;
            row.Location = new Point(0, y);
            row.BackColor = Ui.Card;
            list.Controls.Add(row);

            Label n = new Label();
            n.Text = Path.GetFileName(path);
            n.Font = Ui.F(10f, true);
            n.ForeColor = Ui.Ink;
            n.AutoSize = true;
            n.BackColor = Color.Transparent;
            n.Location = new Point(12, 11);
            row.Controls.Add(n);

            Label del = new Label();
            del.Text = "去掉";
            del.Font = Ui.F(8.5f, false);
            del.ForeColor = Ui.Primary;
            del.AutoSize = true;
            del.BackColor = Color.Transparent;
            del.Cursor = Cursors.Hand;
            del.Location = new Point(392, 12);
            del.Click += delegate
            {
                Apps.Remove(path);
                FillAppList(AppList());
            };
            row.Controls.Add(del);

            Panel line = new Panel();
            line.BackColor = Color.FromArgb(243, 244, 247);
            line.Location = new Point(12, 39);
            line.Size = new Size(428, 1);
            row.Controls.Add(line);

            y += 40;
        }
    }

    void PickApps()
    {
        OpenFileDialog dlg = new OpenFileDialog();
        dlg.Multiselect = true;
        dlg.Filter = "程序 (*.exe)|*.exe";
        dlg.Title = "选择要断网的程序";
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        foreach (string f in dlg.FileNames)
        {
            bool has = false;
            foreach (string a in Apps) if (string.Equals(a, f, StringComparison.OrdinalIgnoreCase)) has = true;
            if (!has) Apps.Add(f);
        }
        FillAppList(AppList());
    }

    // ---- 第 2 步 ----
    void BuildWifiStep()
    {
        List<string> names = new List<string>(known);
        if (names.Count == 0) names.Add(CurrentSsidOrEmpty());
        List<string> wired = new List<string>();
        try { wired = MainForm.WiredNames(); } catch { }
        // 有线也列进来：插着网线的人在第 2 步不会看到空列表
        foreach (string w in wired) if (!names.Contains(w)) names.Add(w);
        foreach (string s in Ssids) if (!names.Contains(s)) names.Add(s);

        int y = 0;
        foreach (string n in names)
        {
            if (n == null || n.Length == 0) continue;
            bool on = false;
            foreach (string s in Ssids) if (string.Equals(s, n, StringComparison.OrdinalIgnoreCase)) on = true;
            WifiRow row = new WifiRow(n, null, false, on, wired.Contains(n));
            row.Width = 462;
            row.Location = new Point(14, y);
            row.Changed += delegate(object s, EventArgs e)
            {
                WifiRow r = (WifiRow)s;
                Ssids.Clear();
                foreach (Control ctl in host.Controls)
                {
                    WifiRow w = ctl as WifiRow;
                    if (w != null && w.Checked) Ssids.Add(w.Ssid);
                }
            };
            host.Controls.Add(row);
            y += row.Height;
        }

        if (y == 0)
        {
            Label l = new Label();
            l.AutoSize = false;
            l.Size = new Size(460, 250);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.ForeColor = Color.FromArgb(178, 186, 198);
            l.Font = Ui.F(9.5f, false);
            l.Text = "没读到网络列表\r\n先连一次要拦的网络，再回来重试";
            host.Controls.Add(l);
        }
    }

    string CurrentSsidOrEmpty()
    {
        return "";
    }

    // ---- 第 3 步 ----
    void BuildCheckStep()
    {
        Label sum = new Label();
        sum.AutoSize = false;
        sum.Location = new Point(22, 16);
        sum.Size = new Size(458, 56);
        sum.ForeColor = Ui.Body;
        sum.Font = Ui.F(9.5f, false);
        string apps = "";
        foreach (string a in Apps) apps += (apps.Length == 0 ? "" : "、") + Path.GetFileName(a);
        sum.Text = "将要断网的程序：" + (apps.Length == 0 ? "（无）" : apps) + "\n"
            + "触发网络：" + (Ssids.Count == 0 ? "（无）" : string.Join("、", Ssids.ToArray()));
        host.Controls.Add(sum);

        Label tip = new Label();
        tip.AutoSize = false;
        tip.Location = new Point(22, 84);
        tip.Size = new Size(458, 24);
        tip.ForeColor = Ui.Faint;
        tip.Font = Ui.F(9f, false);
        tip.Text = "可选：真的拦一次，确认防火墙管用";
        host.Controls.Add(tip);

        btnTest = new UiBtn("立即检查");
        btnTest.PrimaryStyle = true;
        btnTest.Location = new Point(22, 118);
        btnTest.Size = new Size(120, 40);
        btnTest.Click += delegate { RunTest(); };
        host.Controls.Add(btnTest);

        lblResult = new Label();
        lblResult.AutoSize = false;
        lblResult.Location = new Point(22, 170);
        lblResult.Size = new Size(458, 94);
        lblResult.ForeColor = Ui.Body;
        lblResult.Font = Ui.F(9f, false);
        lblResult.Text = "";
        host.Controls.Add(lblResult);
    }

    void RunTest()
    {
        if (testing || Tester == null) return;
        testing = true;
        btnTest.Enabled = false;
        lblResult.ForeColor = Ui.Faint;
        lblResult.Text = "正在测（大约 5～10 秒）…";
        Application.DoEvents();

        string r = "";
        try { r = Tester(); }
        catch (Exception ex) { r = "测试出错：" + ex.Message; }

        bool ok = r != null && r.StartsWith("自检通过");
        lblResult.ForeColor = ok ? Ui.Ok : Ui.Warn;
        lblResult.Text = r;
        testing = false;
        btnTest.Enabled = true;
        btnTest.Text = ok ? "再测一次" : "重新检查";
    }

    // ---- 第 4 步 ----
    void BuildDoneStep()
    {
        Label big = new Label();
        big.AutoSize = false;
        big.Location = new Point(22, 30);
        big.Size = new Size(458, 40);
        big.Font = Ui.F(15f, true);
        big.ForeColor = Ui.Ink;
        big.Text = "设置完成，现在开始生效";
        host.Controls.Add(big);

        Label body = new Label();
        body.AutoSize = false;
        body.Location = new Point(22, 86);
        body.Size = new Size(458, 192);
        body.Font = Ui.F(9.5f, false);
        body.ForeColor = Ui.Body;
        body.Text = "之后它会自己判断：\n\n"
            + "· 连上你勾的网络 → 选的程序连不上网\n"
            + "　　（报「网络错误」是正常的，不是坏了）\n"
            + "· 换到别的网络（比如手机热点）→ 自动恢复\n"
            + "· 想临时放开 → 右键托盘图标，暂停 1 小时";
        host.Controls.Add(body);
    }

    void Next()
    {
        if (step == 0 && Apps.Count == 0)
        {
            MessageBox.Show(this, "还没选程序。点「选择程序…」挑一个要断网的软件。",
                "快速开始", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (step == 1 && Ssids.Count == 0)
        {
            MessageBox.Show(this, "还没勾网络。至少要勾一个，否则不会触发拦截。",
                "快速开始", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (step < 3) { step++; ShowStep(); return; }
        DialogResult = DialogResult.OK;
        Close();
    }
}