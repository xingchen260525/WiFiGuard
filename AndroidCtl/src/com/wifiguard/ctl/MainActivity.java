package com.wifiguard.ctl;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.graphics.Rect;
import android.graphics.Typeface;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.Editable;
import android.text.TextWatcher;
import android.util.Base64;
import android.view.View;
import android.view.ViewTreeObserver;
import android.widget.Button;
import android.widget.CompoundButton;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.ListView;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.regex.Pattern;

public class MainActivity extends Activity {

    private static final String SEP = "@@@SEP@@@";

    private TextView tvStatus, tvSsid, tvMeta, tvRoot, tvAppHint, tvWifiHint;
    private ImageView imgDot;
    private Switch swEnable;
    private EditText etSearch;
    private ListView lvApps, lvWifi;
    private Button btnSelf, btnLog;
    private TextView tvRefresh, tvAddWifi;
    private View bottomArea;

    private AppAdapter appAdapter;
    private WifiAdapter wifiAdapter;

    private final ExecutorService pool = Executors.newCachedThreadPool();
    private final Handler ui = new Handler(Looper.getMainLooper());

    private boolean suppressSwitch = false;
    private boolean resumed = false;
    private String curSsid = "";
    private String lastRaw = "";
    private List<Models.Wifi> wifiData = new ArrayList<Models.Wifi>();

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        setContentView(R.layout.activity_main);

        tvStatus = (TextView) findViewById(R.id.tvStatus);
        tvSsid = (TextView) findViewById(R.id.tvSsid);
        tvMeta = (TextView) findViewById(R.id.tvMeta);
        tvRoot = (TextView) findViewById(R.id.tvRoot);
        tvAppHint = (TextView) findViewById(R.id.tvAppHint);
        tvWifiHint = (TextView) findViewById(R.id.tvWifiHint);
        imgDot = (ImageView) findViewById(R.id.imgDot);
        swEnable = (Switch) findViewById(R.id.swEnable);
        etSearch = (EditText) findViewById(R.id.etSearch);
        lvApps = (ListView) findViewById(R.id.lvApps);
        lvWifi = (ListView) findViewById(R.id.lvWifi);
        btnSelf = (Button) findViewById(R.id.btnSelf);
        btnLog = (Button) findViewById(R.id.btnLog);
        tvRefresh = (TextView) findViewById(R.id.tvRefresh);
        tvAddWifi = (TextView) findViewById(R.id.tvAddWifi);
        bottomArea = findViewById(R.id.bottomArea);

        appAdapter = new AppAdapter(this);
        lvApps.setAdapter(appAdapter);
        wifiAdapter = new WifiAdapter(this);
        lvWifi.setAdapter(wifiAdapter);

        etSearch.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int a, int b2, int c) { }
            @Override public void onTextChanged(CharSequence s, int a, int b2, int c) { }
            @Override public void afterTextChanged(Editable s) {
                appAdapter.filter(s == null ? "" : s.toString());
                tvAppHint.setText(appAdapter.getCount() + " 个");
            }
        });

        swEnable.setOnCheckedChangeListener(new CompoundButton.OnCheckedChangeListener() {
            @Override
            public void onCheckedChanged(CompoundButton v, boolean checked) {
                if (suppressSwitch) return;
                setEnable(checked);
            }
        });

        lvApps.setOnItemClickListener(new android.widget.AdapterView.OnItemClickListener() {
            @Override
            public void onItemClick(android.widget.AdapterView<?> p, View v, int pos, long id) {
                toggleApp(pos);
            }
        });

        lvWifi.setOnItemClickListener(new android.widget.AdapterView.OnItemClickListener() {
            @Override
            public void onItemClick(android.widget.AdapterView<?> p, View v, int pos, long id) {
                toggleWifi(pos);
            }
        });

        tvRefresh.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { loadAll(); }
        });

        tvAddWifi.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { addWifiDialog(); }
        });

        btnSelf.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { showOutput("自检结果", "selftest", 40); }
        });

        btnLog.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) { showOutput("运行日志", "log", 20); }
        });

        // 键盘弹出时把下半区收起来，列表独占空间，不要被顶得乱跳
        final View root = findViewById(R.id.root);
        root.getViewTreeObserver().addOnGlobalLayoutListener(new ViewTreeObserver.OnGlobalLayoutListener() {
            @Override
            public void onGlobalLayout() {
                Rect r = new Rect();
                root.getWindowVisibleDisplayFrame(r);
                int screenH = root.getRootView().getHeight();
                boolean kb = (screenH - r.bottom) > dp(120);
                int want = kb ? View.GONE : View.VISIBLE;
                if (bottomArea.getVisibility() != want) bottomArea.setVisibility(want);
            }
        });

        // 排错用：长按状态文字看原始输出
        tvStatus.setOnLongClickListener(new View.OnLongClickListener() {
            @Override
            public boolean onLongClick(View v) {
                showRaw();
                return true;
            }
        });

        loadAll();
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        ui.removeCallbacks(tick);
        ui.postDelayed(tick, 1200);
    }

    @Override
    protected void onPause() {
        super.onPause();
        resumed = false;
        ui.removeCallbacks(tick);
    }

    /** 前台每 2.5 秒同步一次，退出界面立刻停，不在后台跑任何东西。 */
    private final Runnable tick = new Runnable() {
        @Override
        public void run() {
            if (!resumed) return;
            pool.execute(new Runnable() {
                @Override
                public void run() {
                    pollOnce();
                    ui.postDelayed(tick, 2500);
                }
            });
        }
    };

    @Override
    protected void onDestroy() {
        super.onDestroy();
        resumed = false;
        ui.removeCallbacks(tick);
        pool.shutdownNow();
    }

    /** 轻量同步：只读勾选清单 + 状态，不重扫应用列表，所以不会跳屏。 */
    private void pollOnce() {
        final Shell.R r = Shell.exec(
                "cat " + Shell.DIR + "/config/apps.txt 2>/dev/null; echo '" + SEP + "'; "
                        + "sh " + Shell.WG + " status", 12);

        String[] parts = r.out.split(Pattern.quote(SEP), -1);
        final Set<String> sel = parseSelPkgs(parts.length > 0 ? parts[0] : "");
        final Map<String, String> st = parseStatus(parts.length > 1 ? parts[1] : "");

        ui.post(new Runnable() {
            @Override
            public void run() {
                if (appAdapter != null) appAdapter.applySel(sel);
                applyStatus(st, false);
            }
        });
    }

    // ---------------- 读取 ----------------

    /**
     * 应用列表由 App 自己枚举（PackageManager），不依赖 pm 命令，
     * 所以即使 root 没授权，列表也是满的；root 只用来读"哪些已勾选"和 WiFi。
     */
    private void loadAll() {
        tvStatus.setText("正在读取…");
        imgDot.setImageResource(R.drawable.dot_off);
        tvRoot.setVisibility(View.GONE);
        etSearch.setText("");

        pool.execute(new Runnable() {
            @Override
            public void run() {
                final List<Models.App> apps = localApps();

                final Shell.R r = Shell.exec(
                        "cat " + Shell.DIR + "/config/apps.txt 2>/dev/null; echo '" + SEP + "'; "
                                + "sh " + Shell.WG + " ssids; echo '" + SEP + "'; "
                                + "sh " + Shell.WG + " status", 30);

                lastRaw = "su=" + r.suBin + "  code=" + r.code + "  timeout=" + r.timeout
                        + "  本机应用数=" + apps.size() + "\n\n" + r.out;

                String[] parts = r.out.split(Pattern.quote(SEP), -1);
                Set<String> sel = parseSelPkgs(parts.length > 0 ? parts[0] : "");
                final List<Models.Wifi> wifis = parseWifis(parts.length > 1 ? parts[1] : "");
                final Map<String, String> st = parseStatus(parts.length > 2 ? parts[2] : "");

                for (Models.App a : apps) {
                    a.sel = sel.contains(a.pkg);
                }
                // 配置里有、手机上已经卸载的，也列出来，方便取消勾选
                Set<String> have = new HashSet<String>();
                for (Models.App a : apps) have.add(a.pkg);
                for (String p : sel) {
                    if (!have.contains(p)) {
                        Models.App a = new Models.App();
                        a.pkg = p;
                        a.label = p + "（已卸载）";
                        a.uid = -1;
                        a.sel = true;
                        a.system = false;
                        apps.add(a);
                    }
                }

                Collections.sort(apps, new Comparator<Models.App>() {
                    @Override
                    public int compare(Models.App x, Models.App y) {
                        if (x.system != y.system) return x.system ? 1 : -1;
                        String lx = x.label == null ? x.pkg : x.label;
                        String ly = y.label == null ? y.pkg : y.label;
                        return lx.compareToIgnoreCase(ly);
                    }
                });

                ui.post(new Runnable() {
                    @Override
                    public void run() {
                        appAdapter.setData(apps);
                        wifiData = wifis;
                        wifiAdapter.setData(wifis);
                        tvAppHint.setText(apps.size() + " 个");
                        tvWifiHint.setText(wifis.size() + " 个");
                        applyStatus(st, true);
                    }
                });
            }
        });
    }

    private List<Models.App> localApps() {
        List<Models.App> list = new ArrayList<Models.App>();
        try {
            PackageManager pm = getPackageManager();
            for (ApplicationInfo ai : pm.getInstalledApplications(0)) {
                Models.App a = new Models.App();
                a.pkg = ai.packageName;
                try {
                    a.label = pm.getApplicationLabel(ai).toString();
                } catch (Exception e) {
                    a.label = ai.packageName;
                }
                a.uid = ai.uid;
                a.system = (ai.flags & ApplicationInfo.FLAG_SYSTEM) != 0;
                list.add(a);
            }
        } catch (Exception ignored) { }
        return list;
    }

    private void refreshStatus() {
        String out = Shell.wg("status", 20);
        final Map<String, String> st = parseStatus(out);
        ui.post(new Runnable() {
            @Override public void run() { applyStatus(st, true); }
        });
    }

    private Set<String> parseSelPkgs(String s) {
        Set<String> set = new HashSet<String>();
        if (s == null) return set;
        for (String line : s.split("\n")) {
            line = line.trim();
            if (line.length() > 2 && line.matches("[A-Za-z0-9._]+") && line.indexOf('.') > 0) {
                set.add(line);
            }
        }
        return set;
    }

    private Map<String, String> parseStatus(String s) {
        Map<String, String> m = new HashMap<String, String>();
        if (s == null) return m;
        for (String line : s.split("\n")) {
            int i = line.indexOf('|');
            if (i <= 0) continue;
            m.put(line.substring(0, i).trim(), line.substring(i + 1).trim());
        }
        return m;
    }

    private List<Models.Wifi> parseWifis(String s) {
        List<Models.Wifi> list = new ArrayList<Models.Wifi>();
        if (s == null) return list;
        for (String line : s.split("\n")) {
            line = line.trim();
            if (line.length() == 0) continue;
            String[] f = line.split("\\|");
            if (f.length < 3) continue;
            Models.Wifi w = new Models.Wifi();
            w.b64 = f[0].trim();
            w.name = unb64(w.b64);
            w.sel = "1".equals(f[1].trim());
            w.cur = "1".equals(f[2].trim());
            if (w.name.length() > 0) list.add(w);
        }
        return list;
    }

    // ---------------- 渲染 ----------------

    private void applyStatus(Map<String, String> m, boolean updateSwitch) {
        if (m == null || m.get("enabled") == null) {
            tvRoot.setVisibility(View.VISIBLE);
            tvRoot.setText("读不到模块状态：确认 KernelSU 里模块已安装并启用、su 授权已允许。（长按左边这行字可看原始输出）");
            tvStatus.setText("未连接模块");
            imgDot.setImageResource(R.drawable.dot_off);
            return;
        }
        tvRoot.setVisibility(View.GONE);

        boolean enabled = "1".equals(m.get("enabled"));
        boolean target = "1".equals(m.get("target"));
        boolean daemon = "1".equals(m.get("daemon"));
        boolean rule = "1".equals(m.get("rule"));
        String ssid = unb64(m.get("ssid"));
        curSsid = ssid;

        if (updateSwitch) {
            suppressSwitch = true;
            swEnable.setChecked(enabled);
            suppressSwitch = false;
        }

        tvSsid.setText("当前 WiFi：" + (ssid.length() == 0 ? "未连接" : ssid));
        tvMeta.setText("受管 " + safe(m.get("apps")) + " 个应用 · 触发 " + safe(m.get("ssids"))
                + " 个 WiFi · 守护" + (daemon ? "运行中" : "未运行"));

        if (enabled && target) {
            if (rule) {
                tvStatus.setText("正在拦截");
                imgDot.setImageResource(R.drawable.dot_on);
            } else {
                // 判定命中了但防火墙里一条规则都没有 —— 这时候其实是完全放行，必须说清楚
                tvStatus.setText("拦截未生效 · 规则为空");
                imgDot.setImageResource(R.drawable.dot_warn);
            }
        } else if (enabled) {
            tvStatus.setText("待命中");
            imgDot.setImageResource(R.drawable.dot_warn);
        } else {
            tvStatus.setText("已停用");
            imgDot.setImageResource(R.drawable.dot_off);
        }
    }

    // ---------------- 操作 ----------------

    private void setEnable(final boolean on) {
        pool.execute(new Runnable() {
            @Override
            public void run() {
                Shell.wg(on ? "on" : "off", 20);
                refreshStatus();
            }
        });
    }

    private void toggleApp(int pos) {
        final Models.App a = appAdapter.get(pos);
        if (a == null) return;
        final boolean willSel = !a.sel;
        a.sel = willSel;
        appAdapter.notifyDataSetChanged();

        pool.execute(new Runnable() {
            @Override
            public void run() {
                Shell.wg((willSel ? "set-app " : "del-app ") + b64(a.pkg), 25);
                refreshStatus();
            }
        });
    }

    private void toggleWifi(int pos) {
        final Models.Wifi w = wifiAdapter.get(pos);
        if (w == null) return;
        final boolean willSel = !w.sel;
        w.sel = willSel;
        wifiAdapter.notifyDataSetChanged();

        pool.execute(new Runnable() {
            @Override
            public void run() {
                Shell.wg((willSel ? "set-ssid " : "del-ssid ") + w.b64, 25);
                refreshStatus();
            }
        });
    }

    private void addWifiDialog() {
        final EditText et = new EditText(this);
        et.setHint("和系统里显示的完全一致，区分大小写");
        et.setSingleLine(true);

        final AlertDialog d = new AlertDialog.Builder(this)
                .setTitle("添加触发 WiFi")
                .setView(et)
                .setPositiveButton("添加", null)
                .setNegativeButton("取消", null)
                .create();

        d.setOnShowListener(new android.content.DialogInterface.OnShowListener() {
            @Override
            public void onShow(android.content.DialogInterface di) {
                d.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(new View.OnClickListener() {
                    @Override
                    public void onClick(View v) {
                        String nm = et.getText().toString().trim();
                        if (nm.length() == 0) {
                            Toast.makeText(MainActivity.this, "名字不能为空", Toast.LENGTH_SHORT).show();
                            return;
                        }
                        final String bb = b64(nm);
                        Models.Wifi w = new Models.Wifi();
                        w.name = nm;
                        w.b64 = bb;
                        w.sel = true;
                        w.cur = nm.equals(curSsid);
                        wifiData.add(w);
                        wifiAdapter.setData(wifiData);
                        tvWifiHint.setText(wifiData.size() + " 个");
                        d.dismiss();

                        pool.execute(new Runnable() {
                            @Override
                            public void run() {
                                Shell.wg("set-ssid " + bb, 25);
                                refreshStatus();
                            }
                        });
                    }
                });
            }
        });
        d.show();
    }

    // ---------------- 弹窗 ----------------

    private void showOutput(String title, final String cmd, final int timeout) {
        final TextView tv = new TextView(this);
        tv.setText("执行中…");
        tv.setTextSize(11);
        tv.setTypeface(Typeface.MONOSPACE);
        tv.setTextIsSelectable(true);
        int pad = dp(12);
        tv.setPadding(pad, pad, pad, pad);

        ScrollView sv = new ScrollView(this);
        sv.addView(tv);

        final AlertDialog d = new AlertDialog.Builder(this)
                .setTitle(title)
                .setView(sv)
                .setPositiveButton("关闭", null)
                .create();
        d.show();

        pool.execute(new Runnable() {
            @Override
            public void run() {
                final String out = Shell.wg(cmd, timeout);
                ui.post(new Runnable() {
                    @Override
                    public void run() {
                        tv.setText(out == null || out.trim().length() == 0 ? "(无输出)" : out);
                    }
                });
            }
        });
    }

    private void showRaw() {
        String s = lastRaw == null || lastRaw.length() == 0 ? "(还没有读取记录)" : lastRaw;
        if (s.length() > 3000) s = s.substring(0, 3000) + "\n…（已截断）";

        TextView tv = new TextView(this);
        tv.setText(s);
        tv.setTextSize(10);
        tv.setTypeface(Typeface.MONOSPACE);
        tv.setTextIsSelectable(true);
        int pad = dp(12);
        tv.setPadding(pad, pad, pad, pad);

        ScrollView sv = new ScrollView(this);
        sv.addView(tv);

        new AlertDialog.Builder(this)
                .setTitle("原始输出（排错用）")
                .setView(sv)
                .setPositiveButton("关闭", null)
                .show();
    }

    // ---------------- 工具 ----------------

    private int dp(int v) {
        return (int) (v * getResources().getDisplayMetrics().density + 0.5f);
    }

    private static String safe(String s) {
        return (s == null || s.length() == 0) ? "0" : s;
    }

    private static String b64(String s) {
        try {
            return Base64.encodeToString(s.getBytes("UTF-8"), Base64.NO_WRAP);
        } catch (Exception e) {
            return "";
        }
    }

    private static String unb64(String s) {
        if (s == null || s.length() == 0) return "";
        try {
            return new String(Base64.decode(s, Base64.NO_WRAP), "UTF-8");
        } catch (Exception e) {
            return "";
        }
    }
}
