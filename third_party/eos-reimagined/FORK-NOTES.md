# EOS-Reimagined fork（Big Walk LAN）

- 上游：<https://github.com/anishgoyal1108/EOS-Reimagined>，tag `v0.1.0-alpha.2`，
  commit `82f0af9fe789f8c4b630a71f465356980de5b6be`（2026-12-25），**GPL-3.0**（`LICENSE` 原样保留）。
- 这里是为了 **Big Walk（AppID 1478500）局域网联机** 做的分叉：只改 5 个源文件（见
  `bigwalk/eos-reimagined-bigwalk-fork.patch`），其余与上游一致；`third_party/fltk`（只有
  `BUILD_MANAGER=ON` 的管理器 GUI 用）为减小仓库体积已删除，构建 `eos_shared` 不需要它。
- 构建（Windows，MSVC + CMake，见上游文档）：

  ```powershell
  $cmake = "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
  & $cmake -S third_party\eos-reimagined -B third_party\eos-reimagined\build -A x64 -DBUILD_TESTING=OFF
  & $cmake --build third_party\eos-reimagined\build --config Release --target eos_shared -- /m
  # 产物：third_party\eos-reimagined\build\Release\EOSSDK-Win64-Shipping.dll
  ```

## 改了什么、为什么

### 1. `EOS_Lobby_JoinLobbyById`：只看 `bEnableJoinById`，不再要求 `PUBLICADVERTISED`

文件：`src/interfaces/lobby/join.cpp`（`on_lobby_join_request`、`on_lobby_join_probe_request`）。

Big Walk 的「建立主机」用 `EOS_Lobby_CreateLobby`（ApiVersion=10）创建大厅，参数是
`PermissionLevel = EOS_LPL_JOINVIAPRESENCE (1)`、`bEnableJoinById = EOS_TRUE`、`MaxLobbyMembers = 12`，
大厅 ID 就是屏幕上 6 位「房间代码」；加入时用 `EOS_Lobby_JoinLobbyById(房间代码)`。
上游 EOSR 按「by-id 加入必须 `PUBLICADVERTISED`」处理，回 `EOS_Lobby_NotAllowed`（9016），
Big Walk 显示「无法连接！尝试连接主机服务器超时」。真实 EOS 后端里 `JoinLobbyById` 只要求大厅开了
`bEnableJoinById`（权限等级独立），改成只检查 `allow_join_by_id`。

### 2. Connect：Steam 登录凭证 → `EOS_EAT_STEAM` 外部账号（SteamID）+ 在 mesh 里交换

文件：`src/interfaces/connect.cpp`、`src/interfaces/connect.h`、`src/net/messages.h`、`src/net/wire.cpp`。

Big Walk 用 `EOS_Connect_Login` + `EOS_ECT_STEAM_SESSION_TICKET` 登录；进世界时 Mirror 的
`HouseAuthenticator` 把 SteamID / 昵称 / 版本发给主机，主机 `EOS_Connect_QueryProductUserIdMappings`
→ `EOS_Connect_GetProductUserExternalAccountCount` → `EOS_Connect_CopyProductUserExternalAccountByIndex(0)`
读对方的外部账号，用来核对「你是不是你声称的那个人」。上游 EOSR 只给每个玩家一个
`EOS_EAT_EPIC` 外部账号（AccountId = ProductUserId），于是主机永远判定
`SERVER: rejecting client that is attempting to spoof someone else's identity.`。

分叉做了：

- 本地 SteamID 识别：环境变量 `EOSR_STEAM_ID` 优先；否则对进程里已加载的 `steam_api64.dll`
  （未加载则 `LoadLibraryA("steam_api64.dll")`）调 `SteamAPI_SteamUser_v023/v022/v021/v020` +
  `SteamAPI_ISteamUser_GetSteamID`。这样 **Valve 原版（Steam 在线/离线登录过）** 与 **gbe_fork**
  （假账号）都会得到和游戏自己看到的一致的 SteamID。
- `connect_infos` 新增可选字段 `steam_id`（wire 里向后兼容：旧版对端没有该字段就是空），
  在 mesh 里互相交换，主机才有办法回答「这个远端 PUID 的 Steam 外部账号是什么」。
- 外部账号：SteamID 已知时，`GetProductUserExternalAccountCount` 返回 1、index 0 是
  `EOS_EAT_STEAM`（AccountId = SteamID，DisplayName = 昵称）；未知时保持原来的 `EOS_EAT_EPIC`。
  `GetProductUserIdMapping` / `QueryExternalAccountMappings` / `GetExternalAccountMappings` /
  `CopyProductUserExternalAccountByIndex|ByAccountType|ByAccountId` 都支持 Steam 类型。
- 登录日志会多一行 `connect: steam id <digits>`（写进游戏日志，便于确认读到的是哪个 ID）。

## 分叉产物

- `EOSSDK-Win64-Shipping.dll`：1,573,376 字节，sha256 `9c69abc9905fc3e55b9ad1b3827c9a335be040c75b3c587691bbbfc9b3d53014`
- 组件 zip：`bigwalk-eos-v1.zip`（见 `docs/bigwalk-eos.md` §6 / `presets/bigwalk.json`）
