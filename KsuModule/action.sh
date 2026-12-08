#!/system/bin/sh
# WiFiGuard 文本配置界面（KernelSU 模块卡片的「执行」按钮会跑这个）
# 之所以不用 WebUI 配置：部分 KernelSU 版本的 WebUI 桥不给执行权限，
# 而这里走的是真正的 root shell，每一行输出都来自实测。

MODDIR=${0%/*}
[ -d "$MODDIR" ] || MODDIR=/data/adb/modules/wifiguard
WG="$MODDIR/bin/wg.sh"
export PATH=/system/bin:/system/xbin:/vendor/bin:$PATH

TMPA=/data/local/tmp/wg_apps.txt
TMPS=/data/local/tmp/wg_ssids.txt
PER=15

B64() { printf '%s' "$1" | base64 2>/dev/null | tr -d '\n'; }
UNB64() { printf '%s' "$1" | base64 -d 2>/dev/null; }
LINE() { echo "----------------------------------------------"; }
CLS() {
  if command -v clear >/dev/null 2>&1; then
    clear 2>/dev/null
  else
    printf '\033[2J\033[H' 2>/dev/null
  fi
}

st() { sh "$WG" status 2>/dev/null; }
getv() { st | grep "^$1|" | head -n 1 | cut -d'|' -f2-; }

pause() {
  printf "\n 按回车继续..."
  read _p
}

header() {
  CLS
  S=$(st)
  en=$(printf '%s\n' "$S" | grep '^enabled|' | head -n 1 | cut -d'|' -f2-)
  [ -z "$en" ] && en=1
  sid=$(printf '%s\n' "$S" | grep '^ssid|' | head -n 1 | cut -d'|' -f2-)
  ssid=$(UNB64 "$sid")
  [ -z "$ssid" ] && ssid="(未连接 WiFi)"
  tgt=$(printf '%s\n' "$S" | grep '^target|' | head -n 1 | cut -d'|' -f2-)
  dae=$(printf '%s\n' "$S" | grep '^daemon|' | head -n 1 | cut -d'|' -f2-)
  ap=$(printf '%s\n' "$S" | grep '^apps|' | head -n 1 | cut -d'|' -f2-)
  [ -z "$ap" ] && ap=0
  sp=$(printf '%s\n' "$S" | grep '^ssids|' | head -n 1 | cut -d'|' -f2-)
  [ -z "$sp" ] && sp=0

  echo "=============================================="
  echo "  WiFiGuard  网络守卫        v3.0"
  echo "=============================================="

  if [ "$en" = "1" ]; then en_t="开启"; else en_t="关闭"; fi
  if [ "$dae" = "1" ]; then dae_t="运行中"; else dae_t="未运行"; fi

  echo " 当前 WiFi : $ssid"
  echo " 拦截开关  : $en_t            守护 : $dae_t"
  echo " 已选应用  : $ap 个             已选 WiFi : $sp 个"

  if [ "$en" = "1" ] && [ "$tgt" = "1" ]; then
    echo " 当前状态  : >>> 正在拦截 <<<"
  else
    echo " 当前状态  : 待命中"
  fi
  LINE
}

toggle_enable() {
  en=$(getv enabled); [ -z "$en" ] && en=1
  if [ "$en" = "1" ]; then
    sh "$WG" off >/dev/null 2>&1
  else
    sh "$WG" on >/dev/null 2>&1
  fi
}

pick_apps() {
  CLS
  printf " 关键字过滤（回车=全部，q=返回）: "
  read kw
  case "$kw" in q|Q) return ;; esac

  page=1
  fill_apps() {
    if [ -z "$kw" ]; then
      sh "$WG" apps > "$TMPA" 2>/dev/null
    else
      sh "$WG" apps | grep -i -- "$kw" > "$TMPA" 2>/dev/null
    fi
    total=$(wc -l < "$TMPA")
    case "$total" in ''|*[!0-9]*) total=0 ;; esac
  }
  fill_apps

  while true; do
    CLS
    echo "----------------------------------------------"
    if [ -z "$kw" ]; then
      echo " 全部应用：$total 个"
    else
      echo " 匹配「$kw」：$total 个"
    fi
    echo " 输入编号切换选中（[*]=已选）"
    echo "----------------------------------------------"

    if [ "$total" -eq 0 ]; then
      echo " 没有匹配项，换个关键字试试"
    fi

    start=$(( (page - 1) * PER + 1 ))
    end=$(( page * PER ))
    i=0
    while IFS= read -r l; do
      i=$((i + 1))
      [ "$i" -lt "$start" ] && continue
      [ "$i" -gt "$end" ] && break
      p=$(printf '%s' "$l" | cut -d'|' -f1)
      u=$(printf '%s' "$l" | cut -d'|' -f2)
      s=$(printf '%s' "$l" | cut -d'|' -f3)
      if [ "$s" = "1" ]; then mark="[*]"; else mark="[ ]"; fi
      echo " $mark $i) $p   ($u)"
    done < "$TMPA"

    LINE
    echo " n 下一页   p 上一页   f 改关键字   b 返回"
    printf " 编号或命令: "
    read ans

    case "$ans" in
      n|N) [ "$end" -lt "$total" ] && page=$((page + 1)) ;;
      p|P) [ "$page" -gt 1 ] && page=$((page - 1)) ;;
      f|F)
        printf " 新关键字（回车=全部）: "
        read kw
        page=1
        fill_apps
        ;;
      b|B) return ;;
      '') : ;;
      *)
        case "$ans" in *[!0-9]*) continue ;; esac
        if [ "$ans" -ge 1 ] && [ "$ans" -le "$total" ]; then
          l=$(sed -n "${ans}p" "$TMPA")
          p=$(printf '%s' "$l" | cut -d'|' -f1)
          s=$(printf '%s' "$l" | cut -d'|' -f3)
          if [ "$s" = "1" ]; then
            sh "$WG" del-app "$(B64 "$p")" >/dev/null 2>&1
          else
            sh "$WG" set-app "$(B64 "$p")" >/dev/null 2>&1
          fi
          fill_apps
        fi
        ;;
    esac
  done
}

pick_wifi() {
  fill_ssids() {
    sh "$WG" ssids > "$TMPS" 2>/dev/null
    total=$(wc -l < "$TMPS")
    case "$total" in ''|*[!0-9]*) total=0 ;; esac
  }
  fill_ssids

  while true; do
    CLS
    echo "----------------------------------------------"
    echo " 触发 WiFi：$total 个（[*]=已选）"
    echo " 连上这些 WiFi 时，受管应用会被拦"
    echo "----------------------------------------------"

    if [ "$total" -eq 0 ]; then
      echo " 没读到已保存的 WiFi，用下面的 a 手动添加"
    fi

    i=0
    while IFS= read -r l; do
      i=$((i + 1))
      b=$(printf '%s' "$l" | cut -d'|' -f1)
      s=$(printf '%s' "$l" | cut -d'|' -f2)
      c=$(printf '%s' "$l" | cut -d'|' -f3)
      name=$(UNB64 "$b")
      if [ "$s" = "1" ]; then mark="[*]"; else mark="[ ]"; fi
      tag=""
      [ "$c" = "1" ] && tag="  <- 当前连接"
      echo " $mark $i) $name$tag"
    done < "$TMPS"

    LINE
    echo " a 手动添加   b 返回"
    printf " 编号或命令: "
    read ans

    case "$ans" in
      b|B) return ;;
      a|A)
        printf " 输入 WiFi 名称（区分大小写，要和系统里一致）: "
        read nm
        [ -n "$nm" ] && sh "$WG" set-ssid "$(B64 "$nm")" >/dev/null 2>&1
        fill_ssids
        ;;
      '') : ;;
      *)
        case "$ans" in *[!0-9]*) continue ;; esac
        if [ "$ans" -ge 1 ] && [ "$ans" -le "$total" ]; then
          l=$(sed -n "${ans}p" "$TMPS")
          b=$(printf '%s' "$l" | cut -d'|' -f1)
          s=$(printf '%s' "$l" | cut -d'|' -f2)
          if [ "$s" = "1" ]; then
            sh "$WG" del-ssid "$b" >/dev/null 2>&1
          else
            sh "$WG" set-ssid "$b" >/dev/null 2>&1
          fi
          fill_ssids
        fi
        ;;
    esac
  done
}

# ---------- 主循环 ----------
while true; do
  header
  echo " 1) 开关拦截"
  echo " 2) 选择应用"
  echo " 3) 选择 WiFi"
  echo " 4) 立即应用规则"
  echo " 5) 自检"
  echo " 6) 查看日志"
  echo " 0) 退出"
  LINE
  printf " 请输入: "
  read cmd

  case "$cmd" in
    1) toggle_enable ;;
    2) pick_apps ;;
    3) pick_wifi ;;
    4)
      out=$(sh "$WG" apply 2>/dev/null)
      CLS
      echo " 应用结果: $out"
      pause
      ;;
    5)
      CLS
      sh "$WG" selftest 2>/dev/null
      pause
      ;;
    6)
      CLS
      sh "$WG" log 2>/dev/null
      pause
      ;;
    0)
      CLS
      echo " 已退出。配置已即时生效，守护在后台继续跑。"
      exit 0
      ;;
  esac
done
