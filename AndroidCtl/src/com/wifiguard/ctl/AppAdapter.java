package com.wifiguard.ctl;

import android.content.Context;
import android.content.pm.PackageManager;
import android.graphics.drawable.Drawable;
import android.view.LayoutInflater;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.ImageView;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

public class AppAdapter extends BaseAdapter {

    private final LayoutInflater inf;
    private final PackageManager pm;
    private final Map<String, Drawable> icons = new HashMap<String, Drawable>();
    private final List<Models.App> all = new ArrayList<Models.App>();
    private final List<Models.App> shown = new ArrayList<Models.App>();

    public AppAdapter(Context c) {
        inf = LayoutInflater.from(c);
        pm = c.getPackageManager();
    }

    public void setData(List<Models.App> d) {
        all.clear();
        if (d != null) all.addAll(d);
        filter("");
    }

    public void filter(String kw) {
        shown.clear();
        if (kw == null || kw.trim().length() == 0) {
            shown.addAll(all);
        } else {
            String k = kw.trim().toLowerCase();
            for (Models.App a : all) {
                boolean hit = a.pkg.toLowerCase().contains(k)
                        || (a.label != null && a.label.toLowerCase().contains(k));
                if (hit) shown.add(a);
            }
        }
        notifyDataSetChanged();
    }

    public Models.App get(int i) {
        return (i >= 0 && i < shown.size()) ? shown.get(i) : null;
    }

    /** 只同步勾选状态，不动列表内容和滚动位置。外部改了配置时用。 */
    public void applySel(java.util.Set<String> sel) {
        boolean changed = false;
        for (Models.App a : all) {
            boolean s = (sel != null && sel.contains(a.pkg));
            if (a.sel != s) {
                a.sel = s;
                changed = true;
            }
        }
        if (changed) notifyDataSetChanged();
    }

    @Override public int getCount() { return shown.size(); }
    @Override public Object getItem(int i) { return get(i); }
    @Override public long getItemId(int i) { return i; }

    @Override
    public View getView(int pos, View cv, ViewGroup parent) {
        if (cv == null) cv = inf.inflate(R.layout.item_app, parent, false);
        Models.App a = shown.get(pos);

        TextView tvName = (TextView) cv.findViewById(R.id.tvName);
        TextView tvPkg = (TextView) cv.findViewById(R.id.tvPkg);
        ImageView imgCheck = (ImageView) cv.findViewById(R.id.imgCheck);
        ImageView imgIcon = (ImageView) cv.findViewById(R.id.imgIcon);

        tvName.setText(a.label == null || a.label.length() == 0 ? a.pkg : a.label);
        tvPkg.setText(a.pkg + "   uid " + a.uid);
        imgCheck.setImageResource(a.sel ? R.drawable.ic_check_on : R.drawable.ic_check_off);

        Drawable d = icons.get(a.pkg);
        if (d == null) {
            try {
                d = pm.getApplicationIcon(a.pkg);
            } catch (Exception e) {
                d = null;
            }
            icons.put(a.pkg, d);
        }
        if (d != null) {
            imgIcon.setImageDrawable(d);
        } else {
            imgIcon.setImageResource(R.mipmap.ic_launcher);
        }
        return cv;
    }
}
