using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

// 启动器：不做自我复制、不建计划任务、不杀其他进程
// 安装交给 一键安装.cmd / InstallGui.ps1，本程序只负责界面与规则
class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // 草图渲染（只用于出方案图），放在互斥量之前，避免第二次启动被拦
        if (args.Length > 1 && args[0] == "--mock")
        {
            PreviewEntry.Render(args[1], args.Length > 2 ? args[2] : "preview.png");
            return;
        }

        try
        {
            Run(args);
        }
        catch (Exception ex)
        {
            try
            {
                string d = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                File.WriteAllText(Path.Combine(d, "ui-error.log"), ex.ToString(), System.Text.Encoding.UTF8);
            }
            catch { }
        }
    }

    static void Run(string[] args)
    {
        bool created;
        string mn = (args.Length > 0 && args[0] == "--snapshot") ? "Global\\WiFiGuardUISnap" : "Global\\WiFiGuardUI";
        Mutex mx = new Mutex(true, mn, out created);
        if (!created)
        {
            MessageBox.Show("WiFiGuard 已在运行，请查看托盘图标。", "WiFiGuard",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
        string dir = Path.GetDirectoryName(self);
        string installPath = @"C:\ProgramData\WiFiGuard";
        bool startHidden = args.Length > 0 && args[0] == "--tray";

        // 卸载脚本调用：只删防火墙规则，不开界面
        if (args.Length > 0 && args[0] == "--drop-rules")
        {
            MainForm.installDir = dir;
            MainForm.dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WiFiGuard");
            MainForm.cfgPath = Path.Combine(MainForm.dataDir, "config.ini");
            MainForm.DropAllRules();
            return;
        }

        // 诊断：把当前网络、地址段、规则状态写成文本（换机器排障用，不需要界面）
        if (args.Length > 1 && args[0] == "--netinfo")
        {
            MainForm.installDir = dir;
            MainForm.dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WiFiGuard");
            MainForm.cfgPath = Path.Combine(MainForm.dataDir, "config.ini");
            try
            {
                WindowsPrincipal wp = new WindowsPrincipal(WindowsIdentity.GetCurrent());
                MainForm.isAdmin = wp.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { MainForm.isAdmin = false; }
            MainForm.WriteNetInfo(args[1]);
            return;
        }

        // 安装完成后「带我设置一下」用这个参数直接进引导
        if (args.Length > 0 && args[0] == "--guide") MainForm.startGuide = true;

        MainForm.exePath = self;

        // 不是管理员就只读运行：能看状态，改不了规则（改防火墙必须提权）
        try
        {
            WindowsPrincipal wp = new WindowsPrincipal(WindowsIdentity.GetCurrent());
            MainForm.isAdmin = wp.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { MainForm.isAdmin = false; }

        // 草图渲染（只用于出方案图）
        if (args.Length > 1 && args[0] == "--mock")
        {
            PreviewEntry.Render(args[1], args.Length > 2 ? args[2] : "preview.png");
            return;
        }

        // 自检截图模式
        if (args.Length > 0 && args[0] == "--snapshot")
        {
            MainForm.snapshotMode = true;
            MainForm.installDir = dir;
            MainForm.dataDir = dir;
            MainForm.cfgPath = Path.Combine(dir, "config.ini");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm(false);
            f.Show();
            Application.DoEvents();
            Thread.Sleep(1200);
            if (args.Length > 2) { f.SnapPage(args[2]); Thread.Sleep(1200); }
            Application.DoEvents();
            string outPath = args.Length > 1 ? args[1] : Path.Combine(dir, "ui-snapshot.png");
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(f.ClientSize.Width, f.ClientSize.Height))
            {
                f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
            }
            f.Close();
            return;
        }

        // 引导页截图（只用于验收，不影响正常流程）
        if (args.Length > 0 && args[0] == "--guideshot")
        {
            MainForm.dataDir = dir;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            GuideForm g = new GuideForm(
                new List<string>(new string[] { "SIAS-STU", "OnePlus 13 p9kv", "TP-LINK_5G" }),
                new List<string>(new string[] { "SIAS-STU" }));
            if (args.Length > 2) g.SnapStep(int.Parse(args[2]));
            g.FormBorderStyle = FormBorderStyle.None;
            g.Show();
            Application.DoEvents();
            Thread.Sleep(600);
            Application.DoEvents();
            string gp = args.Length > 1 ? args[1] : Path.Combine(dir, "guide-shot.png");
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(g.ClientSize.Width, g.ClientSize.Height))
            {
                g.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(gp, System.Drawing.Imaging.ImageFormat.Png);
            }
            g.Close();
            return;
        }

        // 已安装则用安装目录，否则绿色模式用当前目录；两种都不写系统持久化
        if (File.Exists(Path.Combine(installPath, "WiFiGuard.exe")))
        {
            MainForm.installDir = installPath;
        }
        else
        {
            MainForm.installDir = dir;
        }

        // 配置和日志放用户目录：装/卸/升级都不会丢勾选
        MainForm.dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WiFiGuard");
        MainForm.cfgPath = Path.Combine(MainForm.dataDir, "config.ini");

        // 老版本把配置放在程序目录，首次升级时搬过来
        try
        {
            if (!File.Exists(MainForm.cfgPath))
            {
                string old = Path.Combine(MainForm.installDir, "config.ini");
                if (File.Exists(old))
                {
                    Directory.CreateDirectory(MainForm.dataDir);
                    File.Copy(old, MainForm.cfgPath, true);
                }
            }
        }
        catch { }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(startHidden));
    }
}
