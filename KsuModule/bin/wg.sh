#!/system/bin/sh
# WiFiGuard for KernelSU — 核心脚本
# 用法：sh wg.sh <命令> [参数]
# 所有可变参数一律 base64 传递，避免命令注入与特殊字符问题

MODDIR=$(cd "$(dirname "$0")/.." 2>/dev/null && pwd)
[ -z "$MODDIR" ] && MODDIR=/data/adb/modules/wifiguard

# 配置和日志放在模块目录之外。
# KernelSU 覆盖安装会用新包里的空 config 把这里覆盖掉，所以以前的版本一重装就得重新勾。
PERSIST=/data/adb/wifiguard
CONFDIR="$PERSIST/config"
APPS="$CONFDIR/apps.txt"
SSIDS="$CONFDIR/ssids.txt"
STATE="$CONFDIR/state.conf"
LOGF="$PERSIST/wg.log"
PIDF="$PERSIST/.daemon.pid"
STOPF="$PERSIST/.daemon.stop"
LM="$CONFDIR/lastmatch"
LOCKD="$PERSIST/.lock"

CHAIN4=WG_OUT
CHAIN6=WG_OUT6

export PATH=${PATH:-/system/bin}
export PATH=/system/bin:/system/xbin:/vendor/bin:/data/adb/ksu/bin:/data/adb/magisk:$PATH

IPT4=$(command -v iptables 2>/dev/null)
[ -z "$IPT4" ] && [ -x /system/bin/iptables ] && IPT4=/system/bin/iptables
IPT6=$(command -v ip6tables 2>/dev/null)
[ -z "$IPT6" ] && [ -x /system/bin/ip6tables ] && IPT6=/system/bin/ip6tables

applied_n=0
CACHE=""
CACHE_DONE=0

# 缓存一次 pm 输出，避免对每个应用都调用一次 pm（很慢）
pkg_cache_once() {
  if [ "$CACHE_DONE" = "0" ]; then
    CACHE=$(pm list packages -U 2>/dev/null)
    CACHE_DONE=1
  fi
  printf '%s' "$CACHE"
}

# ---------------- 工具函数 ----------------

# 准备持久目录。第一次运行时把模块自带的模板接过来，
# 这样从旧版升级上来的用户不会丢原来的勾选。
ensure_confdir() {
  [ -d "$CONFDIR" ] || mkdir -p "$CONFDIR" 2>/dev/null
  if [ ! -f "$APPS" ]; then
    if [ -s "$MODDIR/config/apps.txt" ]; then
      cp -f "$MODDIR/config/apps.txt" "$APPS" 2>/dev/null
    fi
    [ -f "$APPS" ] || : > "$APPS" 2>/dev/null
  fi
  if [ ! -f "$SSIDS" ]; then
    if [ -s "$MODDIR/config/ssids.txt" ]; then
      cp -f "$MODDIR/config/ssids.txt" "$SSIDS" 2>/dev/null
    fi
    [ -f "$SSIDS" ] || : > "$SSIDS" 2>/dev/null
  fi
  if [ ! -f "$STATE" ]; then
    if [ -s "$MODDIR/config/state.conf" ]; then
      cp -f "$MODDIR/config/state.conf" "$STATE" 2>/dev/null
    fi
    [ -f "$STATE" ] || : > "$STATE" 2>/dev/null
  fi
}
ensure_confdir

b64e() {
  printf '%s' "$1" | base64 2>/dev/null | tr -d '\n'
}

b64d() {
  printf '%s' "$1" | base64 -d 2>/dev/null
}

conf_get() {
  v=$(grep "^$1=" "$STATE" 2>/dev/null | head -n 1 | cut -d= -f2-)
  printf '%s' "$v"
}

conf_set() {
  [ -f "$STATE" ] || : > "$STATE"
  grep -v "^$1=" "$STATE" > "$STATE.tmp" 2>/dev/null
  printf '%s=%s\n' "$1" "$2" >> "$STATE.tmp"
  mv "$STATE.tmp" "$STATE"
}

log() {
  printf '%s %s\n' "$(date '+%m-%d %H:%M:%S')" "$*" >> "$LOGF" 2>/dev/null
  n=$(wc -l < "$LOGF" 2>/dev/null)
  case "$n" in ''|*[!0-9]*) n=0 ;; esac
  if [ "$n" -gt 300 ]; then
    tail -n 200 "$LOGF" > "$LOGF.tmp" 2>/dev/null
    mv "$LOGF.tmp" "$LOGF" 2>/dev/null
  fi
}

decode_xml() {
  sed -e 's/\&quot;/"/g' \
      -e 's/\&apos;/'"'"'/g' \
      -e 's/\&lt;/</g' \
      -e 's/\&gt;/>/g' \
      -e 's/\&amp;/\&/g'
}

valid_pkg() {
  case "$1" in
    ''|*[!A-Za-z0-9._]*) return 1 ;;
  esac
  [ ${#1} -ge 3 ] && [ ${#1} -le 200 ] && return 0
  return 1
}

# ---------------- WiFi ----------------

get_ssid() {
  raw=""
  if command -v cmd >/dev/null 2>&1; then
    raw=$(cmd wifi status 2>/dev/null)
  fi
  case "$raw" in
    *'SSID'*) : ;;
    *) raw=$(dumpsys wifi 2>/dev/null | head -c 40000) ;;
  esac
  s=$(printf '%s' "$raw" | grep -o 'SSID: "[^"]*"' 2>/dev/null | head -n 1)
  s=${s#SSID: \"}
  s=${s%\"}
  case "$s" in
    ''|'<unknown ssid>'|'<none>'|'unknown') s='' ;;
  esac
  printf '%s' "$s"
}

saved_ssids() {
  for f in /data/misc/apexdata/com.android.wifi/WifiConfigStore.xml \
           /data/misc/wifi/WifiConfigStore.xml \
           /data/misc/apexdata/com.android.wifi/softap.conf; do
    [ -f "$f" ] || continue
    [ "${f##*.}" = "xml" ] || continue
    sed -n 's/.*<string name="SSID">\([^<]*\)<\/string>.*/\1/p' "$f" 2>/dev/null
  done | decode_xml | sed -e 's/^"//' -e 's/"$//' | grep -v '^$' | awk '!seen[$0]++'
}

target_ssid() {
  cur="$1"
  [ -z "$cur" ] && return 1
  [ -f "$SSIDS" ] || return 1
  lc_cur=$(printf '%s' "$cur" | tr 'A-Z' 'a-z')
  while IFS= read -r line; do
    [ -z "$line" ] && continue
    s=$(b64d "$line")
    [ -z "$s" ] && continue
    lc_s=$(printf '%s' "$s" | tr 'A-Z' 'a-z')
    if [ "$lc_s" = "$lc_cur" ]; then return 0; fi
  done < "$SSIDS"
  return 1
}

# WiFi 总开关是否打开
wifi_switch_on() {
  v=$(settings get global wifi_on 2>/dev/null)
  case "$v" in 1|true) return 0 ;; esac
  if cmd wifi status 2>/dev/null | grep -qi 'Wifi is enabled'; then return 0; fi
  return 1
}

# wlan0 上有没有 IPv4 地址：有就说明确实连上了某个网络，只是名字没读出来
wifi_link_up() {
  ip -o addr show wlan0 2>/dev/null | grep -q ' inet '
}

# ---------------- 判定（失联宽限） ----------------
# 校园网没认证、DHCP 没拿到 IP、WiFi 正在切换时，cmd wifi status 会读不到 SSID。
# 以前的做法是「读不到就拆规则」，于是表现就是一会儿拦一会儿不拦。
# 现在：读不到 SSID 时，只要距上次成功匹配不超过 grace 秒，就继续保持拦截。

GRACE() {
  g=$(conf_get grace)
  case "$g" in ''|*[!0-9]*) g=60 ;; esac
  [ "$g" -lt 1 ] && g=60
  printf '%s' "$g"
}

touch_lm() {
  date +%s > "$LM" 2>/dev/null
}

lm_age() {
  [ -f "$LM" ] || { printf '99999'; return; }
  t=$(cat "$LM" 2>/dev/null)
  case "$t" in ''|*[!0-9]*) printf '99999'; return ;; esac
  n=$(date +%s)
  printf '%s' $((n - t))
}

# 结果写全局，不用子 shell（子 shell 拿不回变量）
DEC_W=0
DEC_SSID=""
decide_now() {
  DEC_W=0
  DEC_SSID=""
  en=$(conf_get enabled)
  [ -z "$en" ] && en=1

  s=$(get_ssid)
  DEC_SSID="$s"
  [ "$en" != "1" ] && return 0

  if [ -n "$s" ]; then
    if target_ssid "$s"; then
      a=$(lm_age)
      [ "$a" -gt 30 ] && touch_lm
      DEC_W=1
    fi
    return 0
  fi

  # 读不到 SSID 有三种情况，不能一概按宽限期继续拦：
  #   1) WiFi 总开关关着 —— 一定不在目标 WiFi 上，立即放行
  #   2) WiFi 开着、wlan0 有 IP，但名字读不出来（认证中、刚切换）—— 宽限期内继续拦
  #   3) WiFi 开着、wlan0 没 IP —— 根本没连上任何网络（走流量），立即放行
  # 之前只有第 2 种，却把 1 和 3 也算成"再等 60 秒"，所以断开 WiFi 之后还会被拦一分钟。
  if ! wifi_switch_on; then
    rm -f "$LM" 2>/dev/null
    return 0
  fi
  if wifi_link_up; then
    a=$(lm_age)
    g=$(GRACE)
    [ "$a" -le "$g" ] && DEC_W=1
  else
    # 刚掉线的头 10 秒仍算"切换中"，之后立即放行，不再空拦一分钟
    a=$(lm_age)
    if [ "$a" -le 10 ]; then
      DEC_W=1
    else
      rm -f "$LM" 2>/dev/null
    fi
  fi
  return 0
}

# ---------------- 互斥锁 ----------------
# App 和守护会同时改防火墙链，不加锁会互相把规则清掉

wg_lock() {
  n=0
  while ! mkdir "$LOCKD" 2>/dev/null; do
    n=$((n + 1))
    if [ "$n" -gt 80 ]; then
      rm -rf "$LOCKD" 2>/dev/null
      mkdir "$LOCKD" 2>/dev/null
      break
    fi
    sleep 0.1 2>/dev/null
  done
}

wg_unlock() {
  rmdir "$LOCKD" 2>/dev/null
}

# ---------------- 应用 ----------------

pkg_cache() {
  pkg_cache_once
}

uid_of() {
  p="$1"
  # 注意：不能写成 cache=$(pkg_cache_once)，子 shell 里 CACHE_DONE 不会回来，
  # 会导致每个应用都重新执行一次 pm（几十个应用就卡死）
  if [ "$CACHE_DONE" = "0" ]; then
    CACHE=$(pm list packages -U 2>/dev/null)
    CACHE_DONE=1
  fi
  u=""
  if [ -n "$CACHE" ]; then
    u=$(printf '%s\n' "$CACHE" | awk -v k="package:$p" '$1==k {sub("uid:","",$2); print $2; exit}')
  fi
  if [ -z "$u" ]; then
    u=$(dumpsys package "$p" 2>/dev/null | grep -m 1 'userId=' | tr -dc '0-9')
  fi
  printf '%s' "$u"
}

# 与 uid_of 逻辑相同，但结果写进全局 UID_R。
# 批量解析时必须用这个：$(uid_of) 会新开子 shell，缓存带不回来。
UID_R=""
resolve_uid() {
  p="$1"
  u=""

  # 1) 数据目录的属主就是应用 uid —— 不依赖 pm、不依赖 dumpsys，微秒级返回。
  #    这是最可靠的一条：pm/dumpsys 在某些 root 环境（尤其开机早期）会返回空。
  for d in "/data/user/0/$p" "/data/data/$p"; do
    if [ -e "$d" ]; then
      u=$(stat -c %u "$d" 2>/dev/null | head -n 1)
      if [ -z "$u" ]; then
        u=$(ls -nd "$d" 2>/dev/null | awk 'NR==1{print $3}')
      fi
      [ -n "$u" ] && break
    fi
  done

  # 2) 回退：pm 缓存
  if [ -z "$u" ]; then
    if [ "$CACHE_DONE" = "0" ]; then
      CACHE=$(pm list packages -U 2>/dev/null)
      CACHE_DONE=1
    fi
    if [ -n "$CACHE" ]; then
      u=$(printf '%s\n' "$CACHE" | awk -v k="package:$p" '$1==k {sub("uid:","",$2); print $2; exit}')
    fi
  fi

  # 3) 最后才 dumpsys
  if [ -z "$u" ]; then
    u=$(dumpsys package "$p" 2>/dev/null | grep -m 1 'userId=' | tr -dc '0-9')
  fi

  UID_R="$u"
}

# ---------------- 规则 ----------------

has_jump() {
  "$IPT4" -S OUTPUT 2>/dev/null | grep -q -- "-j $CHAIN4"
}

has_jump6() {
  [ -z "$IPT6" ] && return 1
  "$IPT6" -S OUTPUT 2>/dev/null | grep -q -- "-j $CHAIN6"
}

ensure_chains() {
  [ -z "$IPT4" ] && return 1
  "$IPT4" -N "$CHAIN4" 2>/dev/null
  has_jump || "$IPT4" -I OUTPUT 1 -j "$CHAIN4" 2>/dev/null
  if [ -n "$IPT6" ]; then
    "$IPT6" -N "$CHAIN6" 2>/dev/null
    has_jump6 || "$IPT6" -I OUTPUT 1 -j "$CHAIN6" 2>/dev/null
  fi
  return 0
}

detach_rules() {
  [ -n "$IPT4" ] && "$IPT4" -F "$CHAIN4" 2>/dev/null
  [ -n "$IPT6" ] && "$IPT6" -F "$CHAIN6" 2>/dev/null
  applied_n=0
}

attach_rules() {
  [ -z "$IPT4" ] && return 1
  ensure_chains || return 1
  detach_rules
  n=0
  if [ -f "$APPS" ]; then
    while IFS= read -r pkg; do
      [ -z "$pkg" ] && continue
      valid_pkg "$pkg" || continue
      resolve_uid "$pkg"
      u="$UID_R"
      if [ -z "$u" ]; then
        log "跳过 $pkg：查不到 uid"
        continue
      fi
      # pm 对开了分身/工作资料的应用会返回 "10372,1010372"，
      # iptables --uid-owner 不认逗号，必须拆开逐个挂，否则整条规则被拒。
      for one in $(printf '%s' "$u" | tr ',' ' '); do
        case "$one" in
          ''|*[!0-9]*) continue ;;
        esac
        if "$IPT4" -A "$CHAIN4" -m owner --uid-owner "$one" -j REJECT 2>/dev/null; then
          n=$((n + 1))
        else
          log "iptables 拒绝 $pkg uid=$one"
        fi
        [ -n "$IPT6" ] && "$IPT6" -A "$CHAIN6" -m owner --uid-owner "$one" -j REJECT 2>/dev/null
      done
    done < "$APPS"
  fi
  applied_n=$n
  printf '%s' "$n"
}

VERIFY_NOTE=""
verify_rules() {
  VERIFY_NOTE=""
  if [ -z "$IPT4" ]; then VERIFY_NOTE="没有 iptables"; return 1; fi
  if ! has_jump; then VERIFY_NOTE="OUTPUT 缺少跳转"; return 1; fi
  c=$("$IPT4" -S "$CHAIN4" 2>/dev/null | grep -c 'uid-owner')
  case "$c" in ''|*[!0-9]*) c=0 ;; esac
  if [ "$applied_n" -gt 0 ]; then
    # 这里用 >= 而不是 ==。
    # 一旦有个别规则被 iptables 拒绝（例如分身应用的多 uid），数量就对不上，
    # 用 == 会导致每 2 秒清空链再重建，那段空窗期反而彻底拦不住。
    if [ "$c" -lt "$applied_n" ]; then
      VERIFY_NOTE="链内=$c 期望=$applied_n"
      return 1
    fi
  elif [ "$want_now" = "1" ]; then
    if [ "$c" -lt 1 ]; then
      VERIFY_NOTE="链内=$c 期望多于 0"
      return 1
    fi
  fi
  if [ -n "$IPT6" ]; then
    if ! has_jump6; then VERIFY_NOTE="IPv6 缺少跳转"; return 1; fi
  fi
  return 0
}

# ---------------- 命令 ----------------

cmd_status() {
  en=$(conf_get enabled)
  [ -z "$en" ] && en=1
  # 直接复用 decide_now，保证界面显示和守护的判定标准完全一致
  decide_now
  ssid="$DEC_SSID"
  t="$DEC_W"
  want_now=$t
  printf 'enabled|%s\n' "$en"
  printf 'ssid|%s\n' "$(b64e "$ssid")"
  printf 'target|%s\n' "$t"
  printf 'apps|%s\n' "$(grep -c . "$APPS" 2>/dev/null)"
  printf 'ssids|%s\n' "$(grep -c . "$SSIDS" 2>/dev/null)"
  if verify_rules; then printf 'rule|1\n'; else printf 'rule|0\n'; fi
  if is_daemon_running; then printf 'daemon|1\n'; else printf 'daemon|0\n'; fi
  printf 'ipt|%s\n' "$IPT4"
}

cmd_apps() {
  if [ "$CACHE_DONE" = "0" ]; then
    CACHE=$(pm list packages -U 2>/dev/null)
    CACHE_DONE=1
  fi
  cache="$CACHE"
  if [ -n "$cache" ]; then
    # 一次 awk 处理完，避免对每行都起一次 grep（300 个应用会慢到几秒）
    printf '%s\n' "$cache" | awk -v apps="$APPS" '
      BEGIN {
        while ((getline line < apps) > 0) {
          sub(/\r/, "", line)
          if (length(line) > 0) sel[line] = 1
        }
        close(apps)
      }
      /^package:/ {
        p = $1; sub("package:", "", p)
        u = $2; sub("uid:", "", u)
        if (p ~ /^[A-Za-z0-9._]+$/ && length(p) >= 3 && u ~ /^[0-9]+$/) {
          printf "%s|%s|%d\n", p, u, ((p in sel) ? 1 : 0)
        }
      }
    '
  else
    if [ -f "$APPS" ]; then
      while IFS= read -r p; do
        [ -z "$p" ] && continue
        valid_pkg "$p" || continue
        resolve_uid "$p"
        printf '%s|%s|1\n' "$p" "$UID_R"
      done < "$APPS"
    fi
  fi
}

cmd_ssids() {
  cur=$(get_ssid)
  {
    saved_ssids
    [ -n "$cur" ] && printf '%s\n' "$cur"
  } | awk '!seen[$0]++' | while IFS= read -r s; do
    [ -z "$s" ] && continue
    b=$(b64e "$s")
    if grep -Fxq "$b" "$SSIDS" 2>/dev/null; then sel=1; else sel=0; fi
    if [ "$s" = "$cur" ]; then cu=1; else cu=0; fi
    printf '%s|%s|%s\n' "$b" "$sel" "$cu"
  done
}

cmd_current() {
  printf '%s' "$(get_ssid)"
}

cmd_set_app() {
  pkg=$(b64d "$2")
  valid_pkg "$pkg" || { echo "bad"; return 1; }
  grep -Fxq "$pkg" "$APPS" 2>/dev/null || printf '%s\n' "$pkg" >> "$APPS"
  apply_now >/dev/null
  echo "ok"
}

cmd_del_app() {
  pkg=$(b64d "$2")
  valid_pkg "$pkg" || { echo "bad"; return 1; }
  grep -Fxv "$pkg" "$APPS" > "$APPS.tmp" 2>/dev/null
  mv "$APPS.tmp" "$APPS" 2>/dev/null
  apply_now >/dev/null
  echo "ok"
}

cmd_set_ssid() {
  s=$(b64d "$2")
  [ -z "$s" ] && { echo "empty"; return 1; }
  [ ${#s} -gt 64 ] && { echo "too_long"; return 1; }
  b=$(b64e "$s")
  grep -Fxq "$b" "$SSIDS" 2>/dev/null || printf '%s\n' "$b" >> "$SSIDS"
  apply_now >/dev/null
  echo "ok"
}

cmd_del_ssid() {
  b="$2"
  case "$b" in ''|*[!A-Za-z0-9+/=]*) echo "bad"; return 1 ;; esac
  grep -Fxv "$b" "$SSIDS" > "$SSIDS.tmp" 2>/dev/null
  mv "$SSIDS.tmp" "$SSIDS" 2>/dev/null
  apply_now >/dev/null
  echo "ok"
}

cmd_on()  { conf_set enabled 1; apply_now; }
cmd_off() { conf_set enabled 0; detach_rules; echo "off"; }

apply_now() {
  en=$(conf_get enabled)
  [ -z "$en" ] && en=1
  if [ "$en" != "1" ]; then
    wg_lock
    detach_rules
    wg_unlock
    echo "disabled"
    return 0
  fi

  decide_now
  if [ "$DEC_W" != "1" ]; then
    wg_lock
    detach_rules
    wg_unlock
    log "放行（当前不满足条件）ssid=$DEC_SSID"
    echo "standby"
    return 0
  fi

  wg_lock
  attach_rules >/dev/null
  n=$applied_n
  wg_unlock
  log "已拦截 UID 规则数=$n ssid=$DEC_SSID"
  printf 'blocked:%s\n' "$n"
}

is_daemon_running() {
  [ -f "$PIDF" ] || return 1
  pid=$(cat "$PIDF" 2>/dev/null)
  [ -z "$pid" ] && return 1
  kill -0 "$pid" 2>/dev/null && return 0
  return 1
}

cmd_start() {
  if is_daemon_running; then echo "running"; return 0; fi
  if command -v setsid >/dev/null 2>&1; then
    setsid sh "$0" daemon >/dev/null 2>&1 < /dev/null &
  else
    nohup sh "$0" daemon >/dev/null 2>&1 < /dev/null &
  fi
  sleep 1
  if is_daemon_running; then echo "started"; else echo "failed"; fi
}

cmd_stop() {
  : > "$STOPF" 2>/dev/null
  pid=$(cat "$PIDF" 2>/dev/null)
  [ -n "$pid" ] && kill "$pid" 2>/dev/null
  sleep 1
  pkill -f 'bin/wg.sh daemon' 2>/dev/null
  rm -f "$PIDF" "$STOPF" 2>/dev/null
  echo "stopped"
}

cmd_daemon() {
  if [ -f "$PIDF" ]; then
    old=$(cat "$PIDF" 2>/dev/null)
    if [ -n "$old" ] && kill -0 "$old" 2>/dev/null && [ "$old" != "$$" ]; then
      echo "already:$old"
      return 0
    fi
  fi
  echo $$ > "$PIDF"
  log "守护启动 pid=$$"
  applied=-1
  while true; do
    if [ -f "$STOPF" ]; then
      rm -f "$STOPF" "$PIDF" 2>/dev/null
      log "守护退出"
      return 0
    fi

    # 统一走 decide_now：读不到 SSID 时按宽限期处理，不再一读不到就放行
    decide_now
    w="$DEC_W"

    if [ "$w" = "1" ]; then
      if [ "$applied" != "1" ]; then
        wg_lock
        attach_rules >/dev/null
        wg_unlock
        applied=1
        log "拦截开启 ssid=$DEC_SSID count=$applied_n"
      else
        # 每轮都校验。Android 在 WiFi/移动数据切换、认证状态变化时会重写 iptables
        wg_lock
        if ! verify_rules; then
          attach_rules >/dev/null
          log "规则被系统重置，已重建 count=$applied_n（$VERIFY_NOTE）"
        fi
        wg_unlock
      fi
    else
      if [ "$applied" != "0" ]; then
        wg_lock
        detach_rules
        wg_unlock
        applied=0
        log "拦截关闭 ssid=$DEC_SSID"
      fi
    fi

    p=$(conf_get poll)
    case "$p" in ''|*[!0-9]*) p=2 ;; esac
    [ "$p" -lt 1 ] && p=1
    [ "$p" -gt 10 ] && p=10
    sleep "$p"
  done
}

cmd_selftest() {
  if [ "$(id -u 2>/dev/null)" = "0" ]; then
    echo "ok|运行权限|已获得 root（uid 0）"
  else
    echo "bad|运行权限|当前不是 root，模块无法工作"
  fi

  if [ -z "$IPT4" ]; then
    echo "bad|iptables|找不到 iptables 命令"
  else
    if "$IPT4" -m owner --help 2>&1 | grep -q 'uid-owner'; then
      echo "ok|owner 匹配|iptables 支持 --uid-owner"
    else
      echo "warn|owner 匹配|iptables 帮助里没看到 uid-owner，可能不支持按 UID 拦截"
    fi
  fi

  if [ -n "$IPT6" ]; then
    echo "ok|IPv6|ip6tables 可用"
  else
    echo "warn|IPv6|没有 ip6tables，IPv6 流量不会被拦截"
  fi

  if printf 'ok' | base64 2>/dev/null | grep -q 'b2s='; then
    echo "ok|编码工具|base64 可用（WiFi 名称靠它传递）"
  else
    echo "bad|编码工具|系统没有 base64 命令，WiFi 名称无法编码，界面会读不到"
  fi

  if command -v cmd >/dev/null 2>&1 && cmd wifi status >/dev/null 2>&1; then
    echo "ok|网络状态|cmd wifi 可用"
  elif dumpsys wifi >/dev/null 2>&1; then
    echo "warn|网络状态|cmd wifi 不可用，已回退到 dumpsys（较慢）"
  else
    echo "bad|网络状态|既不能读 cmd wifi 也不能读 dumpsys"
  fi

  cur=$(get_ssid)
  if [ -n "$cur" ]; then
    echo "ok|当前 WiFi|已读到名称（长度 ${#cur}）"
  else
    echo "warn|当前 WiFi|读不到名称，可能没连 WiFi 或系统接口受限"
  fi

  want_now=0
  en=$(conf_get enabled)
  [ -z "$en" ] && en=1
  if [ "$en" = "1" ] && target_ssid "$cur"; then want_now=1; fi

  n=$(saved_ssids | grep -c .)
  if [ "$n" -gt 0 ]; then
    echo "ok|已保存 WiFi|读到 $n 个"
  else
    echo "warn|已保存 WiFi|没读到配置文件，只能手动添加当前 WiFi"
  fi

  c=$(pkg_cache)
  if [ -n "$c" ]; then
    n=$(printf '%s\n' "$c" | grep -c 'uid:')
    echo "ok|应用列表|读到 $n 个应用的 UID"
  else
    echo "warn|应用列表|pm list packages -U 不支持，改用逐个查询（较慢）"
  fi

  if verify_rules; then
    echo "ok|拦截规则|规则链存在且条数一致（$applied_n）"
  else
    echo "warn|拦截规则|规则未生效或条数不符（当前 0 / 期望 $applied_n），守护会自动重建"
  fi

  if is_daemon_running; then
    echo "ok|守护进程|运行中 pid=$(cat "$PIDF" 2>/dev/null)"
  else
    echo "warn|守护进程|没有在跑，可在页面点启动守护"
  fi

  echo "info|系统|Android $(getprop ro.build.version.release 2>/dev/null) / $(getprop ro.product.model 2>/dev/null)"
}

cmd_purge() {
  : > "$STOPF" 2>/dev/null
  pid=$(cat "$PIDF" 2>/dev/null)
  [ -n "$pid" ] && kill "$pid" 2>/dev/null
  sleep 1
  pkill -f 'bin/wg.sh daemon' 2>/dev/null
  if [ -n "$IPT4" ]; then
    t=0
    while "$IPT4" -D OUTPUT -j "$CHAIN4" 2>/dev/null; do
      t=$((t + 1))
      [ "$t" -gt 20 ] && break
    done
    "$IPT4" -F "$CHAIN4" 2>/dev/null
    "$IPT4" -X "$CHAIN4" 2>/dev/null
  fi
  if [ -n "$IPT6" ]; then
    t=0
    while "$IPT6" -D OUTPUT -j "$CHAIN6" 2>/dev/null; do
      t=$((t + 1))
      [ "$t" -gt 20 ] && break
    done
    "$IPT6" -F "$CHAIN6" 2>/dev/null
    "$IPT6" -X "$CHAIN6" 2>/dev/null
  fi
  rm -f "$PIDF" "$STOPF" 2>/dev/null
  echo "purged"
}

cmd_log() {
  tail -n 40 "$LOGF" 2>/dev/null
}

case "$1" in
  status)    cmd_status ;;
  apps)      cmd_apps ;;
  ssids)     cmd_ssids ;;
  current)   cmd_current ;;
  set-app)   cmd_set_app "$@" ;;
  del-app)   cmd_del_app "$@" ;;
  set-ssid)  cmd_set_ssid "$@" ;;
  del-ssid)  cmd_del_ssid "$@" ;;
  on)        cmd_on ;;
  off)       cmd_off ;;
  apply)     apply_now ;;
  start)     cmd_start ;;
  stop)      cmd_stop ;;
  daemon)    cmd_daemon ;;
  selftest)  cmd_selftest ;;
  purge)     cmd_purge ;;
  log)       cmd_log ;;
  *)
    echo "usage: wg.sh {status|apps|ssids|current|set-app|del-app|set-ssid|del-ssid|on|off|apply|start|stop|daemon|selftest|purge|log}"
    ;;
esac
