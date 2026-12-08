# WiFiGuard KernelSU 模块 v3.0

连上指定 WiFi 时，让指定应用发不出网络请求。内核层按 UID 丢包，不接管流量、不占 VPN、不影响其他应用。

## 一、安装

1. 把 `WiFiGuard-KSU-v3.0.zip` 传到手机
2. 打开 KernelSU 管理器 → 底部「模块」→ 右上角「安装模块」→ 选择这个 zip
3. 装完点「重启」，重启后自动生效

也可以在装完后打开界面，手动点「启动守护」，不用等重启。

**如果你之前装过 APK 版 WiFiGuard，请先卸载它**，两套规则同时开着会互相干扰（APK 走 VPN 隧道，模块走防火墙，容易出现「看起来拦住了其实两条路都通」）。

## 二、怎么配置（关键）

装完重启后，在模块卡片上点 **「执行」**（有的管理器显示成 ▶ 或「操作」按钮），会弹出管理器自带的终端，直接进 WiFiGuard 文本菜单：

```
==============================================
  WiFiGuard  网络守卫        v3.0
==============================================
 当前 WiFi : MyHomeWiFi
 拦截开关  : 开启            守护 : 运行中
 已选应用  : 2 个             已选 WiFi : 1 个
 当前状态  : >>> 正在拦截 <<<
----------------------------------------------
 1) 开关拦截
 2) 选择应用
 3) 选择 WiFi
 4) 立即应用规则
 5) 自检
 6) 查看日志
 0) 退出
----------------------------------------------
 请输入:
```

- **2) 选择应用**：先输关键字过滤（如 `nano`、`game`、`qq`），列出匹配项后输编号切换选中，`[*]` 就是已受管；`n`/`p` 翻页，`f` 换关键字，`b` 返回
- **3) 选择 WiFi**：列出系统记住的所有 WiFi，当前连的标 `<- 当前连接`；输编号切换，按 `a` 手动添加（名字要和系统里完全一致，区分大小写）
- 每次选完立刻写进配置文件并应用规则，**不用重启、不用退出重进**

菜单里第 5 项自检、第 6 项日志，就是 Termux 里那两条命令的等价物，直接能看到真实结果。

## 三、页面（WebUI）现在只做这些

卡片上的「打开」还会加载页面，但在你这版 KernelSU 上它**只能看、改不了**：

- **顶部**：状态灯 + 当前 WiFi（命令通道通的时候才有数）
- **环境诊断**：自动探测 ksu 桥能不能执行命令、每个 native 函数打印成什么样
- **交互区**：一旦检测到通道不通就整体置灰，避免你点了以为生效

真正改配置用第二节点开的文本菜单。原因见第十一节。

## 四、自检 10 项怎么看

| 项 | 通过 | 不通过意味着 |
| --- | --- | --- |
| 运行权限 | uid 0 | 页面不在 KSU 环境里跑，什么命令都执行不了 |
| owner 匹配 | 支持 uid-owner | iptables 不支持按 UID 拦截，整套方案失效 |
| IPv6 | ip6tables 可用 | 只有 IPv4 被拦，应用走 v6 还能通 |
| 编码工具 | base64 可用 | 系统缺 base64，WiFi 名称无法在页面和脚本之间传递 |
| 网络状态 | cmd wifi 可用 | 回退到 dumpsys（慢一些），或完全读不到 |
| 当前 WiFi | 读到名称 | 没连 WiFi，或系统接口被 ROM 限制 |
| 已保存 WiFi | 读到 N 个 | 配置文件位置不同，只能手动加当前 WiFi |
| 应用列表 | 读到 N 个 UID | `pm list packages -U` 不支持，改为逐个查（很慢） |
| 拦截规则 | 链存在且条数一致 | 规则还没应用，或已被系统重置（守护会自动重建） |
| 守护进程 | 运行中 | 没在跑，点「启动守护」 |

## 五、原理

模块用两条自定义链做丢包，不碰系统链：

```sh
iptables  -N WG_OUT
iptables  -I OUTPUT 1 -j WG_OUT
iptables  -A WG_OUT -m owner --uid-owner 10234 -j REJECT
ip6tables -N WG_OUT6
ip6tables -I OUTPUT 1 -j WG_OUT6
```

- `-m owner --uid-owner` 按进程所属 UID 匹配，覆盖该应用所有进程
- 切换拦截时只 flush `WG_OUT`/`WG_OUT6`，跳转规则一直挂着，链为空时零开销
- `service.sh` 在开机 late_start 阶段启动守护，每 2 秒读一次 SSID，SSID 变了才动规则，没变就跳过
- 每 20 秒做一次幂等校验：链被 netd 重建、条数被改，都自动补回

## 六、为什么不需要 VPN、不需要保活

VPN 方案要 `VpnService` 接管全部流量再筛，占一个系统 VPN 槽位、要前台服务、要各家白名单保活。模块方案直接在内核丢包：

| | APK 版 | 本模块 |
| --- | --- | --- |
| 占用 VPN | 是 | 否，可与其他 VPN 共存 |
| 前台通知 | 有 | 无 |
| 被系统杀 | 要保活 | init 拉起，杀不掉 |
| 拦截粒度 | 应用级 | UID 级（含子进程） |
| 需要 root | 否 | 是 |

## 七、已知边界（这些是真实存在的，不是免责声明）

1. **isolated process**：WebView 的沙箱渲染进程 UID 与应用主 UID 不同，极少数应用把网络请求放在沙箱进程里，只有主 UID 被拦时可能漏。绝大多数应用的网络出口在主进程，实测有效；如果遇到漏网，告诉我具体应用，我加 UID 范围规则。
2. **切网窗口**：从别的 WiFi 切回目标 WiFi，系统换 IP 本身会断一次连接，规则在 2 秒内重新应用。要做到更快，把 `config/state.conf` 里的 `poll=2` 改成 `poll=1`，代价是耗电略高。
3. **ROM 差异**：少数 Android 14+ 定制 ROM 如果把 iptables 彻底换成 nftables，`owner` 匹配会失效。自检第 2 项会直接告诉你。
4. **多用户**：只处理主用户（user 0）的 UID，工作资料/分身里的同一应用是另一个 UID，需要单独加。
5. **卸载安全**：`uninstall.sh` 会先停守护再删链，即使模块目录被删，规则也不会残留（不会出现「卸了模块结果整机没网」）。

## 八、打不开 / 读不到数据怎么排查

v2.1 起页面上有一张 **环境诊断** 卡，打开就会自动跑，逐条告诉你卡在哪一层：

| 诊断项 | 红/黄意味着 |
| --- | --- |
| ksu 对象 | 红：页面不是在 KernelSU 里打开的，所有命令都执行不了 |
| exec 参数个数 | 用来判断你手机上 KSU 的接口形式，配合下一行看 |
| root 身份 | 黄：`id` 能跑但拿不到 uid=0，root 没生效 |
| 调用方式 | 显示 callback / promise / sync，说明命令用哪种签名跑通的 |
| 脚本路径 | 红：`/data/adb/modules/wifiguard/bin/wg.sh` 不存在，模块没解压好 |
| 读取当前 WiFi | 黄：命令能跑但拿不到 SSID，通常是没连 WiFi 或 ROM 限制 |

如果诊断第一行就是红，问题不在脚本而在打开方式：必须从 KernelSU 管理器 → 模块 → WiFiGuard 卡片上的「打开」进入，直接从文件管理器点开 index.html 是不会有执行权限的。

如果诊断显示「10 秒没有返回」，说明你机器的 `ksu.exec` 既不回调也不返回，页面已经把三种已知签名都试过了。这种情况可以用下面的命令手动确认脚本本身是否正常：

```sh
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh selftest'
```

- 这条能出结果 → 脚本没问题，只是页面执行接口版本不兼容，把诊断卡内容发我，我按你机器的签名改
- 这条也卡住 → 把 `su -c 'iptables -S OUTPUT'` 的输出发我，多半是 iptables 或权限层的问题

## 九、常用命令（想手动调时）

```sh
su
sh /data/adb/modules/wifiguard/bin/wg.sh status     # 看状态
sh /data/adb/modules/wifiguard/bin/wg.sh selftest   # 自检
sh /data/adb/modules/wifiguard/bin/wg.sh start      # 启动守护
sh /data/adb/modules/wifiguard/bin/wg.sh stop       # 停守护
sh /data/adb/modules/wifiguard/bin/wg.sh purge      # 清规则（卸载用）
```

## 十、文件结构

```
/data/adb/modules/wifiguard/
├── module.prop          模块信息
├── service.sh           开机启动守护
├── uninstall.sh         卸载清理
├── bin/wg.sh            核心逻辑（状态/应用/WiFi/规则/守护/自检）
├── webroot/index.html   配置界面（自包含，无外链）
├── config/
│   ├── apps.txt         受管应用包名，一行一个
│   ├── ssids.txt        触发 WiFi，存 base64 避免特殊字符
│   └── state.conf       enabled / poll
└── wg.log               拦截日志，超 300 行自动截断
```

## 十一、为什么配置搬到了文本菜单

你手机上的实测结果：

| 调用 | 结果 |
|---|---|
| `ksu.exec(cmd, opts, cb)` / `exec(cmd, cb)` / `exec(cmd)` | 三种全 10 秒超时，无返回 |
| `ksu.spawn` 的四种写法 | 全部无响应 |
| `ksu.listPackages()` | 返回 `Method not found` |
| 所有 ksu 函数 | 都是 `function () { [native code] }`，看不到参数 |

同一时间，在 Termux 里跑 `su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh selftest'`，十项全绿：root uid 0、owner 匹配、ip6tables、base64、`cmd wifi`、当前 WiFi、**477 个应用 UID**、守护进程 pid 在跑。

所以：**模块脚本是好的，是这个 KernelSU 版本的 WebUI 桥没把 native 方法注册进去**。管理器给页面挂了 `exec`、`spawn`、`io`、`listPackages` 这些名字，但背后是空的，一调用就挂住。`Method not found` 就是证据——连"查应用列表"这个最基础的方法都不存在。

页面侧修不了：函数体是 native code，参数签名完全不可见，任何调用形态都是盲猜。

v3.0 的做法是把配置搬到 `action.sh`：模块卡片点「执行」，管理器用**真正的 root shell** 跑它——和你在 Termux 里已经跑通的那条命令是同一条路。

功能一个没少：选应用、选 WiFi、开关拦截、立即应用规则、自检、看日志。

## 十二、如果点「执行」也没反应

按顺序看：

1. 卡片上有没有「执行」按钮 —— KernelSU 0.9.x 之后有；没有的话直接开 Termux 跑
   `su -c 'sh /data/adb/modules/wifiguard/action.sh'`
2. 菜单一闪就退 —— 说明 `read` 读不到输入，用上面 Termux 的方式跑（Termux 的终端输入一定可用）
3. 报 `wg.sh: not found` —— 模块没装到位，看 `/data/adb/modules/wifiguard/bin/wg.sh` 在不在
4. 想让我改 bug，把终端报错那几行整屏截图发我，比截图页面有用得多

## 十六、v3.2：判定改成「读不到不拆」

**现象**：装上 v3.1 之后，有时候打开 App 也拦不住。

**原因**：判定太激进。守护每 2 秒读一次 SSID，只要这一次读不到，就直接 `detach_rules` 把规则全拆、彻底放行。而校园网未认证、DHCP 拿不到 IP、WiFi 正在切换的瞬间，恰恰是频繁读不到 SSID 的 —— 于是规则被反复拆掉又重建，你测试时很可能正好落在「拆掉」的那几秒。

**v3.2 改了三处**：

1. **失联宽限（默认 60 秒）**：读不到 SSID 时，只要距上次成功匹配不超过 grace 秒，就继续拦。只有明确读到「另一个 WiFi 的名字」才立刻放行。判断依据记在 `config/lastmatch`，App 和守护共用同一份，所以从 App 里勾选也不会因为读不到 SSID 被误判成放行。
2. **加互斥锁**：App 和守护会同时改防火墙链，以前可能互相把规则清掉。现在改链前都会抢 `模块目录/.lock`，抢不到就等。
3. **状态口径统一**：`status` 里的 `target` 用同一套宽限逻辑，App 顶部显示「正在拦截」时，规则就是真的挂着的。

**要调宽限期**：编辑 `config/state.conf` 加一行 `grace=180`（秒），守护下一轮就生效，不用重启。校园网认证特别慢可以调大。

**安装时旧守护会自动停掉**：update-binary 里加了 stop，因为老进程内存里跑的是旧脚本，不杀掉的话覆盖了文件它也不会换逻辑。

## 十七、出问题先看日志

```
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh log'
```

日志里只会出现这几种行，直接对号入座：

| 日志 | 含义 |
|---|---|
| `拦截开启 ssid=xxx count=n` | 判定命中，n 条规则挂上了 |
| `拦截关闭 ssid=xxx` | 判定不满足，规则拆了（看 ssid 是不是空的或别的网络） |
| `规则被系统重置，已重建 count=n` | 系统重写了 iptables，守护自己修回来了 |
| `放行（当前不满足条件）ssid=` | App 侧触发的一次 apply 判定为放行 |
| `守护启动 pid=x` | 守护起来了 |

如果日志里在「开启」和「关闭」之间反复跳，说明 SSID 读取不稳定 —— 把 grace 调大。

## 十八、v3.3：修掉 count=0（规则一条都没挂上）

日志实证：

```
11-27 16:04:47 已拦截 UID 规则数=0 ssid=SIAS-STU
11-27 16:04:49 拦截开启 ssid=SIAS-STU count=0
```

**`count=0` 表示防火墙链里没有任何规则**，`OUTPUT` 的跳转指向一条空链，等于完全放行。这时候界面还写着「正在拦截」是最误导的。

**原因**：把包名换成 uid 的两条路 —— `pm list packages -U` 和 `dumpsys package` —— 在你的 root 环境里都返回空（大概率是 pm 在 daemon 的启动环境里拿不到数据，且结果被缓存了一整个生命周期）。每个包都解析不到 uid，于是全被跳过，`n=0`。

**v3.3 改了四处**：

1. **uid 改成读数据目录属主**：`stat -c %u /data/user/0/<包名>`。这是内核自己记的属主，不依赖任何 Java 服务，微秒级返回，比 pm 快上百倍
2. **三层回退**：目录属主 → pm 缓存 → dumpsys，任何一层拿到就用
3. **挂不上时写日志**：`跳过 <包名>：查不到 uid` / `iptables 拒绝 <包名> uid=<数字>`，下次 count=0 能直接看出是哪一环
4. **界面不再骗人**：判定命中但规则为空时显示「拦截未生效 · 规则为空」（橙色灯），不再显示「正在拦截」

**验证顺序**：

```
# 1. 看 uid 解析是否正常（第二列应该是数字）
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh apps | head -5'

# 2. 重启守护，让它用新脚本
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh stop; sh /data/adb/modules/wifiguard/bin/wg.sh start'

# 3. 等 3 秒看状态和日志
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh status; sh /data/adb/modules/wifiguard/bin/wg.sh log'
```

状态里 `rule|1` 才是真的在拦。日志里应该出现 `拦截开启 ssid=... count=2`。

**如果 count 还是 0**：看日志里是哪一种 ——
- `跳过 xxx：查不到 uid` → uid 还是拿不到（把那条包名发我）
- `iptables 拒绝 xxx uid=1234` → 是 iptables 后端不支持 `--uid-owner`（这就得换 iptables-legacy，日志会直接告诉我是这条）

这两种是完全不同的修法，日志能一次性分清，不用再猜。

## 十九、v3.4：分身应用的多 uid 和反复重建

日志给的答案：

```
16:12:18 iptables 拒绝 com.nanocloud uid=10372,1010372
16:12:24 iptables 拒绝 org.telegram.messenger.web uid=10377,1010377
```

**`uid=10372,1010372` 是两个 uid 用逗号连在一起**。后面那个是加了 1000000 偏移的，也就是开了应用分身 / 工作资料之后的第二个实例。`iptables --uid-owner` 只接受单个数字，逗号这种写法直接报错，整条规则被拒 —— 所以这个应用一条规则都没挂上。

同时规则数在 0 → 5 → 8 之间涨，是因为原来的校验要求「链内条数 == 期望条数」。只要有一条被拒，这个等式永远不成立，于是每 2 秒就把链清空重挂一次，**每次清空到重挂之间是彻底放行**，测试时很容易正好撞进这个空窗。

**v3.4 改了三处**：

1. **多 uid 拆开逐个挂**：`10372,1010372` 会变成两条规则，主应用和分身都拦住
2. **校验从 `==` 改成 `>=`**：链里条数不低于期望就算生效，不再因为个别规则被拒而无限清链重建
3. **校验失败时日志带数字**：`规则被系统重置，已重建 count=4（链内=2 期望=4）`，出问题一眼能看出差在哪

**装完验证**：

```
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh stop; sh /data/adb/modules/wifiguard/bin/wg.sh start'
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh log'
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh status'
```

正常应该是：

- 日志里出现 `拦截开启 ssid=SIAS-STU count=4`（勾了 2 个应用、其中都有分身，所以 4 条）
- 不再出现 `iptables 拒绝`
- 状态里 `rule|1`
- 界面顶部显示「正在拦截」而不是「拦截未生效」

如果还有 `iptables 拒绝` 但 uid 是单个数字，那才是 iptables 后端不认 `--uid-owner`，属于另一类问题，把那条日志发我。

## 二十、v3.5：断开 WiFi 为什么还拦着 / 重装为什么丢配置

### 1. 没连指定 WiFi 也被拦

以前只要"读不到 SSID"就一律按宽限期继续拦 60 秒。但读不到 SSID 其实分三种完全不同的情况：

| 情况 | 应该怎么做 | 以前的做法 |
|---|---|---|
| WiFi 总开关关着 | 立即放行 | 还继续拦 60 秒 |
| WiFi 开着、连着网络（wlan0 有 IP），只是名字没读出来 | 宽限期继续拦（认证中、刚切换） | 对 |
| WiFi 开着但什么都没连上（在走流量） | 立即放行 | 还继续拦 60 秒 |

所以关掉 WiFi 或者切到流量以后，还会被多拦一分钟。

v3.5 加了两个探针：

- `wifi_switch_on`：读 `settings get global wifi_on`，判断 WiFi 总开关
- `wifi_link_up`：看 `ip addr show wlan0` 有没有 IPv4 地址，判断"确实连上了某个网络"

新的判定：

- WiFi 关着 → 立刻放行
- 有链路但读不到名字 → 按宽限期（默认 60 秒）继续拦
- 没链路 → 只有掉线头 10 秒算"切换中"，10 秒后立刻放行

界面状态也改成跟守护用同一套判定（`cmd_status` 直接调用 `decide_now`），不会再出现"界面说待命、实际还在拦"这种不一致。

### 2. 重装模块丢勾选

旧的配置放在 `/data/adb/modules/wifiguard/config`，而这个目录正好是 KernelSU 安装模块时会被整体替换的地方，包里的空 `apps.txt` 会把你的勾选盖掉。

v3.5 把配置和日志搬到了**模块目录之外**：

```
/data/adb/wifiguard/config/apps.txt     受管应用
/data/adb/wifiguard/config/ssids.txt    触发 WiFi
/data/adb/wifiguard/config/state.conf   开关、轮询间隔、宽限期
/data/adb/wifiguard/wg.log              日志
```

这个目录不归模块管，覆盖安装、卸载重装都不会碰它。另外 `update-binary` 在安装阶段会尝试从 `/data/adb/modules/wifiguard/config` 抢救旧配置并写进新位置，所以这次从 v3.4 升上去**大概率不用重新勾**。

**注意**：如果你是先在 KernelSU 里「移除模块」再装回来，移除那一步会把模块目录整个删掉，旧配置就没了 —— 这一次还得重新勾一次。从 v3.5 之后就不会再有这个问题，因为配置已经不在模块目录里了。

### 3. 想彻底清空配置

```
su -c 'rm -rf /data/adb/wifiguard'
```

这会连日志带配置一起删掉，下次打开界面就是全新状态。

### 4. 验证是否生效

```
su -c 'sh /data/adb/modules/wifiguard/bin/wg.sh status'
```

看 `target|` 和 `rule|` 两行：

- 连着目标 WiFi：`target|1`、`rule|1`、界面"正在拦截"
- 断开 WiFi 或走流量：几秒内变 `target|0`、界面"未在目标 WiFi，已放行"
- 切到别的 WiFi：立刻 `target|0`
