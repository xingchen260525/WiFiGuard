using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// WiFiGuard 安装向导：两步 —— 欢迎页（说明会做什么）→ 进度页（分步显示，装完就地变完成页）
// 内嵌主程序，双击即装；同时注册到 Windows「应用和功能」，以后可从系统设置卸载
class SetupForm : Form
{
    const string DestDir = @"C:\ProgramData\WiFiGuard";
    const string DestExe = @"C:\ProgramData\WiFiGuard\WiFiGuard.exe";
    const string ResourceName = "WiFiGuardExe";
    const string UninstKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WiFiGuard";

    Panel p1, p2;
    UiCard card;
    ToggleSwitch chkBoot;
    Label lblStepNo, lblBig, lblSub, lblStatus, lblNote1, lblNote2, lblDoneHint;
    Label[] stepLabels = new Label[4];
    Panel barBg, barFill;
    UiBtn btnGo, btnCancel, btnLook, btnGuide;

    int doneCount = 0;
    bool installed = false;
    bool launched = false;
    bool failed = false;

    static readonly string[] StepText = new string[]
    {
        "释放程序文件",
        "清理旧版本残留",
        "注册开机自启",
        "加入「应用和功能」列表"
    };

    public SetupForm()
    {
        Text = "WiFiGuard 安装程序";
        ClientSize = new Size(520, 470);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Bg;
        Font = Ui.F(9f, false);

        BuildPage1();
        BuildPage2();
        BuildHeader();
        ShowPage(1);
    }

    // 标题单独放一层，最后加进来，保证盖在页面上
    void BuildHeader()
    {
        Panel hd = new Panel();
        hd.Location = new Point(0, 0);
        hd.Size = new Size(520, 80);
        hd.BackColor = Ui.Bg;
        Controls.Add(hd);

        lblBig = Ui.Lt(hd, "WiFiGuard", 15f, true, Ui.Primary, 24, 16);
        lblSub = Ui.Lt(hd, "连上指定网络时，让选中的程序断网", 8.5f, false, Ui.Faint, 26, 44);
        lblStepNo = Ui.Lt(hd, "第 1 步 / 共 2 步", 8.5f, false, Ui.Faint, 360, 22);
        lblStepNo.AutoSize = false;
        lblStepNo.Size = new Size(136, 18);
        lblStepNo.TextAlign = ContentAlignment.MiddleRight;
    }

    // ---------------- 第 1 步：欢迎 ----------------

    void BuildPage1()
    {
        p1 = new Panel();
        p1.Location = new Point(0, 0);
        p1.Size = new Size(520, 470);
        p1.BackColor = Ui.Bg;
        Controls.Add(p1);

        card = new UiCard();
        card.Location = new Point(20, 84);
        card.Size = new Size(480, 226);
        p1.Controls.Add(card);

        Ui.Lt(card, "安装会做这三件事", 11f, true, Ui.Ink, 22, 16);

        string[] lines = new string[]
        {
            "把程序装到  C:\\ProgramData\\WiFiGuard",
            "注册开机自启，登录后静默运行在托盘",
            "装完直接打开，带你四步设置好"
        };
        for (int i = 0; i < 3; i++)
        {
            Label n = Ui.Lt(card, (i + 1).ToString(), 8.5f, true, Ui.Primary, 22, 46 + i * 26);
            n.Size = new Size(14, 18);
            n.AutoSize = false;
            Ui.Lt(card, lines[i], 9.5f, false, Ui.Body, 40, 46 + i * 26);
        }

        chkBoot = new ToggleSwitch();
        chkBoot.Size = new Size(44, 24);
        chkBoot.OnColor = Ui.Primary;
        chkBoot.OffColor = Color.FromArgb(203, 210, 220);
        chkBoot.Checked = true;
        chkBoot.Location = new Point(22, 130);
        card.Controls.Add(chkBoot);

        Label bootTxt = Ui.Lt(card, "开机自动启动（推荐）", 9.5f, false, Ui.Ink, 78, 132);
        bootTxt.Cursor = Cursors.Hand;
        bootTxt.Click += delegate { chkBoot.Checked = !chkBoot.Checked; };

        Label tip = Ui.Lt(card, "出现蓝色安全提醒：点「更多信息」→「仍要运行」", 8.5f, false, Ui.Warn, 22, 172);
        tip.AutoSize = false;
        tip.Size = new Size(436, 18);

        Label tip2 = Ui.Lt(card, "杀毒软件若弹窗，选「允许」，别选「阻止」", 8.5f, false, Ui.Warn, 22, 194);
        tip2.AutoSize = false;
        tip2.Size = new Size(436, 18);

        lblNote1 = Ui.Lt(p1, "需要管理员权限，安装时会弹一次系统确认", 8.5f, false, Ui.Faint, 24, 322);
        lblNote2 = Ui.Lt(p1, "装完可选「先自己看看」或「带我设置一下」（直接进向导）", 8.5f, false, Ui.Faint, 24, 344);

        btnGo = new UiBtn("开始安装");
        btnGo.PrimaryStyle = true;
        btnGo.Location = new Point(272, 400);
        btnGo.Size = new Size(120, 44);
        btnGo.Click += delegate { StartInstall(); };
        p1.Controls.Add(btnGo);

        btnCancel = new UiBtn("取消");
        btnCancel.Location = new Point(404, 400);
        btnCancel.Size = new Size(92, 44);
        btnCancel.Click += delegate { Close(); };
        p1.Controls.Add(btnCancel);
    }

    // ---------------- 第 2 步：进度 / 完成 ----------------

    void BuildPage2()
    {
        p2 = new Panel();
        p2.Location = new Point(0, 0);
        p2.Size = new Size(520, 470);
        p2.BackColor = Ui.Bg;
        p2.Visible = false;
        Controls.Add(p2);

        UiCard c = new UiCard();
        c.Location = new Point(20, 84);
        c.Size = new Size(480, 238);
        p2.Controls.Add(c);

        for (int i = 0; i < 4; i++)
        {
            Label l = Ui.Lt(c, "·  " + StepText[i], 9.5f, false, Ui.Faint, 26, 24 + i * 30);
            l.AutoSize = false;
            l.Size = new Size(430, 22);
            stepLabels[i] = l;
        }

        barBg = new Panel();
        barBg.BackColor = Color.FromArgb(233, 236, 242);
        barBg.Location = new Point(26, 156);
        barBg.Size = new Size(428, 6);
        c.Controls.Add(barBg);

        barFill = new Panel();
        barFill.BackColor = Ui.Primary;
        barFill.Location = new Point(0, 0);
        barFill.Size = new Size(0, 6);
        barBg.Controls.Add(barFill);

        lblStatus = Ui.Lt(c, "准备中…", 9f, false, Ui.Body, 26, 176);
        lblStatus.AutoSize = false;
        lblStatus.Size = new Size(430, 20);

        // 标题在页面里单独切换，见 ShowPage

        lblDoneHint = Ui.Lt(p2, "", 8.5f, false, Ui.Faint, 24, 332);
        lblDoneHint.AutoSize = false;
        lblDoneHint.Size = new Size(472, 54);
        lblDoneHint.Visible = false;
        lblDoneHint.Text = "「先自己看看」打开主界面，「带我设置一下」进向导\n"
            + "直接关掉窗口也行，程序已装好，下次开机自己起来";

        btnLook = new UiBtn("先自己看看");
        btnLook.Location = new Point(212, 400);
        btnLook.Size = new Size(126, 44);
        btnLook.Visible = false;
        btnLook.Click += delegate { Launch(false); };
        p2.Controls.Add(btnLook);

        btnGuide = new UiBtn("带我设置一下");
        btnGuide.PrimaryStyle = true;
        btnGuide.Location = new Point(346, 400);
        btnGuide.Size = new Size(150, 44);
        btnGuide.Visible = false;
        btnGuide.Click += delegate { Launch(true); };
        p2.Controls.Add(btnGuide);
    }

    // 截图用：n=2 时模拟"装完"的样子
    public void SnapPage(int n)
    {
        ShowPage(n);
        if (n != 2) return;
        for (int i = 0; i < 4; i++) { stepLabels[i].Text = "✓  " + StepText[i]; stepLabels[i].ForeColor = Ui.Ok; }
        barFill.Width = 428;
        lblStatus.Text = "已装好，接下来选一个：";
        lblBig.Text = "安装完成";
        lblSub.Text = "程序已经装好，托盘里能看到它";
        btnLook.Visible = true;
        btnGuide.Visible = true;
        if (lblDoneHint != null) lblDoneHint.Visible = true;
    }

    void ShowPage(int n)
    {
        p1.Visible = (n == 1);
        p2.Visible = (n == 2);
        lblStepNo.Text = n == 1 ? "第 1 步 / 共 2 步" : "第 2 步 / 共 2 步";
        lblBig.Text = n == 1 ? "WiFiGuard" : "正在安装";
        lblSub.Text = n == 1 ? "连上指定网络时，让选中的程序断网" : "大概十几秒，别关这个窗口";
    }

    // ---------------- 安装 ----------------

    void StartInstall()
    {
        ShowPage(2);
        btnGo.Enabled = false;
        Application.DoEvents();

        Thread t = new Thread(Install);
        t.IsBackground = true;
        t.Start();
    }

    void SetStep(int idx, string status)
    {
        if (!IsHandleCreated) return;
        BeginInvoke(new MethodInvoker(delegate
        {
            Label l = stepLabels[idx];
            if (status == "run") { l.Text = "▸  " + StepText[idx]; l.ForeColor = Ui.Primary; }
            else if (status == "ok") { l.Text = "✓  " + StepText[idx]; l.ForeColor = Ui.Ok; }
            else if (status == "skip") { l.Text = "–  " + StepText[idx] + "（已跳过）"; l.ForeColor = Ui.Faint; }
            else { l.Text = "✕  " + StepText[idx]; l.ForeColor = Ui.Danger; }
        }));
    }

    void Status(string s, int percent)
    {
        if (!IsHandleCreated) return;
        BeginInvoke(new MethodInvoker(delegate
        {
            lblStatus.Text = s;
            int w = (int)(428 * (percent / 100.0));
            if (w < 0) w = 0;
            if (w > 428) w = 428;
            barFill.Width = w;
        }));
    }

    void Install()
    {
        try
        {
            Status("检查 C 盘空间…", 3);
            DriveInfo di = new DriveInfo("C");
            if (di.AvailableFreeSpace < 50L * 1024 * 1024)
            {
                Fail("C 盘剩余空间不足 50 MB");
                return;
            }

            // 1. 释放程序文件
            SetStep(0, "run");
            Status("结束正在运行的旧版本…", 6);
            foreach (Process p in Process.GetProcessesByName("WiFiGuard"))
            {
                try { p.Kill(); } catch { }
            }
            Thread.Sleep(800);

            Status("创建安装目录…", 14);
            Directory.CreateDirectory(DestDir);

            Status("释放程序文件…", 24);
            Extract();
            SetStep(0, "ok");
            doneCount++;
            Status("程序文件已释放", 34);

            // 2. 清理残留
            SetStep(1, "run");
            Status("清理旧版本残留…", 44);
            foreach (string junk in new string[]
            {
                "Guard.exe", "status.txt", "verify-result.txt", "watchdog.log", "guard.log",
                "InstallGui.ps1", "一键安装.cmd", "config.old.ini"
            })
            {
                try
                {
                    string jp = Path.Combine(DestDir, junk);
                    if (File.Exists(jp)) File.Delete(jp);
                }
                catch { }
            }
            WriteUninstallScript();
            SetStep(1, "ok");
            doneCount++;
            Status("残留已清理", 56);

            // 3. 开机自启
            SetStep(2, "run");
            if (chkBoot.Checked)
            {
                Status("注册开机自启…", 66);
                string tr = "\"" + DestExe + " --tray\"";
                RunCmd("schtasks.exe", "/Create /TN \"WiFiGuard\" /TR " + tr + " /SC ONLOGON /RL HIGHEST /F");
                SetStep(2, "ok");
            }
            else
            {
                RunCmd("schtasks.exe", "/Delete /TN \"WiFiGuard\" /F");
                SetStep(2, "skip");
            }
            doneCount++;
            Status("自启已设置", 78);

            // 4. 注册到「应用和功能」
            SetStep(3, "run");
            Status("加入「应用和功能」列表…", 88);
            RegisterUninstall();
            SetStep(3, "ok");
            doneCount++;
            Status("安装完成", 100);

            Finish();
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
        }
    }

    void Extract()
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        using (Stream s = asm.GetManifestResourceStream(ResourceName))
        {
            if (s == null) throw new Exception("安装包不完整：缺少程序文件，请重新下载");
            string tmp = DestExe + ".tmp";
            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
            }
            if (File.Exists(DestExe)) File.Delete(DestExe);
            File.Move(tmp, DestExe);
        }
    }

    bool RunCmd(string exe, string args)
    {
        try
        {
            string full = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\" + exe);
            if (!File.Exists(full)) full = exe;
            ProcessStartInfo psi = new ProcessStartInfo(full, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return false;
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } return false; }
                return p.ExitCode == 0;
            }
        }
        catch { return false; }
    }

    // 从「应用和功能」点卸载时会跑这个脚本：自己提权 → 删任务/规则 → 删目录
    void WriteUninstallScript()
    {
        string bat =
            "@echo off\r\n"
            + "net session >nul 2>&1\r\n"
            + "if %errorlevel%==0 goto run\r\n"
            + "powershell -NoProfile -Command \"Start-Process -FilePath '%~f0' -Verb RunAs\"\r\n"
            + "exit /b\r\n"
            + ":run\r\n"
            + "schtasks /Delete /TN \"WiFiGuard\" /F >nul 2>&1\r\n"
            + "reg delete \"HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\WiFiGuard\" /f >nul 2>&1\r\n"
            + "if exist \"" + DestExe + "\" start \"\" /wait \"" + DestExe + "\" --drop-rules\r\n"
            + "taskkill /f /im WiFiGuard.exe >nul 2>&1\r\n"
            + "timeout /t 2 /nobreak >nul\r\n"
            + "cd /d \"%TEMP%\"\r\n"
            + "rmdir /s /q \"" + DestDir + "\"\r\n";
        File.WriteAllText(Path.Combine(DestDir, "uninstall.cmd"), bat, System.Text.Encoding.Default);
    }

    void RegisterUninstall()
    {
        try
        {
            long size = 0;
            try { size = new FileInfo(DestExe).Length / 1024; } catch { }
            RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstKey);
            k.SetValue("DisplayName", "WiFiGuard（按网络断网）");
            k.SetValue("DisplayVersion", "2.3");
            k.SetValue("Publisher", "WiFiGuard");
            k.SetValue("InstallLocation", DestDir);
            k.SetValue("DisplayIcon", DestExe);
            k.SetValue("UninstallString", "cmd.exe /c \"\"" + Path.Combine(DestDir, "uninstall.cmd") + "\"\"");
            k.SetValue("QuietUninstallString", "cmd.exe /c \"\"" + Path.Combine(DestDir, "uninstall.cmd") + "\"\"");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)size, RegistryValueKind.DWord);
            k.Close();
        }
        catch { }
    }

    void Finish()
    {
        if (!IsHandleCreated) return;
        BeginInvoke(new MethodInvoker(delegate
        {
            installed = true;
            lblBig.Text = "安装完成";
            lblSub.Text = "程序已经装好，托盘里能看到它";

            if (lblStatus != null) lblStatus.Text = "已装好，接下来选一个：";
            btnLook.Visible = true;
            btnGuide.Visible = true;
            btnLook.Enabled = true;
            btnGuide.Enabled = true;

            lblDoneHint.Visible = true;
        }));
    }

    void Launch(bool guide)
    {
        try
        {
            if (guide) Process.Start(DestExe, "--guide");
            else Process.Start(DestExe);
            launched = true;
        }
        catch { }
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        // 装好但用户直接关了窗口：默认在托盘里起一个，别让它没在跑
        if (installed && !launched && !failed)
        {
            try { Process.Start(DestExe, "--tray"); launched = true; } catch { }
        }
    }

    void Fail(string msg)
    {
        if (!IsHandleCreated) return;
        BeginInvoke(new MethodInvoker(delegate
        {
            failed = true;
            lblBig.Text = "安装没成功";
            lblSub.Text = "下面是失败原因，按提示处理后可以再装一次";
            lblStatus.ForeColor = Ui.Danger;
            lblStatus.Text = msg;
            btnGo.Enabled = true;
            btnCancel.Visible = true;
        }));
    }
}

static class Entry
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args.Length > 0 && args[0] == "--shot")
        {
            SetupForm f = new SetupForm();
            f.Show();
            Application.DoEvents();
            Thread.Sleep(700);
            Application.DoEvents();
            if (args.Length > 2) f.SnapPage(int.Parse(args[2]));
            Application.DoEvents();
            Thread.Sleep(400);
            // DrawToBitmap 会把标题栏也画进去，截图前先去边框
            Size cs = f.ClientSize;
            f.FormBorderStyle = FormBorderStyle.None;
            f.ClientSize = cs;
            Application.DoEvents();
            using (Bitmap bmp = new Bitmap(cs.Width, cs.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(args.Length > 1 ? args[1] : "setup-shot.png", System.Drawing.Imaging.ImageFormat.Png);
            }
            f.Close();
            return;
        }

        try
        {
            Application.Run(new SetupForm());
        }
        catch (Exception ex)
        {
            MessageBox.Show("安装程序异常：\r\n" + ex.Message, "WiFiGuard",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}