#!/system/bin/sh
# KernelSU / Magisk service.sh —— 开机自动启动守护
MODDIR=${0%/*}
[ -d "$MODDIR" ] || MODDIR=/data/adb/modules/wifiguard
[ -f "$MODDIR/bin/wg.sh" ] || exit 0

# 等系统启动完成（late_start 阶段通常已就绪，这里加保险）
i=0
while [ "$(getprop sys.boot_completed 2>/dev/null)" != "1" ] && [ "$i" -lt 150 ]; do
  sleep 2
  i=$((i + 1))
done

sleep 3

# 关键：必须后台启动，这个脚本要立刻返回。
# 以前是前台跑 daemon（死循环），KernelSU 的 service 阶段会一直挂着，
# 超时后进程被杀 → 守护实际没起来 → 表现为"关掉 App 拦截就失效"。
sh "$MODDIR/bin/wg.sh" start >/dev/null 2>&1

# 再兜一层：start 失败就直接 setsid 拉起
if ! sh "$MODDIR/bin/wg.sh" status 2>/dev/null | grep -q 'daemon|1'; then
  if command -v setsid >/dev/null 2>&1; then
    setsid sh "$MODDIR/bin/wg.sh" daemon >/dev/null 2>&1 < /dev/null &
  else
    nohup sh "$MODDIR/bin/wg.sh" daemon >/dev/null 2>&1 < /dev/null &
  fi
fi

exit 0
