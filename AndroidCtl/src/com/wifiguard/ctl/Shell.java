package com.wifiguard.ctl;

import java.io.BufferedReader;
import java.io.File;
import java.io.InputStreamReader;
import java.util.Map;
import java.util.concurrent.TimeUnit;

/**
 * 所有真实数据和真实配置都来自模块，走 su 起一次 shell。
 * 这里刻意做了两件事：
 *  1) su 路径逐个探测（不同 root 方案放在不同位置，PATH 里不一定有）
 *  2) 进程结束后等输出读干净再返回（大段输出读一半就返回，会表现为"列表空白"）
 */
public class Shell {

    public static final String WG = "/data/adb/modules/wifiguard/bin/wg.sh";
    public static final String DIR = "/data/adb/modules/wifiguard";

    private static String suPath = null;

    public static String su() {
        if (suPath != null) return suPath;
        String[] cands = {"/debug_ramdisk/su", "/system/bin/su", "/system/xbin/su", "/su/bin/su"};
        for (String c : cands) {
            try {
                if (new File(c).exists()) { suPath = c; return suPath; }
            } catch (Exception ignored) { }
        }
        suPath = "su";
        return suPath;
    }

    public static class R {
        public int code = -1;
        public String out = "";
        public boolean timeout = false;
        public String suBin = "";
    }

    public static R exec(final String cmd, final int timeoutSec) {
        final R r = new R();
        r.suBin = su();
        Process p = null;
        try {
            ProcessBuilder pb = new ProcessBuilder(r.suBin, "-c", cmd);
            try {
                Map<String, String> env = pb.environment();
                env.put("PATH", "/data/adb/ksu/bin:/data/adb/ap/bin:/system/bin:/system/xbin:/vendor/bin");
            } catch (Exception ignored) { }

            p = pb.redirectErrorStream(true).start();
            final Process proc = p;
            final StringBuilder sb = new StringBuilder();

            Thread reader = new Thread(new Runnable() {
                @Override
                public void run() {
                    BufferedReader br = null;
                    try {
                        br = new BufferedReader(new InputStreamReader(proc.getInputStream()));
                        String line;
                        while ((line = br.readLine()) != null) {
                            sb.append(line).append('\n');
                        }
                    } catch (Exception ignored) {
                    } finally {
                        try { if (br != null) br.close(); } catch (Exception ignored) { }
                    }
                }
            });
            reader.setDaemon(true);
            reader.start();

            boolean done = p.waitFor(timeoutSec, TimeUnit.SECONDS);
            if (!done) {
                r.timeout = true;
                p.destroy();
            } else {
                r.code = p.exitValue();
            }

            // 关键：把管道里剩下的读干净。读一半就返回 = 界面列表空一半。
            try {
                reader.join(6000);
                if (reader.isAlive()) {
                    p.destroy();
                    reader.join(1500);
                }
            } catch (Exception ignored) { }

            r.out = sb.toString();
        } catch (Exception e) {
            r.out = "ERR:" + e.getMessage();
            if (p != null) p.destroy();
        }
        return r;
    }

    public static String wg(String args, int timeoutSec) {
        return exec("sh " + WG + " " + args, timeoutSec).out;
    }
}
