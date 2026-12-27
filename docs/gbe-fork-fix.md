# gbe_fork 崩溃根因与修复（2026-12-28）

> 结论：**不是 gbe_fork 返回值/数据结构问题，而是 gbe_fork 的 `ConvertPingLocationToString` 用 `strncpy(pszBuf, "fra=10+2", cchBufSize)` 把 1024 字节的缓冲区整段 NUL 填充，写爆了 GodotSteam 调用方只有 513 字节的栈缓冲区，冲掉两层返回地址 → `ret` 跳到 0 → 0xc0000005。**
> 我们自己的代理（`src/proxy/hooks.c`）接管这个调用、只写「字符串 + 1 个 NUL」，崩溃消失；之后 gbe_fork 的 CreateListenSocketP2P / ConnectP2P 在 Defilade 大厅联机上**实测能用**：同机双开两个实例能互相看到房间、加入、开战、连上并同步对局。

## 1. 复现与取证

复现（`D:\SteamLANTest\defilade_gbe2`，proxy → gbe_fork）：
点「多人游戏」→「创建房间」后，trace（steam_api64 proxy）最后几行：

```
GetLocalPingLocation(self=..., result=...) -> 2.000000
ConvertPingLocationToString(self=..., loc=..., buf=0x...C5F0, size=1024)
【进程崩溃】0xc0000005，faulting module unknown offset 0x0（BEX64）
```

WER LocalDumps 留下了全量转储：`%LOCALAPPDATA%\CrashDumps\Defilade.exe.<pid>.dmp`（每次崩都有）。
用自写的 minidump 解析脚本（`dumpan.py`/`inspect*.py`，见 temp 目录）看崩点：

* 异常 `0xC0000005`，`ExceptionAddress = 0`，`params[0]=8`（执行空地址）；
* `Rsp` 所在处一路到 `rsp+0x1c8` 全是 0（除了 `rsp+0x58` 的 String 指针），`rsp+0x1c8` 处是一个 `Defilade.exe+0xcecec7b`；
* 上面的栈（`0xba42d32` 等）是 GDScript VM 正在调 `Steam.convertPingLocationToString`。

在 proxy 里加了 `STEAMLAN_DEBUG=1` 才启用的调试设施（`crashlog.c` + `probe.c`）：

1. `crashlog.c`：VEH 日志（异常码/寄存器/栈/模块偏移 + 主线程 RIP 采样）+ 单步跟踪（`STEAMLAN_STEP=1`，在 `ConvertPingLocationToString` 返回前给 EFLAGS 置 TF）。
2. `probe.c`：把 `Defilade.exe+0xcecec78` 的 `call qword ptr [rax+0x48]` 临时改成 `int3`，在 VEH 里记下被调地址再模拟 call。
   实测该点即 **`GDExtensionMethodBind::call` → `call_func`**，目标恒为 `libgodotsteam...+0x110940`。

单步跟踪（`trace_gbe11.log`，552 步）关键结论：

* `Defilade.exe 0xcecec20` = Godot 的 `GDExtensionMethodBind::call`（`Variant ret; call_func(method_userdata, instance, args, argc, &ret, &ce);`）；
* 0xcecec78 调到 `libgodotsteam+0x110940`（godot-cpp 的 `MethodBind::bind_call`），它 `call [vtable+0x18]` = `MethodBindTR<String,PackedByteArray>::call`，后者调用 `Steam::convertPingLocationToString`（`libgodotsteam+0x11a30`）；
* `Steam::convertPingLocationToString` 的栈帧：`char buffer[512 + 1]` 在 `rsp+0x240`，帧结束处（`rsp+0x478`）就是它的返回地址；本次调用中，**它的返回地址、以及它上面 `bind_call`/`MethodBindTR::call` 的返回地址全被 0 覆盖**；
* 最后几步：`0x11af4 add rsp, 0x458` → 弹 4 个保存寄存器 → `0x11aff ret` → 从 `[rsp]` 读出 0 → RIP=0 崩溃。

## 2. 根因

gbe_fork（release-2026_09_27，`dll/steam_networking_utils.cpp`）：

```cpp
void Steam_Networking_Utils::ConvertPingLocationToString(const SteamNetworkPingLocation_t &location, char *pszBuf, int cchBufSize)
{
    strncpy(pszBuf, "fra=10+2", cchBufSize);   // ← 这里
}
```

`strncpy(dst, src, n)` 会把 `n` 个字节**全写满**（不足部分补 NUL）。
Defilade 用的 GodotSteam GDExtension：

```cpp
String Steam::convertPingLocationToString(PackedByteArray location) {
    ...
    char buffer[512 + 1]{};
    SteamAPI_ISteamNetworkingUtils_ConvertPingLocationToString(
        SteamAPI_SteamNetworkingUtils_SteamAPI(), ping_location, buffer,
        k_cchMaxSteamNetworkingPingLocationString);   // ← trace 里 size=1024
    location_string += buffer;
    return location_string;
}
```

即**调用方只给了 513 字节的栈缓冲区，却告诉被调方 `cchBufSize = 1024`**（`k_cchMaxSteamNetworkingPingLocationString` 在 SDK 里是 1024）。
真实 Steam 的实现只写「字符串 + 结束符」（我们抓到真实输出 184 字节），不补满，所以从来没事；gbe_fork 的 `strncpy(..., 1024)` 一次写 1024 字节，**多写的 511 字节是 0**：
正好盖住 `buffer` 后面 511 字节的调用者栈帧（`MethodBindTR::call` 的局部、`bind_call` 的返回地址 `libgodotsteam+0x11096b`、以及 `Steam::convertPingLocationToString` 自己的返回地址），于是返回时 `ret` 弹出 0，跳到地址 0 崩溃。

这解释了之前所有「奇怪」的现象：

* 把 `GetLocalPingLocation` 的 512 字节换成真实 Steam 抓到的数据（`pingloc_real.bin`，age=4.764718）、把输出换成真实完整字符串（`pingstr_real.txt`）——**仍然崩**：因为 gbe 的 `strncpy` 补 0 发生在我们的替换之前，栈已经坏了；
* 以前在 proxy 里「输出真实 ping 串」也用 `strncpy(buf, kFake, size-1)`（size=1024），照样补 1024 字节，所以也崩；
* 崩溃点之后没有任何 Steam API 调用（return 前就死了）；dump 里 `rsp..rsp+0x1c8` 一整段是 0。

## 3. 修复（已提交）

* 文件：`src/proxy/hooks.c` 的 `h_ConvertPingLocationToString`
* 做法：**不再调用 gbe 的 `ConvertPingLocationToString`**，自己把字符串按 `memcpy(strlen) + 末尾 1 个 NUL` 写进缓冲区（不补 0）。
  默认输出和 gbe 的桩一样是 `"fra=10+2"`；调试可用 `STEAMLAN_PING_STR=<file>` 换成真实 Steam 字符串。
* 部署方式不变：`src/proxy/gen/steam_api64.dll` 放到游戏目录的 `steam_api64.dll`，同目录 `steam_api64_orig.dll` = gbe_fork 的 `release/regular/x64/steam_api64.dll`（即 `D:\SteamLANTest\defilade_gbe2` 的结构）。
* 给 gbe_fork 上游的建议补丁（本仓库没有提交 gbe_fork）：把那行改成
  `snprintf(pszBuf, (size_t)cchBufSize, "fra=10+2");` 或 `strncpy(pszBuf, "fra=10+2", strlen("fra=10+2") + 1);`（补 0 只到字符串结束）。
  在没打这个补丁前，**必须走我们的 proxy**。

### 调试设施（只在 `STEAMLAN_DEBUG=1` 时安装，默认不启用）

* `src/proxy/crashlog.c`：VEH 崩溃日志（异常、寄存器、栈、模块名+偏移；主线程 RIP 采样）；`STEAMLAN_STEP=1` 时在 `ConvertPingLocationToString` 返回前开单步跟踪（每步打一行 `st ... rip/regs`，上限 80000 步）。
* `src/proxy/probe.c`：在 `Defilade.exe+0xcecec78` 下 INT3 记录 `GDExtensionMethodBind::call` 的 `call_func` 目标并模拟 call。
* `hooks.c` 环境变量：`STEAMLAN_PING_LOG_HEX=1`（打印 512 字节 ping location 的 hex）、`STEAMLAN_PING_RAW=<file>`+`STEAMLAN_PING_AGE=<f>`（用真实 Steam 抓到的数据替换 `GetLocalPingLocation` 输出）、`STEAMLAN_PING_STR=<file>`（替换 `ConvertPingLocationToString` 输出）。
* 这些都不是运行时必需的；关闭时（默认）只保留 `ConvertPingLocationToString` 的安全写法。

## 4. 验证（2026-12-28 01:5x）

构建：`cmd /c D:\Code\SteamLAN\src\proxy\build.cmd`（这里的工作树）→ `BUILD OK: ...\src\proxy\gen\steam_api64.dll`（427008 字节）。
把 dll 复制到 `D:\SteamLANTest\defilade_gbe2\steam_api64.dll`、`defilade_gbe3\steam_api64.dll`。

### 4.1 崩溃消失（单实例，defilade_gbe2，默认无调试环境变量）

驱动：`repro.ps1`（启动 → 等 `[boot] tester menu up` → PostMessage 点 (186,512) 多人游戏 → 点 (172,464) 创建房间）。
trace（`D:\SteamLANTest\L_final2.log`）：

```
call  522 SteamAPI_ISteamNetworkingUtils_ConvertPingLocationToString
nu    ConvertPingLocationToString(self=..., loc=..., buf=..., size=1024) -> "fra=10+2" (len=8, no NUL padding)
call  450 SteamAPI_ISteamMatchmaking_SetLobbyMemberData
mm    SetLobbyMemberData(109775241257758603, "hplace", "fra=10+2")
mm    SetLobbyMemberData(109775241257758603, "want", "w1")
mm    SetLobbyMemberData(109775241257758603, "ready", "1")
mm    SetLobbyMemberData(109775241257758603, "hspd", "1:8716")
```

没有再崩溃（进程存活；随后大厅界面正常，点「开战」进入对局，见 4.2 的第一段）。
（修复前同一步在 `ConvertPingLocationToString` 之后立刻 0xc0000005；修复后 trace 继续 `SetLobbyMemberData`。）

### 4.2 单实例建房 → 加机器人 → 开战 → 进对局

在大厅页点「东方 本方机器人 ›」（PostMessage 到 hwnd，客户区坐标≈(1083,346)）＋1 个 bot，再点左下「开战」（≈(190,1019)）。
trace（`L_host.log` 对应另一次双开测试；单实例那次 `trace_gbe12.log` 同样）：

```
SetLobbyData(lobby=..., key="state", val="starting") -> 1
SetLobbyData(lobby=..., key="state", val="ready") -> 1
CreateListenSocketP2P(vport=0, nopt=1) -> socket 1
CreatePollGroup() -> 1
每帧 ReceiveMessagesOnPollGroup（trace 里 300 次封顶）
```

godot.log：

```
[net] START from the lobby: CO-OP, host on side 0 force 0, humans [true, false], forces [1, 1]; ...
[net] FRONTLINES 2v2: humans [true, false], forces [1, 1], bots' seats ["e2"]
[net] hosting on Steam as 76561199948937516
[net] hosting from the lobby: the map is up, 0 joiner(s) to wait for
```

屏幕：进入战场（地图 LUHSKE/STARANKA/…，HUD 倒计时、兵力 100:100，横幅 "HOSTING - NOBODY HAS JOINED YET"）。

### 4.3 同机双开：列表可见 → 加入 → 开战 → ConnectP2P 连上 → 同步对局 ✅

第二个实例 `D:\SteamLANTest\defilade_gbe3`（与 gbe2 同法，硬链 `Defilade.exe/.pck` + 复制小文件；`steam_settings/configs.user.ini`：
`account_name=LANTest2`、`account_steamid=76561199948937517`、`local_save_path=./saves`，避免与第一个实例共用全局 `GSE Saves` 的 steamid）。

| 步骤 | 证据 |
| --- | --- |
| host 建房（LANTest，steamid …516），停在 `state=open` 大厅 | `L_host.log`：`CreateLobby(type=2, maxMembers=4)`；屏幕大厅显示 LANTest |
| client（LANTest2，…517）多人页列表看到房间 | `C1_list.png`：`公开房间 1 — LANTest — PvP · 1 of 4 in — 加入房间 ›`（gbe 的局域网大厅广播/发现生效） |
| client 点击加入 | `L_client.log`：`JoinLobby`，随后 `GetLobbyData(... "sgen"/"build"/...)`、`SetLobbyMemberData(..., "want", "w1")` 等；屏幕进入大厅页（西：LANTest 蓝、LANTest2 黄） |
| client 点东方空位「入座」 | `L_client.log`：`SetLobbyMemberData(..., "want", "e1")`；host 端轮询看到 `want=e1`，屏幕显示 LANTest2 在东方 |
| client 点左下「就绪」 | `L_client.log`：`SetLobbyMemberData(..., "ready", "1")`；host 屏幕提示变为「所有人都准备好了」 |
| host 点左下「开战」 | `L_host.log`：`SetLobbyData(state=starting)` → `CreateListenSocketP2P(vport=0, nopt=1) -> socket 1` + `CreatePollGroup() -> 1` → `SetLobbyData(state=ready)` |
| client 收到 state=ready 并连 host | `L_client.log`：`CreateListenSocketP2P -> 1`、`CreatePollGroup -> 1`、**`ConnectP2P(identity kind=16 id=76561199948937516, vport=0, nopt=1) -> conn 2`** |
| host 接受连接 | `L_host.log`：`AcceptConnection(2) -> 1`；两边持续 `ReceiveMessagesOnPollGroup`，`SendMessageToConnection` 走数据 |
| 游戏层连接/握手/同步 | godot.log（两个实例共用一个文件、行交错）：`[net] joining steam:76561199948937516`、`[net] peer 176125975 connected over Steam (76561199948937517, seat e1)`、`[net] hello from LANTest2 (v0.1.277  build 26 Dec 12:20)`、`[net] live`、`[net] 11 packets that came during the replay let through`、`[net] LANTest2 caught up: 7 world events and 24 men replayed in 8.1 s, 9.7 s after LIVE` |
| 两边都在对局里 | `H9full.png`：host 屏幕 "VERSUS · YOU ARE BLUE"，名单 LANTest + LANTest2；`C9full.png`：client 屏幕 "VERSUS · YOU ARE RED · LANTest'S GAME · 798 MS"，同一局 |

（`D:\SteamLANTest\` 下的 `H*_full.png / C*_full.png` 是 2560x1440 的 PrintWindow 截图；`_s.png` 为缩略。）

## 5. 还没验证 / 注意点

* **没在「两台机器」上验证**：只做了同机双开（gbe 官方警告同 appid 同机双开可能有网络问题，这次实测能连；本机 Radmin VPN 网卡 26.193.232.204 在，但没有第二台机器可测）。真·跨机还需要实测（gbe 的局域网广播 + 同网段/Radmin）。
* **没有真的操作打仗**：进入对局、同步（7 world events / 24 men）后没有点单位开火，没验证整局打完不断线。同机双开时 host 帧率只有 5~9 FPS（两个游戏实例 + 首次着色器编译 + 7600+ 单位场景），client 显示 798 ms 延迟；不代表真实双机表现。
* **光 game 的 godot.log 是两个实例共用同一文件**（`%APPDATA%\Godot\app_userdata\Defilade\logs\godot.log`），双开时行会交错；判读时看 `[steam] on:` 区分实例。
* **纯 gbe_fork（不套 proxy，`defilade_gbe`）不修还是崩**：根因在 gbe_fork 的 `strncpy`，我们只在 proxy 里接管；没给 gbe_fork 提 patch（见 §3 建议）。
* **proxy 的「开战/建房按钮坐标」**（2026-12-28 本机）：游戏窗口物理 2560x1440（DPI 缩放 125%），PostMessage 用客户区「逻辑」坐标：多人游戏 (186,512)、创建房间 (172,464)、大厅「开战/就绪」(190,1019)、东方 本方机器人 › (1083,346)、东方 入座 (1098,248)。`pwshot.ps1` 截的 2048x1154 图是物理 2560 的左上角裁切（= 坐标×1.25）；要看全窗口用 `pwshot2.ps1`（2560x1440）。点击只在窗口在前台时可靠（用 `focus.py` 把窗口 SetForegroundWindow 后再 PostMessage）。
* **没验证**：真实两机大厅列表可见性、Radmin 跨网、Steam 离线模式（gbe 用假账号，不需要 Steam 在线）、host 点「开战」前加 bot 的纯单人+bot 对局在双开时的表现。
