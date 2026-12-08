package com.wifiguard.ctl;

/** 界面用的两个数据模型，只存字段，不带逻辑。 */
public class Models {

    public static class App {
        public String pkg;
        public String label;
        public int uid;
        public boolean sel;
        public boolean system;
    }

    public static class Wifi {
        public String name;
        public String b64;
        public boolean sel;
        public boolean cur;
    }
}
