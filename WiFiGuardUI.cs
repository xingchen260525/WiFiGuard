using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ---------------- 自绘控件 ----------------

/// <summary>圆角白卡，外部填充父窗口底色</summary>
class CardPanel : Panel
{
    public int Radius = 14;
    public Color Fill = Color.White;
    public Color Outside = Color.FromArgb(242, 244, 247);
    public bool ShowBorder = false;
    public Color BorderColor = Color.FromArgb(229, 231, 235);

    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        // 子控件的背景色是继承来的，不设成白的话文字下面会透出一块系统灰
        BackColor = Color.White;
    }

    public static GraphicsPath RoundRect(Rectangle r, int rad)
    {
        GraphicsPath p = new GraphicsPath();
        int d = rad * 2;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (SolidBrush ob = new SolidBrush(Outside)) g.FillRectangle(ob, ClientRectangle);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = RoundRect(r, Radius))
        {
            using (SolidBrush fb = new SolidBrush(Fill)) g.FillPath(fb, p);
            if (ShowBorder)
            {
                using (Pen pen = new Pen(BorderColor, 1)) g.DrawPath(pen, p);
            }
        }
        base.OnPaint(e);
    }
}

/// <summary>状态圆点：用 ForeColor 填充实心圆，避免字体字形在不同 DPI 下画歪</summary>
class DotLabel : Label
{
    public DotLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int d = Math.Min(Width, Height) - 10;
        if (d < 4) d = 4;
        using (SolidBrush b = new SolidBrush(ForeColor))
            e.Graphics.FillEllipse(b, (Width - d) / 2f, (Height - d) / 2f, d, d);
    }
}

// WiFiGuard 可视化版：状态、程序、WiFi、开关、日志一窗搞定
// 界面部分在 UiMain.cs（同一个部分类），这里只放防火墙 / 网段 / 配置逻辑
public partial class MainForm : Form
{
    // ---------------- WLAN API ----------------
    [DllImport("wlanapi.dll")]
    static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);
    [DllImport("wlanapi.dll")]
    static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);
    [DllImport("wlanapi.dll")]
    static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);
    [DllImport("wlanapi.dll")]
    static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, int OpCode,
        IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);
    [DllImport("wlanapi.dll")]
    static extern void WlanFreeMemory(IntPtr pMemory);

    const int IfaceInfoSize = 532;

    // 接口描述在 WLAN_INTERFACE_INFO 里 offset 16，WCHAR[256]
    static string IfaceDesc(IntPtr addr)
    {
        try { return Marshal.PtrToStringUni((IntPtr)((long)addr + 16), 256).TrimEnd('\0').Trim(); }
        catch { return ""; }
    }

    // Wi-Fi Direct、移动热点这类虚拟适配器也会被 WlanEnumInterfaces 枚举到，
    // 它们连上时的 SSID 形如 DIRECT-xx-xxx，会把真实网卡的结果顶掉
    static bool IsVirtualIface(string d)
    {
        if (string.IsNullOrEmpty(d)) return false;
        string x = d.ToLowerInvariant();
        return x.Contains("virtual") || x.Contains("direct") || x.Contains("hosted")
            || x.Contains("虚拟") || x.Contains("直连");
    }

    static string GetCurrentSsid()
    {
        List<string> found = new List<string>();
        IntPtr handle = IntPtr.Zero;
        uint negotiated = 0;
        if (WlanOpenHandle(2, IntPtr.Zero, out negotiated, out handle) != 0) return null;
        try
        {
            IntPtr listPtr;
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out listPtr) != 0) return null;
            try
            {
                int count = Marshal.ReadInt32(listPtr);
                for (int i = 0; i < count; i++)
                {
                    long addr = (long)listPtr + 8 + (long)i * IfaceInfoSize;
                    if (IsVirtualIface(IfaceDesc((IntPtr)addr))) continue;
                    Guid guid = (Guid)Marshal.PtrToStructure((IntPtr)addr, typeof(Guid));
                    IntPtr data; uint size;
                    uint rc = WlanQueryInterface(handle, ref guid, 7, IntPtr.Zero, out size, out data, IntPtr.Zero);
                    if (rc != 0 || data == IntPtr.Zero) continue;
                    try
                    {
                        if (Marshal.ReadInt32(data, 0) != 1) continue;
                        int len = Marshal.ReadInt32(data, 520);
                        if (len <= 0 || len > 32) continue;
                        byte[] raw = new byte[len];
                        for (int k = 0; k < len; k++) raw[k] = Marshal.ReadByte(data, 524 + k);
                        string s = System.Text.Encoding.UTF8.GetString(raw).Trim();
                        if (s.IndexOf('\uFFFD') >= 0)
                        {
                            try { s = System.Text.Encoding.GetEncoding(936).GetString(raw).Trim(); } catch { }
                        }
                        if (s.Length > 0 && !found.Contains(s)) found.Add(s);
                    }
                    finally { WlanFreeMemory(data); }
                }
            }
            finally { WlanFreeMemory(listPtr); }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }

        if (found.Count == 0) return null;
        // 多张网卡都连着时优先返回命中目标列表的那个
        Cfg c0 = snap;
        if (c0 != null)
        {
            foreach (string s in found) if (IsTarget(c0, s)) return s;
        }
        return found[0];
    }

    // 当前"在哪个网络上"：无线返回 SSID，有线返回适配器名（系统里叫「以太网」）。
    // 有线没有 SSID，只认无线的话整条链路直接失效——自检还照样通过。
    static List<string> CurrentNetworks()
    {
        List<string> r = new List<string>();
        string ssid = null;
        try { ssid = GetCurrentSsid(); } catch { }
        foreach (string w in WiredNames()) if (!r.Contains(w)) r.Add(w);
        if (!string.IsNullOrEmpty(ssid) && !r.Contains(ssid)) r.Add(ssid);
        return r;
    }

    // 虚拟机网卡、VPN 虚拟网卡、蓝牙之类的「假网线」不算有线网络，
    // 否则网络列表里会冒出 VMnet1、Radmin VPN 这些用户根本不会去勾的东西
    static bool IsVirtualNic(NetworkInterface ni)
    {
        string s = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
        string[] keys = { "virtual", "vmware", "virtualbox", "hyper-v", "vethernet", "loopback",
            "tap-", "tun", "vpn", "radmin", "wireguard", "openvpn", "zerotier", "tailscale",
            "hamachi", "bluetooth", "npcap", "wintun", "pptp", "l2tp", "sstp", "虚拟", "直连" };
        foreach (string k in keys) if (s.Contains(k)) return true;
        return false;
    }

    // 有线网卡的连接名。系统里默认就叫「以太网」，第二块叫「以太网 2」，
    // 插上网线拿到地址才算数，没插线时不在列表里。
    public static List<string> WiredNames()
    {
        List<string> r = new List<string>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                NetworkInterfaceType ty = ni.NetworkInterfaceType;
                if (ty != NetworkInterfaceType.Ethernet && ty != NetworkInterfaceType.GigabitEthernet) continue;
                if (IsVirtualNic(ni)) continue;
                bool hasIp = false;
                try
                {
                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        if (ua.Address.ToString().StartsWith("169.254.")) continue;
                        hasIp = true; break;
                    }
                }
                catch { }
                if (hasIp && !r.Contains(ni.Name)) r.Add(ni.Name);
            }
        }
        catch { }
        return r;
    }

    static bool AnyTarget(Cfg c, List<string> names)
    {
        if (names == null) return false;
        foreach (string n in names) if (IsTarget(c, n)) return true;
        return false;
    }

    // 现在该不该拦：勾选的网络名命中就算；开了「有线一律拦」时，
    // 只要此刻插着网线（有真实的以太网卡在线）也算，不看连接名叫什么
    static bool TargetNow(Cfg c)
    {
        if (c == null) return false;
        if (c.WiredAny && WiredNames().Count > 0) return true;
        return AnyTarget(c, CurrentNetworks());
    }

    // ---------------- 配置 ----------------
    public class Cfg
    {
        public List<string> Apps = new List<string>();
        public List<string> Ssids = new List<string>();
        public bool Enabled = true;
        public bool AutoStart = false;
        public bool SelfTested = false;   // 跑过一次"自检通过"，检查清单里打勾用
        public bool WiredAny = false;     // 有线一律拦：只要插着网线（以太网）就触发，不看连接名
        public string RuleGroup = "WiFiGuard-Block";
        public int PollMs = 2000;

        // SSID(大写) -> 学到的本地网段，形如 "10.12.0.0/16,192.168.1.0/24"
        // 有它就按网段拦截（规则带 localip 限定），没有就退回按 WiFi 名的老办法
        public Dictionary<string, string> Subnets = new Dictionary<string, string>();

        public Cfg Clone()
        {
            Cfg c = new Cfg();
            c.Apps = new List<string>(Apps);
            c.Ssids = new List<string>(Ssids);
            c.Enabled = Enabled;
            c.AutoStart = AutoStart;
            c.SelfTested = SelfTested;
            c.WiredAny = WiredAny;
            c.RuleGroup = RuleGroup;
            c.PollMs = PollMs;
            foreach (KeyValuePair<string, string> kv in Subnets) c.Subnets[kv.Key] = kv.Value;
            return c;
        }

        public string SubnetOf(string ssid)
        {
            if (ssid == null) return null;
            string v;
            if (Subnets.TryGetValue(ssid.ToUpperInvariant(), out v)) return v;
            return null;
        }
    }

    static volatile Cfg snap;
    public static string installDir = @"C:\ProgramData\WiFiGuard";
    public static string dataDir;    // 配置和日志放这里（用户目录），重装/卸载不会丢勾选
    public static string cfgPath;
    public static string exePath;
    public static bool isAdmin = true;      // 没有管理员权限时只读：能看状态，不能改规则
    public static bool snapshotMode = false; // 截图自检用：不弹任何对话框
    static string stateMsg = "";
    static bool blocked = false;
    static DateTime suppressUntil = DateTime.MinValue;

    // 防火墙切换串行化 + 当前规则实际状态（供事件路径与轮询路径共用）
    static readonly object fwLock = new object();
    static volatile bool ruleOn = false;
    static long lastNetTicks = 0;

    // 上次重建规则的时间：COM 读不到规则时用它限速，别每轮都重建
    static DateTime lastRebuild = DateTime.MinValue;
    static int tickCount = 0;

    static string NetshPath()
    {
        string full = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\netsh.exe");
        return File.Exists(full) ? full : "netsh.exe";
    }

    static bool RunNetsh(string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(NetshPath(), "advfirewall firewall " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return false;
                if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return false; }
                return p.ExitCode == 0;
            }
        }
        catch { return false; }
    }

    // netsh 的输出编码各系统不一致（这台机器是 UTF-8，老系统是本地代码页）。
    // 以前固定按本地编码解码，中文标签整行变乱码，一条 WiFi 都解析不出来，
    // 所以这里拿原始字节，先按 UTF-8 严格解码，不合法再退回本地代码页。
    static string RunNetshText(string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(NetshPath(), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return "";
                MemoryStream ms = new MemoryStream();
                Stream s = p.StandardOutput.BaseStream;
                byte[] buf = new byte[4096];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                p.WaitForExit(8000);
                byte[] raw = ms.ToArray();
                try { return new System.Text.UTF8Encoding(false, true).GetString(raw); }
                catch
                {
                    try { return System.Text.Encoding.GetEncoding(936).GetString(raw); }
                    catch { return System.Text.Encoding.Default.GetString(raw); }
                }
            }
        }
        catch { return ""; }
    }

    static bool HasApps()
    {
        Cfg c = snap;
        return c != null && c.Apps.Count > 0;
    }

    static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(dataDir);
            string p = Path.Combine(dataDir, "guard.log");
            File.AppendAllText(p, DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + msg + "\r\n",
                System.Text.Encoding.UTF8);
            FileInfo fi = new FileInfo(p);
            if (fi.Length > 256 * 1024)
            {
                string[] lines = File.ReadAllLines(p);
                int keep = Math.Min(300, lines.Length);
                string[] tail = new string[keep];
                Array.Copy(lines, lines.Length - keep, tail, 0, keep);
                File.WriteAllLines(p, tail, System.Text.Encoding.UTF8);
            }
        }
        catch { }
    }

    // ---------------- 网段（档 C 的核心） ----------------
    // 思路：不再靠「什么时候开规则组」，而是让规则本身带上 localip 限定。
    // 连在目标 WiFi 上时本机地址落在该网段里，规则命中 → 拦；
    // 连别的 WiFi 或走流量时本机地址不在范围内 → 规则天然不命中 → 放行。
    // 这样即使读不到 SSID、切换有延迟，也不会误拦。

    static int MaskToPrefix(IPAddress mask)
    {
        byte[] b = mask.GetAddressBytes();
        int n = 0;
        foreach (byte x in b)
        {
            for (int i = 7; i >= 0; i--)
            {
                if ((x & (1 << i)) != 0) n++;
                else return n;
            }
        }
        return n;
    }

    // 取本机所有在用网卡（无线、有线、VPN）的 IPv4 网段，形如 10.12.0.0/16
    // 本机当前所有在用网卡的网段（无线、有线、VPN 都算）。
    // 双网卡时只取无线的网段，流量从网线跑出去就漏拦了，所以这里全收。
    static List<string> ActiveCidrs()
    {
        List<string> r = new List<string>();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                IPInterfaceProperties ip;
                try { ip = ni.GetIPProperties(); } catch { continue; }
                foreach (UnicastIPAddressInformation ua in ip.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                    if (ua.Address.ToString().StartsWith("169.254.")) continue;  // DHCP 没拿到地址时的自分配地址
                    IPAddress mask;
                    try { mask = ua.IPv4Mask; } catch { continue; }
                    if (mask == null) continue;
                    int prefix = MaskToPrefix(mask);
                    // 掩码比 /8 更宽（0.0.0.0 那种）说明没拿到正确掩码，跳过
                    if (prefix < 8 || prefix > 32) continue;
                    byte[] a = ua.Address.GetAddressBytes();
                    byte[] m = mask.GetAddressBytes();
                    byte[] net = new byte[4];
                    for (int i = 0; i < 4; i++) net[i] = (byte)(a[i] & m[i]);
                    string cidr = new IPAddress(net).ToString() + "/" + prefix;
                    if (!r.Contains(cidr)) r.Add(cidr);
                }
            }
        }
        catch { }
        r.Sort(StringComparer.Ordinal);
        return r;
    }

    // 目标 WiFi 已登记的所有网段，拼成 netsh 的 localip 参数
    static string CidrsFor(Cfg c)
    {
        if (c == null) return "";
        List<string> all = new List<string>();
        foreach (string s in c.Ssids)
        {
            string v = c.SubnetOf(s);
            if (string.IsNullOrEmpty(v)) continue;
            foreach (string one in v.Split(','))
            {
                string t = one.Trim();
                if (t.Length > 0 && !all.Contains(t)) all.Add(t);
            }
        }
        return string.Join(",", all.ToArray());
    }

    static bool CidrInScope(List<string> live, string configured)
    {
        if (live == null || live.Count == 0 || string.IsNullOrEmpty(configured)) return false;
        foreach (string one in configured.Split(','))
        {
            string t = one.Trim();
            if (t.Length > 0 && live.Contains(t)) return true;
        }
        return false;
    }

    // 在勾选的 WiFi 上记住它的网段。网段变了就改配置，并立刻把新网段写进规则；
    // 网段没变也要走一次对齐——以前这里「没变就直接返回」，
    // 结果刚勾上的网络沿用上一轮的旧网段，出现「勾了却不拦」。
    static void LearnSubnet(Cfg c, string ssid)
    {
        if (c == null || ssid == null || ssid.Length == 0) return;
        if (!IsTarget(c, ssid)) return;
        List<string> live = ActiveCidrs();
        if (live.Count == 0) return;

        string joined = string.Join(",", live.ToArray());
        string old = c.SubnetOf(ssid);
        bool changed = !string.Equals(old, joined, StringComparison.OrdinalIgnoreCase);
        if (changed)
        {
            Cfg nc = c.Clone();
            nc.Subnets[ssid.ToUpperInvariant()] = joined;
            snap = nc;
            SaveCfg();
            Log("记住网段 " + ssid + " = " + joined + (old == null ? "（新增）" : "（由 " + old + " 变更）"));
            // 配置变了就立刻把规则对过去；没变就交给后台的定期核对，别每轮都扫规则表
            SyncRules(true);
        }
    }

    // 用防火墙 COM 接口读规则组真实状态，避免解析本地化的 netsh 文本
    // found=false 表示 COM 本身读不了（换机器/权限问题），此时不要据此重建规则
    static bool? GroupEnabledNow(out bool found)
    {
        found = false;
        Cfg c = snap;
        if (c == null) return null;
        try
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (t == null) return null;
            object pol = Activator.CreateInstance(t);
            if (pol == null) return null;
            object rules = pol.GetType().InvokeMember("Rules",
                System.Reflection.BindingFlags.GetProperty, null, pol, null);
            object enumObj = rules.GetType().InvokeMember("_NewEnum",
                System.Reflection.BindingFlags.GetProperty, null, rules, null);
            System.Collections.IEnumerator it = enumObj as System.Collections.IEnumerator;
            if (it == null) return null;
            int on = 0, off = 0;
            while (it.MoveNext())
            {
                object r = it.Current;
                if (r == null) continue;
                object g = r.GetType().InvokeMember("Grouping",
                    System.Reflection.BindingFlags.GetProperty, null, r, null);
                string gs = g as string;
                if (gs == null || !string.Equals(gs, c.RuleGroup, StringComparison.OrdinalIgnoreCase)) continue;
                object e = r.GetType().InvokeMember("Enabled",
                    System.Reflection.BindingFlags.GetProperty, null, r, null);
                if (e is bool) { if ((bool)e) on++; else off++; }
            }
            found = true;
            if (on + off == 0) return null;   // COM 能用，但组里一条规则都没有
            return off == 0;
        }
        catch { found = false; return null; }
    }

    // ---------------- 防火墙规则（COM 建删） ----------------
    // 注意：这个 Windows 版本的 netsh 里 add rule / delete rule 都不接受 group= 参数，
    // 会直接报「'group' is not a valid argument」。所以规则的建和删一律走防火墙 COM 接口，
    // netsh 只用来开关整个规则组（set rule group="X" new enable=... 这个语法是有效的）。
    static object FwPolicy()
    {
        Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
        if (t == null) return null;
        return Activator.CreateInstance(t);
    }

    static object FwRules(object pol)
    {
        if (pol == null) return null;
        return pol.GetType().InvokeMember("Rules", System.Reflection.BindingFlags.GetProperty, null, pol, null);
    }

    static object FwGet(object o, string name)
    {
        if (o == null) return null;
        return o.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, o, null);
    }

    static void FwSet(object o, string name, object val)
    {
        o.GetType().InvokeMember(name, System.Reflection.BindingFlags.SetProperty, null, o, new object[] { val });
    }

    // 删掉组内全部规则，返回是否成功走到枚举那一步
    static bool DeleteGroupRules(string group)
    {
        try
        {
            object rules = FwRules(FwPolicy());
            if (rules == null) return false;
            object eo = rules.GetType().InvokeMember("_NewEnum", System.Reflection.BindingFlags.GetProperty, null, rules, null);
            System.Collections.IEnumerator it = eo as System.Collections.IEnumerator;
            if (it == null) return false;
            List<string> names = new List<string>();
            while (it.MoveNext())
            {
                object r = it.Current;
                if (r == null) continue;
                string g = FwGet(r, "Grouping") as string;
                if (g == null || !string.Equals(g, group, StringComparison.OrdinalIgnoreCase)) continue;
                string n = FwGet(r, "Name") as string;
                if (n != null) names.Add(n);
            }
            foreach (string n in names)
            {
                try
                {
                    rules.GetType().InvokeMember("Remove", System.Reflection.BindingFlags.InvokeMethod, null, rules, new object[] { n });
                }
                catch { }
            }
            return true;
        }
        catch { return false; }
    }

    // 建一条出站拦截规则。cidrs 非空时只对本机落在这些网段里时生效
    static bool AddRuleCom(string name, string app, string cidrs, bool enable, string group)
    {
        try
        {
            Type tRule = Type.GetTypeFromProgID("HNetCfg.FWRule");
            if (tRule == null) return false;
            object r = Activator.CreateInstance(tRule);
            FwSet(r, "Name", name);
            FwSet(r, "Grouping", group);
            FwSet(r, "Description", "WiFiGuard 自动生成的规则，请勿手动修改");
            FwSet(r, "Direction", 2);            // 2 = 出站（1 是入站！写错等于拦了个寂寞）
            FwSet(r, "Action", 0);               // 0 = 阻止
            FwSet(r, "ApplicationName", app);
            FwSet(r, "Enabled", enable);
            FwSet(r, "Profiles", 0x7FFFFFFF);    // 域/专用/公用全生效
            FwSet(r, "Protocol", 256);           // 256 = 任意协议
            FwSet(r, "InterfaceTypes", "All");
            if (cidrs.Length > 0) FwSet(r, "LocalAddresses", cidrs);

            object rules = FwRules(FwPolicy());
            if (rules == null) return false;
            rules.GetType().InvokeMember("Add", System.Reflection.BindingFlags.InvokeMethod, null, rules, new object[] { r });
            return true;
        }
        catch (Exception ex)
        {
            string m = ex.Message;
            if (ex.InnerException != null) m = ex.InnerException.Message;
            Log("建规则失败 " + Path.GetFileName(app) + "：" + m);
            return false;
        }
    }

    // 建规则。cidrs 非空时只对本机落在这些网段里时生效；
    // cidrs 为空表示「不限地址」——只在「勾了当前这个网络、但还没记住它的网段」时用：
    // 这时候没法按地址判，就先全拦，宁可误拦也不能漏拦。
    static bool BuildRules(string cidrs, bool enableAlways)
    {
        Cfg c = snap;
        if (c == null) return false;
        DeleteGroupRules(c.RuleGroup);
        bool allOk = true;
        int idx = 0;
        foreach (string app in c.Apps)
        {
            idx++;
            string name = "WiFiGuard-" + idx + "-" + Path.GetFileName(app);
            if (!AddRuleCom(name, app, cidrs, enableAlways, c.RuleGroup)) allOk = false;
        }
        return allOk;
    }

    // 规则集必须与现场一致：程序清单、网段清单、开关状态。
    // 没有网段但正连在勾选的网络上 → 建「不限地址」的规则先拦（fail-closed）
    static bool RebuildRules()
    {
        Cfg c = snap;
        if (c == null || !isAdmin) return false;
        lock (fwLock)
        {
            DeleteGroupRules(c.RuleGroup);
            bool target = TargetNow(c);

            if (c.Apps.Count == 0 || (c.Ssids.Count == 0 && !c.WiredAny))
            {
                ruleOn = false;
                Log("清空规则：" + (c.Apps.Count == 0 ? "没有程序" : "没有触发网络"));
                return true;
            }
            bool want = c.Enabled && DateTime.Now >= suppressUntil && target;
            bool ok = BuildRules("", want);
            ruleOn = ok && want;
            Log("重建规则 " + c.Apps.Count + " 条，按网络名开关" + (want ? "（已开启）" : "（先关着）"));
            return ok;
        }
    }

    // 让防火墙和配置对齐：网段不同就原地改（不删不建，切换没有空窗），
    // 组里没规则才重建；开关状态不对就拨回来。
    static bool SyncRules(bool allowRebuild)
    {
        Cfg c = snap;
        if (c == null || !isAdmin) return false;
        lock (fwLock)
        {
            bool target = TargetNow(c);

            if (c.Apps.Count == 0 || (c.Ssids.Count == 0 && !c.WiredAny))
            {
                DeleteGroupRules(c.RuleGroup);
                ruleOn = false;
                return true;
            }

            bool found;
            bool? real = GroupEnabledNow(out found);
            if (real == null)
            {
                // 组里一条规则都没有，或 COM 读不到：重建，但别每轮都来一次
                if (!allowRebuild && (DateTime.Now - lastRebuild).TotalSeconds < 30) return true;
                lastRebuild = DateTime.Now;
                return RebuildRules();
            }

            bool want = c.Enabled && DateTime.Now >= suppressUntil && target;
            if (real.Value != want) return SetGroupForced(want);
            ruleOn = want;
            return true;
        }
    }

    // 读组内第一条规则的本机地址段，用来判断规则里的网段是不是旧的
    static string GroupAddrsNow()
    {
        Cfg c = snap;
        if (c == null) return "";
        try
        {
            object rules = FwRules(FwPolicy());
            if (rules == null) return "";
            object eo = rules.GetType().InvokeMember("_NewEnum",
                System.Reflection.BindingFlags.GetProperty, null, rules, null);
            System.Collections.IEnumerator it = eo as System.Collections.IEnumerator;
            if (it == null) return "";
            while (it.MoveNext())
            {
                object r = it.Current;
                if (r == null) continue;
                string g = FwGet(r, "Grouping") as string;
                if (g == null || !string.Equals(g, c.RuleGroup, StringComparison.OrdinalIgnoreCase)) continue;
                object a = FwGet(r, "LocalAddresses");
                if (a == null) return "";
                string s = a as string;
                if (s != null) return s;
                string[] arr = a as string[];
                if (arr != null) return string.Join(",", arr);
                return "";
            }
        }
        catch { }
        return "";
    }

    // 原地把组内规则的网段换成 cidrs，返回改到的条数（-1 = 读不到规则表）
    static int SetGroupAddrsCom(string group, string cidrs)
    {
        try
        {
            object rules = FwRules(FwPolicy());
            if (rules == null) return -1;
            object eo = rules.GetType().InvokeMember("_NewEnum",
                System.Reflection.BindingFlags.GetProperty, null, rules, null);
            System.Collections.IEnumerator it = eo as System.Collections.IEnumerator;
            if (it == null) return -1;
            int n = 0;
            while (it.MoveNext())
            {
                object r = it.Current;
                if (r == null) continue;
                string g = FwGet(r, "Grouping") as string;
                if (g == null || !string.Equals(g, group, StringComparison.OrdinalIgnoreCase)) continue;
                try { FwSet(r, "LocalAddresses", cidrs); n++; }
                catch { }
            }
            return n;
        }
        catch { return -1; }
    }

    static List<string> SplitAddrs(string s)
    {
        List<string> r = new List<string>();
        if (string.IsNullOrEmpty(s)) return r;
        foreach (string one in s.Split(','))
        {
            string t = one.Trim();
            if (t.Length > 0 && !r.Contains(t)) r.Add(t);
        }
        return r;
    }

    // 两组网段是否等价（顺序、大小写、空格都不算差异）
    static bool SameAddrs(string a, string b)
    {
        List<string> x = SplitAddrs(a), y = SplitAddrs(b);
        if (x.Count != y.Count) return false;
        foreach (string s in x) if (!y.Contains(s)) return false;
        return true;
    }

    // 用 COM 直接改组内每条规则的 Enabled，返回改到的条数（-1 = 读不到规则表）。
    // 之所以不用 netsh：set rule group= 在某些系统上会返回成功却什么都没改，
    // 结果就是「界面说在拦、实际上规则没生效」，自检也据此误判。
    static int SetGroupEnabledCom(string group, bool enable)
    {
        try
        {
            object rules = FwRules(FwPolicy());
            if (rules == null) return -1;
            object eo = rules.GetType().InvokeMember("_NewEnum",
                System.Reflection.BindingFlags.GetProperty, null, rules, null);
            System.Collections.IEnumerator it = eo as System.Collections.IEnumerator;
            if (it == null) return -1;
            int n = 0;
            while (it.MoveNext())
            {
                object r = it.Current;
                if (r == null) continue;
                string g = FwGet(r, "Grouping") as string;
                if (g == null || !string.Equals(g, group, StringComparison.OrdinalIgnoreCase)) continue;
                try { FwSet(r, "Enabled", enable); n++; }
                catch { }
            }
            return n;
        }
        catch { return -1; }
    }

    static bool SetBlock(bool on)
    {
        Cfg c = snap;
        if (c == null || c.Apps.Count == 0) return false;
        lock (fwLock)
        {
            return SetGroupForced(on);
        }
    }

    // 不管内存标记，直接下发。用于漂移修正和上电后第一次对齐
    static bool SetGroupForced(bool on)
    {
        Cfg c = snap;
        if (c == null || c.Apps.Count == 0) return false;

        int n = SetGroupEnabledCom(c.RuleGroup, on);
        if (n <= 0)
        {
            // COM 不可用（换机器/权限问题）时才退回 netsh
            RunNetsh("set rule group=\"" + c.RuleGroup + "\" new enable=" + (on ? "yes" : "no"));
        }

        // 不信返回值，回读一次真实状态
        bool found;
        bool? real = GroupEnabledNow(out found);
        bool ok = !(found && real.HasValue && real.Value != on);
        if (ok) ruleOn = on;
        return ok;
    }

    // ---------------- 网络变化事件：先拦后判（fail-closed） ----------------
    static void StartNetWatcher()
    {
        try
        {
            NetworkChange.NetworkAddressChanged += NetChangedHandler;
            NetworkChange.NetworkAvailabilityChanged += NetChangedHandler;
        }
        catch { }
    }

    static void NetChangedHandler(object sender, EventArgs e)
    {
        // 一次切换会连续触发多个事件（IP、DNS、可用性），300ms 内只处理第一次
        long now = DateTime.Now.Ticks;
        long prev = Interlocked.Read(ref lastNetTicks);
        if (now - prev < 3000000L) return;
        if (Interlocked.CompareExchange(ref lastNetTicks, now, prev) != prev) return;

        ThreadPool.QueueUserWorkItem(delegate(object st) { EmergencyConfirm(); });
    }

    static volatile bool emergencyBusy = false;

    // 网络一变就立刻对齐一次规则开关（判定只看网络名，所以这里不需要别的判断）
    static void EmergencyConfirm()
    {
        if (emergencyBusy) return;
        emergencyBusy = true;
        try
        {
            Cfg c = snap;
            if (c == null || !c.Enabled || c.Apps.Count == 0 || c.Ssids.Count == 0) return;
            if (DateTime.Now < suppressUntil) return;
            SyncRules(true);
        }
        finally
        {
            emergencyBusy = false;
        }
    }

    static bool IsTarget(Cfg c, string ssid)
    {
        if (ssid == null || c == null) return false;
        foreach (string t in c.Ssids)
            if (string.Equals(t, ssid.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static string AppNames(Cfg c)
    {
        if (c == null || c.Apps.Count == 0) return "未配置";
        List<string> n = new List<string>();
        foreach (string a in c.Apps) n.Add(Path.GetFileNameWithoutExtension(a));
        return string.Join("、", n.ToArray());
    }

    // ---------------- 配置文件 ----------------
    static string B64E(string s)
    {
        try { return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)); }
        catch { return ""; }
    }

    static string B64D(string s)
    {
        try { return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
        catch { return ""; }
    }

    // SSID 里可能有 = ; 这类字符，存配置时把名字 base64 一下
    static string SubnetsLine(Cfg c)
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<string, string> kv in c.Subnets)
            parts.Add(B64E(kv.Key) + "=" + kv.Value);
        return string.Join(";", parts.ToArray());
    }

    static void LoadCfg()
    {
        Cfg c = new Cfg();
        string p = cfgPath;
        if (!File.Exists(p)) p = Path.Combine(exePath.Substring(0, exePath.LastIndexOf('\\')), "config.ini");
        if (File.Exists(p))
        {
            foreach (string line in File.ReadAllLines(p, System.Text.Encoding.UTF8))
            {
                string t = line.Trim();
                if (t.Length == 0 || t.StartsWith("#") || t.StartsWith(";") || t.StartsWith("[")) continue;
                int eq = t.IndexOf('=');
                if (eq < 0) continue;
                string k = t.Substring(0, eq).Trim().ToLowerInvariant();
                string v = t.Substring(eq + 1).Trim();
                if (k == "apps")
                {
                    c.Apps.Clear();
                    foreach (string s in v.Split(';')) { if (s.Trim().Length > 0) c.Apps.Add(s.Trim()); }
                }
                else if (k == "ssids")
                {
                    c.Ssids.Clear();
                    foreach (string s in v.Split(',')) { if (s.Trim().Length > 0) c.Ssids.Add(s.Trim()); }
                }
                else if (k == "subnets")
                {
                    c.Subnets.Clear();
                    foreach (string s in v.Split(';'))
                    {
                        // key 是 base64，末尾可能带 = 号填充（SSID 长度不同，填充也不同）。
                        // 以前拿第一个 = 当分隔符，key 解出来是空，学过的网段重启后全部丢失，
                        // 表现就是「勾了却不拦」。这里按「= 后面必须是一串数字/点/斜杠/逗号」来认分隔符。
                        System.Text.RegularExpressions.Match mm =
                            System.Text.RegularExpressions.Regex.Match(s.Trim(), @"^(.+?)=([0-9][0-9.,/]*)$");
                        if (!mm.Success) continue;
                        string key = B64D(mm.Groups[1].Value).Trim().ToUpperInvariant();
                        string val = mm.Groups[2].Value.Trim();
                        if (key.Length > 0 && val.Length > 0) c.Subnets[key] = val;
                    }
                }
                else if (k == "enabled") c.Enabled = (v == "1");
                else if (k == "autostart") c.AutoStart = (v == "1");
                else if (k == "selftested") c.SelfTested = (v == "1");
                else if (k == "wiredany") c.WiredAny = (v == "1");
                else if (k == "rulegroup" && v.Length > 0) c.RuleGroup = v;
                else if (k == "pollms")
                {
                    int pm; if (int.TryParse(v, out pm) && pm >= 500 && pm <= 30000) c.PollMs = pm;
                }
            }
        }
        snap = c;
    }

    static void SaveCfg()
    {
        try
        {
            Cfg c = snap;
            string text = "[Guard]\n"
                + "Apps=" + string.Join(";", c.Apps.ToArray()) + "\n"
                + "Ssids=" + string.Join(",", c.Ssids.ToArray()) + "\n"
                + "Subnets=" + SubnetsLine(c) + "\n"
                + "Enabled=" + (c.Enabled ? "1" : "0") + "\n"
                + "AutoStart=" + (c.AutoStart ? "1" : "0") + "\n"
                + "SelfTested=" + (c.SelfTested ? "1" : "0") + "\n"
                + "WiredAny=" + (c.WiredAny ? "1" : "0") + "\n"
                + "RuleGroup=" + c.RuleGroup + "\n"
                + "PollMs=" + c.PollMs + "\n"
                + "Tray=1\n";
            Directory.CreateDirectory(Path.GetDirectoryName(cfgPath));
            File.WriteAllText(cfgPath, text, System.Text.Encoding.UTF8);
        }
        catch { }
    }

    // ---------------- 开机自启 ----------------
    static string TaskCmd(string sub)
    {
        return "/" + sub + " /TN \"WiFiGuard\" ";
    }

    static string InstalledExe()
    {
        return Path.Combine(@"C:\ProgramData\WiFiGuard", "WiFiGuard.exe");
    }

    static bool AutoStartOn()
    {
        string exe = InstalledExe();
        if (!File.Exists(exe)) return false;
        string tr = "\"" + exe + " --tray\"";
        string args = "/Create /TN \"WiFiGuard\" /TR " + tr + " /SC ONLOGON /RL HIGHEST /F";
        return RunCmd("schtasks.exe", args);
    }

    static bool AutoStartOff()
    {
        return RunCmd("schtasks.exe", "/Delete /TN \"WiFiGuard\" /F");
    }

    static bool RunCmd(string exe, string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return false;
                if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return false; }
                return p.ExitCode == 0;
            }
        }
        catch { return false; }
    }

    // 系统代理开着的时候，被拦程序的流量可能从代理进程出去，规则拦不住
    static string ProxyWarning()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
            {
                if (k == null) return null;
                object en = k.GetValue("ProxyEnable");
                object srv = k.GetValue("ProxyServer");
                if (en is int && (int)en == 1 && srv is string && ((string)srv).Trim().Length > 0)
                    return "检测到系统代理 " + ((string)srv).Trim() + "，被拦程序若走代理可能绕过拦截";
            }
        }
        catch { }
        return null;
    }

    // 开机自启任务是否真的存在：true 存在 / false 不存在 / null 查不了
    static bool? AutoStartState()
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"WiFiGuard\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return null;
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return null; }
                return p.ExitCode == 0;
            }
        }
        catch { return null; }
    }
    // 一键诊断：把此刻「在哪个网络、什么地址段、规则什么状态」写成文本。
    // 换台机器出问题时，把这个文件发回来就能定位，不用猜。
    public static void WriteNetInfo(string path)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        try
        {
            LoadCfg();
            Cfg c = snap;
            sb.AppendLine("WiFiGuard 诊断  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("管理员权限：" + (isAdmin ? "是" : "否") + "   版本：2.3");
            sb.AppendLine();

            sb.AppendLine("【当前网络名】（判定就看这里）");
            List<string> names = CurrentNetworks();
            if (names.Count == 0) sb.AppendLine("  （没有读到任何网络）");
            foreach (string n in names) sb.AppendLine("  " + n + (IsTarget(c, n) ? "   ← 命中触发网络" : ""));

            sb.AppendLine();
            sb.AppendLine("【有线一律拦】" + (c != null && c.WiredAny ? "开" : "关")
                + "   当前有线网卡：" + WiredNames().Count + " 块"
                + "   现在是否触发拦截：" + (TargetNow(c) ? "是" : "否"));

            sb.AppendLine();
            sb.AppendLine("【本机在用网卡】");
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string addr = "";
                    try
                    {
                        foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                            string one = ua.Address.ToString();
                            try { one += "/" + MaskToPrefix(ua.IPv4Mask); } catch { }
                            addr += (addr.Length == 0 ? "" : ", ") + one;
                        }
                    }
                    catch { }
                    sb.AppendLine("  " + ni.Name + "   类型=" + ni.NetworkInterfaceType
                        + "   地址=" + (addr.Length == 0 ? "（无 IPv4）" : addr));
                }
            }
            catch { }

            sb.AppendLine();
            sb.AppendLine("【规则使用的地址段】" + string.Join(", ", ActiveCidrs().ToArray()));
            if (c != null)
            {
                sb.AppendLine("【防火墙规则组】" + c.RuleGroup);
                bool found;
                bool? on = GroupEnabledNow(out found);
                sb.AppendLine("  规则已开启：" + (on == null ? "读不到（可能没权限）" : on.Value ? "是" : "否")
                    + "   规则里的地址段：" + (GroupAddrsNow().Trim().Length == 0 ? "（不限）" : GroupAddrsNow()));
                sb.AppendLine();
                sb.AppendLine("【配置】开关=" + (c.Enabled ? "开" : "关")
                    + "  自启=" + (c.AutoStart ? "开" : "关")
                    + "  轮询=" + c.PollMs + "ms");
                sb.AppendLine("  受管程序：" + (c.Apps.Count == 0 ? "（无）" : ""));
                foreach (string a in c.Apps) sb.AppendLine("    " + a + (File.Exists(a) ? "" : "   ← 文件已不存在"));
                sb.AppendLine("  触发网络：" + (c.Ssids.Count == 0 ? "（无）" : ""));
                foreach (string s in c.Ssids) sb.AppendLine("    " + s);
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine("诊断出错：" + ex.Message);
        }
        try
        {
            File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        }
        catch { }
    }

    // ---------------- 后台守护 ----------------
    // 只做两件事：在勾选的网络上记住网段；把规则状态对回配置。
    // 拦不拦只由「本机地址是否落在勾选网络的网段里」决定，
    // 不再按 WiFi 名开关整组规则——那样一旦网段清单变旧，就会出现勾了不拦、没勾反拦。
    static void Worker()
    {
        while (true)
        {
            Cfg c = snap;
            List<string> names = null;
            try { names = CurrentNetworks(); } catch { }
            bool target = TargetNow(c);
            bool sup = DateTime.Now < suppressUntil;

            // 判定只看“现在连的网络名在不在勾选里”，规则本身不限地址，
            // 所以换网段、插网线、开 VPN 都不影响拦截
            bool canEnforce = c != null && c.Apps.Count > 0 && (c.Ssids.Count > 0 || c.WiredAny);
            bool want = c != null && c.Enabled && !sup && canEnforce && target;

            tickCount++;
            // 状态不对立刻对；其余每 4 轮核一次规则表
            bool needSync = (want != ruleOn) || (tickCount % 4 == 0);
            if (isAdmin && c != null && needSync && c.Apps.Count > 0) SyncRules(true);

            // 规则只在「在触发网络上」时才有开着的可能，所以这里不必再判网段
            blocked = ruleOn && !sup;

            if (c == null || !c.Enabled) stateMsg = "已关闭";
            else if (sup) stateMsg = "临时放行中";
            else if (c.Apps.Count == 0) stateMsg = "还没选程序";
            else if (c.Ssids.Count == 0 && !c.WiredAny) stateMsg = "还没选网络";
            else if (!target && c.WiredAny && WiredNames().Count == 0) stateMsg = "开了有线拦截，但没插网线";
            else if (!target) stateMsg = "当前不在勾选的网络上，已放行";
            else if (blocked) stateMsg = "已暂停 " + AppNames(c) + " 联网";
            else stateMsg = "在这个网络上，但规则没开";

            Thread.Sleep(c == null ? 2000 : Math.Max(500, c.PollMs));
        }
    }
}
