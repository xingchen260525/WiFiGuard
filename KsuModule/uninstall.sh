#!/system/bin/sh
# 卸载：停守护、清规则，防止残留规则把整机网络掐死
MODDIR=${0%/*}
[ -d "$MODDIR" ] || MODDIR=/data/adb/modules/wifiguard

if [ -f "$MODDIR/bin/wg.sh" ]; then
  sh "$MODDIR/bin/wg.sh" purge >/dev/null 2>&1
fi

IPT=$(command -v iptables 2>/dev/null)
IPT6=$(command -v ip6tables 2>/dev/null)

if [ -n "$IPT" ]; then
  "$IPT" -D OUTPUT -j WG_OUT 2>/dev/null
  "$IPT" -F WG_OUT 2>/dev/null
  "$IPT" -X WG_OUT 2>/dev/null
fi
if [ -n "$IPT6" ]; then
  "$IPT6" -D OUTPUT -j WG_OUT6 2>/dev/null
  "$IPT6" -F WG_OUT6 2>/dev/null
  "$IPT6" -X WG_OUT6 2>/dev/null
fi
