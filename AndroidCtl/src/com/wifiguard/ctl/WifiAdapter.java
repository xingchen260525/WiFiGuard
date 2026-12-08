package com.wifiguard.ctl;

import android.content.Context;
import android.view.LayoutInflater;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.ImageView;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.List;

public class WifiAdapter extends BaseAdapter {

    private final LayoutInflater inf;
    private final List<Models.Wifi> all = new ArrayList<Models.Wifi>();

    public WifiAdapter(Context c) {
        inf = LayoutInflater.from(c);
    }

    public void setData(List<Models.Wifi> d) {
        all.clear();
        if (d != null) all.addAll(d);
        notifyDataSetChanged();
    }

    public Models.Wifi get(int i) {
        return (i >= 0 && i < all.size()) ? all.get(i) : null;
    }

    @Override public int getCount() { return all.size(); }
    @Override public Object getItem(int i) { return get(i); }
    @Override public long getItemId(int i) { return i; }

    @Override
    public View getView(int pos, View cv, ViewGroup parent) {
        if (cv == null) cv = inf.inflate(R.layout.item_wifi, parent, false);
        Models.Wifi w = all.get(pos);

        TextView tvName = (TextView) cv.findViewById(R.id.tvName);
        TextView tvTag = (TextView) cv.findViewById(R.id.tvTag);
        ImageView imgDot = (ImageView) cv.findViewById(R.id.imgDot);
        ImageView imgCheck = (ImageView) cv.findViewById(R.id.imgCheck);

        tvName.setText(w.name);
        tvTag.setVisibility(w.cur ? View.VISIBLE : View.GONE);
        imgDot.setImageResource(w.sel ? R.drawable.dot_on : R.drawable.dot_off);
        imgCheck.setImageResource(w.sel ? R.drawable.ic_check_on : R.drawable.ic_check_off);
        return cv;
    }
}
