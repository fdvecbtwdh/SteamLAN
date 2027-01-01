# Scam With Your Friends（AppID 4954910）KolkataApi 调用链、登录门禁与 B1 绕过补丁

> 2027-01-02。只读逆向（没有启动游戏、没有桌面/GUI 操作）。样本：`F:\SteamLibrary\steamapps\common\Scam With Your Friends`，
> 版本 `0.1.106-swyf`（Unity 6000.3.26f1，Mono）。
> 相关文档：`docs/universal-rollout.md` §5（本次结论已回填）。

## 0. 结论（先看这里）

1. **登录门禁就是一个布尔值**：`KolkataApi.CanStartGame`。所有入口——主菜单 Play、Host 建房、Join 加入、
   Steam 好友邀请、`NetworkingInitializer` 开局前、`SteamJoinFriendsThroughOverlay` 进大厅——都调
   `BackendAuthenticationStatusSource.RequireGameSignIn()` → `Current.CanStartGame`。红屏+`PiracyAlarm` 警报只由
   `KolkataApi.ShowPiracyMarkers` 控制。两个开关都在 `Assembly-CSharp.dll` 的 `KolkataApi` 里，改它们不需要动任何协议/Steam/资产。
2. **联机传输不依赖官方后端**：建房/加入/开局 = Steam 大厅（`SteamCreateLobbyForServer` / `SteamJoinFriendsThroughOverlay`，
   用 `SteamMatchmaking.CreateLobby/JoinLobby/SetLobbyData`）+ Mirror 的 **`MetaFizzySteamworks`**（`SteamNetworkingSockets.ConnectP2P` /
   `CreateListenSocketP2P`，直连 Host 的 SteamID）。大厅码 = Steam 大厅 ID（`ulong`）或 `steam://joinlobby/<appid>/<lobbyid>/`。
   没有任何「服务端发房间码/对局凭证」。
3. **但 AI 玩法依赖官方后端**：游戏内所有 AI 对话（Caller 回复、客户信息、Boss 评价/嘲讽）都走 `kolkata-ai.jataterworldwide.com`
   （`/auth/ai-token` → `/v1/limits` → `/v1/prompts` → `/v1/chat/completions`），语音识别走 `wss://kolkata-ai.../v1/speech/dialogue`。
   拿不到 session token 时这些调用全部失败，但**不会卡死**：`VictimCall` 有确定性 fallback 台词（`GetFallbackLine()`），
   本地 Whisper/Vosk/PocketTTS 仍在。游戏流程、联机、存档正常，只是 Caller「变哑巴」（固定台词）。
4. **回答「客户端绕过登录门禁有没有意义」**：
   - 对单机/联机本身：**有意义**——绕过门禁后能进主菜单、能建房/加入/开局（只要 Steam 大厅+P2P 通）。
   - 对「恢复原版体验」：**不够**——没有官方后端就没有 AI 对话/Discord VIP/公告/云端语音/官方目录；只能算「可玩但降级的 LAN/离线」。
   - 对 SteamLAN：**有机会做成 LAN**（传输层是 Steam-only 的，没有后端参与），但前提是 gbe_fork 伪 Steam 下
     `SteamMatchmaking` + `SteamNetworkingSockets` P2P（无 Valve 中继可用时能否直连）能工作——**这点未验证**。
5. 已产出 **B1 客户端补丁**（4 个方法体改为常量，见 §7）：`D:\SteamLANTest\scam_b1\`，已装进测试副本
   `F:\SteamLANTest\scam_test`（静态验证通过；**运行时验证还没做**，正版目录未动）。

---

## 1. 对象与工具（命令 + 退出码）

| 动作 | 命令 | 退出码 |
|---|---|---|
| 列类型 | `ilspycmd -l c Assembly-CSharp.dll`（1512 类）/ `ScriptsAssDef.dll` | 0 |
| 反编译 | `ilspycmd -p -o decomp Assembly-CSharp.dll`（728 .cs）/ `-o decomp_def ScriptsAssDef.dll`（755 .cs） | 0 |
| 打补丁/校验 | `dotnet build -c Release`（Mono.Cecil 0.11.6）；`patcher.exe dump|patch|verify|diff …` | 0 |
| 反编译核对补丁 | `ilspycmd -t KolkataApi -o ilspy_patched Assembly-CSharp.patched.dll` | 0 |

- 反编译/工具产物全在临时目录 `C:\Users\gusiy\AppData\Local\Temp\opencode\re_scam\`（不进仓库）。
- **注意**：游戏逻辑分两个程序集：
  - `Assembly-CSharp.dll`：`KolkataApi`、`AIConversation`、`VictimCall`、`NetworkedCall`、`KolkataPlayerVoice`、`Feedback*`、`Kolkata.API.Wip.*`、`Kolkata.Characters.*` 等；
  - `ScriptsAssDef.dll`（3.45 MB）：`SteamManager`、`MetaFizzySteamworks`、`SteamCreateLobbyForServer`、`SteamJoinFriendsThroughOverlay`、
    `NetworkingInitializer`、`MainMenuUI` / `MainMenuToolkitController` / `MainMenuConnectionStatus`、`BackendAuthenticationStatusSource`、
    `HostAiSettings`、`ScammerGameManager` 等。
  - 参考：`com.rlabrecque.steamworks.net.dll`（Steamworks.NET）、`Mirror*.dll`、`kcp2k.dll`、`SimpleWebTransport.dll`（未用）等。

---

## 2. 官方后端域名与全部端点

### 2.1 主机 / Origin（`KolkataApi`）

| 用途 | 地址 | 证据 |
|---|---|---|
| Auth 服务 | `https://kolkata-auth.jataterworldwide.com` | `EdgeBase(false)` → `BackendOrigin("auth")` → `DirectBackendOrigin("auth")` = `"https://kolkata-" + "auth" + ".jataterworldwide.com"` |
| AI 服务 | `https://kolkata-ai.jataterworldwide.com` | `EdgeBase(true)` → `BackendOrigin("ai")` |
| Feedback 服务 | `https://kolkata-feedback.jataterworldwide.com` | `FeedbackBaseUrl => BackendOrigin("feedback")` |
| 备用 auth 主机（仅当 kolkata-auth 连接失败且 HTTP≤0，试一次） | `https://kolkata-ai.jataterworldwide.workers.dev` | `SendAuthWithBackupAsync` 日志 `Auth domain connection failed; trying backup once … host=kolkata-ai.jatater-worldwide.workers.dev`（代码字面量 `kolkata-ai.jataterworldwide.workers.dev`） |
| 生产中继（可选，`enableProductionRelay`/`automaticRelay` 时才走） | `https://85-9-221-107.fi-hel2.upcloud.host/production/<service>` | `RelayOrigin`；探针 `GET /_relay/ready?bytes=32768`（要求响应头 `X-Kolkata-Ready` + 32768 B） |
| 开发后端 | `https://kolkata-<service>-development.jataterworld-wide...`（`.workers.dev`） | `UsesDevelopmentBackend`；开发还带 `useLocalhost` → `http://127.0.0.1:8790`（auth）/ `8791`（ai） |
| Qwen TTS 模型下载 | `https://qwen-models.jataterworldwide.com/874fcb41ececda20bcbc0782d6b4ea7f7d069ea8/<file>` | `Kolkata.QwenTts.QwenModelFile.Url` |
| Feedback 附件 R2（预签名） | `07b80992b79c1923a3ec7460c382efc9.r2.cloudflarestorage.com/kolkata-feedback-production/...` | `FeedbackUploadUrl` 校验 |
| BYOK 直连（默认关闭） | `https://openrouter.ai/api/v1/chat/completions`、`https://inference.celeris.ai/celeris-1/v1/chat/completions` | `HostAiSettings.OpenRouterByokEnabled => false`、`HostCelerisSettings` |

实测日志（真 Steam 账号登录成功那次）走的是直连：`host=kolkata-auth.jataterworldwide.com path=/auth … result=Success http=200 bytes=386`，`CF-Ray: …-SIN`。

### 2.2 Auth 主机端点（`kolkata-auth`）

`EdgePostAsync(ai:false, path, body, jwt, …)` 发 POST，body 为 JSON；带 `Authorization: Bearer <jwt>` 时才传 jwt。

| 方法/路径 | 鉴权 | 请求体字段 | 响应字段 / 读到的东西 | 调用时机 / 调用点 |
|---|---|---|---|---|
| `POST /auth` | 无 | `ticket`（`SteamUser.GetAuthTicketForWebApi("kolkata-auth")` 返回的十六进制票据）、`appid`（`SteamUtils.GetAppID()`，即 `4954910`）、`steamid`（`SteamUser.GetSteamID().ToString()`） | `token`（session JWT） | 启动初始化后立刻；失败每 15 s 重试；`ForceReauth()`；`EnsureEdgeSessionAsync`（`_003CEnsureEdgeSessionAsync_003Ed__174`） |
| `POST /auth/status` | Bearer session | `{}` | `credits_available`、`discord_bonus_claimed`、`role`（`vip`/`unlimited`/缺省=Normal）、`access`（`lobby_unlimited`）；另读响应头 `Date` 作为服务器时间 | `/auth` 成功后立刻（`AcceptEdgeSessionAsync`）；之后 `LoadEdgeStatusAsync`（`RefreshAiCreditStatus` / 启动校验） |
| `POST /auth/ownership` | 无 | `steamid`、`appid` | `steamid`、`appid`、`ownsapp`（bool） | 只在 `/auth` 401 `STEAM_REJECTED`（或 steam 票据阶段失败）后的兜底：`CheckEdgeOwnershipAfterTicketFailureAsync`；结果 `ownsapp=false` 会置 `edgeOwnershipMissing=true` → 红屏 |
| `POST /auth/ai-token` | Bearer session | `lobby_id`（Steam 大厅 ID 字符串）、`cloud_speech: true` | `token`（ai JWT，600 s）+ 同 `/auth/status` 的状态字段 | 进大厅后 `MaintainEdgeAiTokenAsync` 每 500 ms 观察 `OfficialEdgeLobbyId()`，变化即拉；AI token 到 `exp-60` 刷新（`RefreshEdgeAiTokenAsync`） |
| `POST /auth/discord-vip` | Bearer session | `force`（bool） | `discord_vip`、`discord_vip_status`（`verified`/`not_linked`/`missing_role`/`not_member`/`verification_failed`）、`vip_valid_until`、`recheck_after`、`discord_url` | 主菜单轮询 `RefreshDiscordVipStatus` / `MaintainDiscordVipAsync` |
| `POST /auth/browser/begin` | 无 | `steamid`、`appid`、`locale` | `attempt`（GUID）、`game_secret`（64 位 hex）、`browser_url`（必须是 `https://<auth>/auth/browser/login…`，会 `Application.OpenURL`） | 点「Sign in with Steam」（浏览器兜底登录，`RecoverBrowserSessionAsync`） |
| `POST /auth/browser/poll` | 无 | `attempt`、`game_secret` | `state` = `complete`/`mismatch`/`cancelled`/`consumed`/…；`complete` 时带 `token` → 走 `AcceptEdgeSessionAsync` | 每 3 s 轮询，最多 10 分钟 |
| `POST /auth/browser/cancel` | 无 | `attempt`、`game_secret` | —（忽略） | 取消/超时 |
| `GET /v1/announcements` | 无 | — | `{ serverNow, announcement }` | 主菜单轮询（60 s×2^失败次数，上限 300 s；`MaintainAnnouncementsAsync`） |

### 2.3 AI 主机端点（`kolkata-ai`）

| 方法/路径 | 鉴权 | 请求体 / 头 | 响应/用途 | 调用点 |
|---|---|---|---|---|
| `GET /v1/limits` | Bearer ai（预热时也用 session） | — | `limits` JSON：`maxMessages`、`baseInputUnits`、`providerReserveUnits`、`messageFramingUnits`、`maxBodyBytes`、`categories.<cat>.{maxInputUnits,maxMessages,providerReserveUnits}`、`officialRoutes`（如 `deepseek`）、`speechAnalytics`、`inworldSttSpeech`、`access` 等 | `EdgeLimitsAsync` / `WarmEdgeLimitsAsync` / `FetchEdgeLimitsAsync`；校验 `ValidateOfficialRoute`、`ValidateEdgeHistoryLimits` |
| `GET /v1/prompts?ai_category=<cat>` | Bearer ai | `<cat>` ∈ `dialogue` / `boss_review`（额外 `&boss_review_version=2`）/ `boss_taunt` / `customer_info` | `prompt_version`、`system_prompt`、`response_format`、`limits` | `ResolveEdgePromptAsync`（`AIConversation.FreezePromptAsync` 请求 `resolve_prompt_version:true`） |
| `POST /v1/chat/completions` | Bearer ai | `ai_category`、`messages`（system 在 `prompt_appendix`，其余在 `messages`）、`prompt_version`、`session_id`、`lobby_session_id`、`response_format`、`official_route`（Host 选「Official Backend (DeepSeek)」时为 `deepseek`）、`prompt_revision`/`gameplay_route`/`gameplay_player`/`gameplay_owner_revision`/`prompt_sources`、`speech_input`（可选）、`model_settings`、`conversation_protocol` 等 | OpenAI 风格：`choices[0].message.content`、`usage`（`prompt_tokens`/`prompt_tokens_details.cached_tokens`/`prompt_cache_hit_tokens`）、语音回合的 `speech_receipt` | `CompleteOpenRouterAsync` → `NetworkedCall.CompleteEdgeForCallerAsync` → `CompleteEdgeLocalAsync`（Host 本地或转发给客户端 `RunEdgeClientRequestAsync`） |
| `WS /v1/speech/dialogue` | Bearer ai | 头：`Authorization: Bearer`、`X-Client-Version`、`X-Kolkata-Call`（call GUID）、`X-Kolkata-Turn`（turn GUID）、`X-Kolkata-Lobby`（大厅 ID）、`X-Kolkata-Speech-Provider`（`inworld-stt` / `deepinfra-whisper`）、`X-Kolkata-Speech-Language`；Inworld 另有 `X-Kolkata-Speech-Preview:1`、`X-Kolkata-Speech-Protocol:2`、`X-Kolkata-Speech-Mode: hands-free|push-to-talk` | 云端语音识别（STT）：`ConnectBackendSpeechAsync`（`ws(s)://kolkata-ai.../v1/speech/dialogue`） | `KolkataPlayerVoice.CheckBackendSpeechAsync` → `BackendSpeechTurn` |

> 其它 AI 相关客户端行为：`AIConversation` 把 `systemPrompt` 发到 `/v1/chat/completions`；`NetworkedCall` 对
> AI 请求做权限校验（`body["gameplay_player"]` 必须等于 `Networktalker.netId`、`PromptOwnershipRevision` 一致等）。

### 2.4 未使用 / 非后端

| 项 | 说明 |
|---|---|
| `Kolkata.API.Wip.KolkataBackendRoutes`（`/heartbeat`、`/v1/lobbies/ai/completions`、`/v1/account/credits`）+ `SteamAuthRequest` / `LobbyHeartbeatRequest` / `LobbyAiCompletionRequest` / `PlayerCreditStatusResponse` / `KolkataBackendResponseParser` | 定义在 `Assembly-CSharp.dll` 里，但全程序集**没有任何引用**（只有同 namespace 文件互相引用）→ 旧版/废弃协议，终版没走这套。 |
| 遥测 | `KolkataApi.TryGetAnalyticsCredentials(...)` 直接 `return false`；`AnalyticsCollector` 只写本地 `%LocalLow%\Jatater Worldwide\Scam With Your Friends\gameplay-analytics\*.json`，不上传。 |
| 社区 Caller / 默认 Caller | `CommunityCallerService` 走 Steam Workshop（`SteamWorkshopCallerProvider`，`ISteamUGC`），不走 kolkata HTTP。 |
| Feedback | 只在玩家主动提交反馈时 `POST https://kolkata-feedback.jataterworldwide.com/api/v1/...` + R2 预签名上传。 |
| Edgegap | `Mirror.Transports.dll` 里有 `EdgegapKcpTransport` / `EdgegapLobbyKcpTransport` / `Edgegap.LobbyApi`，但游戏脚本里**没有任何引用**（搜索 `Edgegap` 无命中）。 |
| WebRTC | 只用于大厅内 TV 屏/回放推流（`BreakroomTvStream`、`ReviewReplayStream`、`KolkataWebRtcPlayer`），ICE 用公共 Google STUN（`stun.l.google.com:19302` 等）+ 占位 TURN（`turn:example.com:3478`），信令走 Mirror RPC（`CmdRelayIce` 等），不依赖官方后端。 |

### 2.5 Token 与本地存储

- 登录成功存两个 JWT（`StoreEdgeToken`，`MetaSave.Local` 落盘 `%LocalLow%\...\MetaSave`）：
  - key `<scope>.Session`（session JWT，`EdgeSessionLifetimeSeconds = 43200`，12 h；提前 1200 s 刷新）
  - key `<scope>.AI`（ai JWT，`EdgeAiLifetimeSeconds = 600`，10 min；提前 60 s 刷新）
- `scope` 格式（`CurrentEdgeScope`）：`"Kolkata.Edge." + "https://kolkata-auth.jataterworldwide.com" + "." + appid + "." + Application.version + "." + steamid`。
- 客户端会解码并校验 JWT payload（`ReadEdgeTokenExpiry`）：`iss == "kolkata-auth"`、`aud == "kolkata-session"|"kolkata-ai"`、
  `kind == "session"|"ai"`、`appid == "4954910"`、`steamid`、`sub == steamid`、`iat/exp` 且寿命 ≤ 43200/600。
  **所以「伪造一个假 token 糊弄过去」不可行**——字段必须自洽（但也只是本地校验，无签名校验）。
- `EdgeIssuer` = `"kolkata-auth"`（`GetAuthTicketForWebApi("kolkata-auth")`，日志里的 `identity=kolkata-auth`）。

---

## 3. 登录状态机（`KolkataApi`）

### 3.1 状态枚举（`ScriptsAssDef.dll: BackendAuthenticationStatus`）

`WaitingForSteam=0, SigningIn=1, SignedIn=2, Retrying=3, Banned=4, NotOwned=5`；`BackendMembershipRole`: `Unknown=0, Normal=1, Vip=2, Unlimited=3`。

`BackendAuthStatus` 的优先级（`KolkataApi.get_BackendAuthStatus`）：
`AiBanned → Banned(4)`；`edgeOwnershipMissing && !BackendAuthenticated → NotOwned(5)`；
`edgeAuthStatus==SignedIn && !BackendAuthenticated → Retrying(3)`；否则返回 `edgeAuthStatus`。
`BackendAuthenticated` = `edgeSessionValidated && edgeServerElapsed.IsRunning && !AiBanned && BackendUtcNowSeconds < edgeSessionExpires`。

`CanStartGame` = `SteamManager.Initialized && SteamUser.BLoggedOn() && BackendAuthenticated && edgeScope == CurrentEdgeScope && edgeAuthStatus == SignedIn`。

### 3.2 启动登录主循环（`MaintainEdgeSessionAsync` → `EnsureEdgeSessionAsync`）

1. 等 `SteamManager.Initialized`；`EnsureEdgeSessionAsync` 拿 `edgeAuthGate`。
2. 若本地有未过期 session（`exp > now+1200` 且 `BackendAuthenticated`）：`LoadEdgeStatusAsync`（`/auth/status`）→ `Characters.RetryPending()` → `SignedIn`。
3. 否则发起登录（日志 `[KolkataApi] Sign-in started: request=… host=kolkata-auth… identity=kolkata-auth … appId=4954910 signedIn=True ownsApp=… familySharing=…`）：
   - `SteamUser.GetAuthTicketForWebApi("kolkata-auth")`（回调 `GetTicketForWebApiResponse_t`，20 s 超时；日志 `Steam web auth callback: … ticketBytes=234 validData=True`）→ 转 hex；
   - `POST /auth {ticket, appid, steamid}`（30 s 超时）；
   - `AcceptEdgeSessionAsync`：`POST /auth/status {}` + `Date` 头 → `StoreEdgeToken`（校验 JWT claims）→ `ApplyEdgeStatus` → `edgeSessionValidated=true, edgeAuthStatus=SignedIn` → 日志
     `[KolkataApi] Sign-in completed: request=… elapsedMs=4037 sessionRemainingSeconds=43199 role=Normal.`；
   - 日志 `[KolkataApi] Token validated: kind=session remainingSeconds=43199 serverTimeKnown=True.`。
4. 失败：`MaintainEdgeSessionAsync` 捕获后 `edgeAuthStatus = BackendAuthenticated ? SignedIn : Retrying`，日志
   `Backend sign-in failed; retrying in N seconds (HTTP <code>, <Exception>)`；重试间隔：默认 15 s；
   `AiBanned || HTTP 429` → 60 s；`HTTP==0 && CanSelectBackendRoute` → 2 s。一直循环。
5. 失败分支里 `CanRecoverSteamTicketFailure(phase, err)`：`phase=="steam_ticket"` 或 `phase=="backend_auth" && 401 && code=="STEAM_REJECTED"` →
   `browserRecoveryAvailable=true`，并在未登录时 `CheckEdgeOwnershipAfterTicketFailureAsync` → `POST /auth/ownership {steamid, appid}`。
6. `ObserveEdgeSignInFailure(403, "STEAM_NOT_OWNED")` → `edgeOwnershipMissing = true`。
   `ApplyEdgeOwnershipReply`：响应 `ownsapp==false` → `edgeOwnershipMissing = true`。
7. `ForceReauth()`（ContextMenu）：清 `edgeSessionValidated/edgeSessionExpires`、删 `<scope>.Session`、置 Retrying、重启登录。

日志字段中 `STEAM_REJECTED`（401，真 Steam 票据失败/伪造票据）与 `STEAM_NOT_OWNED`（403/ownership ownsapp=false）是两种失败；
日志 `Auth HTTP rejected: … http=401 code=STEAM_REJECTED`、`Sign-in failure: … phase=backend_auth exception=KolkataAiServiceException`。

### 3.3 防盗版红屏/警报链路

- `KolkataApi.ShowPiracyMarkers` = `ShouldShowPiracyWarning((int)BackendAuthStatus == 5, SteamManager.Initialized && SteamUser.BLoggedOn())` = `ownershipRejected & steamOnline`。
- `IPiracyWarningStatus.PiracyWarningActive` → `ShowPiracyMarkers`（`BackendAuthenticationStatusSource.PiracyWarningActive` 再转发给 UI）。
- `KolkataApi.Update()`：`ShowPiracyMarkers` 为真时 `Resources.Load<AudioClip>("PiracyAlarm")` 循环播放（`GameAudioRouting.Route(..., Category 1)`）。
- `KolkataApi.OnGUI()`：`Event.current.type == Repaint && ShowPiracyMarkers` → 绿色闪烁方块、16 条下载进度条、`STEAM_NOT_OWNED`、
  `LanguageManager.GetMenuText("Steam Piracy Detected")`（中文「检测到 Steam 盗版」）、`k_EAuthSessionResponseNoLicenseOrExpired (2)`。
- `MainMenuToolkitController.ApplyPiracyVisibility(PiracyWarningActive)`、`MainMenuLogoGameObjectAnimator`、`SettingsUi`、`MetaCursorNetDebug` 等都用
  `BackendAuthenticationStatusSource.PiracyWarningActive` 做 UI 屏蔽/跳过。**所有这些都只读 `ShowPiracyMarkers`**。
- 实测（前一次记录，`docs/universal-rollout.md` §5.2）：gbe_fork 假票据 → `/auth` 401 `STEAM_REJECTED` → `/auth/ownership` 200（`ownsapp=false`）→
  `BackendAuthStatus=NotOwned(5)` → 红屏 + 警报，无按钮可跳过。

### 3.4 门禁调用点（全量）

`BackendAuthenticationStatusSource.RequireGameSignIn()`（`ScriptsAssDef.dll`）：
```csharp
public static bool RequireGameSignIn() {
    if (CanStartGame) return true;         // CanStartGame => Current?.CanStartGame ?? false
    EntryBlocked?.Invoke();                // MainMenuToolkitController.ShowSignInRequired 弹提示
    return false;
}
```
调用点（`Get-ChildItem … Select-String RequireGameSignIn` 全量）：

- `MainMenuUI.CreateGameWithSavedModeAndLevel` / `CreateCallerGame` / `JoinGame`（主菜单三个入口）
- `MainMenuToolkitController.OnPrimaryAction`（Play 按钮）
- `NetworkingInitializer.CoPoll`（Host/Client 动作各查一次）、`TryEnqueueNetworkTransition`（`EnqueueHost`/`EnqueueClient` 前，第 356、379 行）
- `SteamJoinFriendsThroughOverlay`（好友邀请/大厅码加入，第 206、290 行）
- 显示层：`MainMenuConnectionStatus.Refresh` 用 `recovery.CanStartGame` 设置 `play-button` 的 `SetEnabled(...)`，`MainMenuToolkitController` 第 1140/1153/1158/1164 行。

没有其它门禁点（`BackendAuthenticated` 只在 `KolkataApi` 内部用；`MembershipRole`/`HasDiscordVip` 只影响 DeluxeEdition/皮肤展示）。

---

## 4. 登录成功之后仍依赖后端的地方（全量调用点/后果）

| 功能 | 调用入口 | 走的端点 | 缺后端时的后果 |
|---|---|---|---|
| **AI Caller 对话（核心玩法）** | `AIConversation.SendMessageAsync` / `FreezePromptAsync` → `KolkataApi.CompleteOpenRouterAsync` → `NetworkedCall.CompleteEdgeForCallerAsync` → `CompleteEdgeLocalAsync`（Host 本地 / 客户端 `RunEdgeClientRequestAsync` 回传） | `/auth/ai-token` → `/v1/limits` → `/v1/prompts?ai_category=dialogue…` → `/v1/chat/completions` | 抛 `KolkataAiServiceException`；`VictimCall` 捕获后 `GetFallbackLine()`（`CallerAiResponseContract.BuildFallback`），结果标 `UsedApplicationFallback`，日志 `[VictimCall] Caller AI pipeline failed: …`、`[VictimCall] Caller AI used a deterministic fallback: '…'`。**游戏继续**（信任值/话术推进走固定台词）；完成度/评测性质下降 |
| 客户信息（`customer_info`） | `VictimCall.ServerGenerateCustomerInfo` → `GenerateCustomerInfoAsync` → `AIConversation` | 同上（`/v1/chat/completions`，`ai_category=customer_info`） | 抛异常 → 该面板/信息缺失（不挡对局） |
| Boss 评价 / 嘲讽（`boss_review` / `boss_taunt`） | `Kolkata.UI.ReviewBossAiClient` / `AIConversation` | 同上 | 失败 → 本地 fallback/跳过 |
| 云端语音识别（可选） | `KolkataPlayerVoice.CheckBackendSpeechAsync` → `HasBackendSpeechAsync`（看 `/v1/limits` 的 `inworldSttSpeech`）→ `BackendSpeechTurn` → `ConnectBackendSpeechAsync` | `WS /v1/speech/dialogue` | 日志 `[CloudSpeech] stage=… code=…`；回退本地 Whisper / Vosk（`[SpeechModel]`、`[SpeechCompatibility] … requesting cloud recognition` 只是尝试）与本地 `PocketTTS`/QwenTTS |
| 语音预览（Caller 声音试听） | `Kolkata.UI.CallerVoicePreview` / `Characters` | 本地/Workshop；云端语音可选 | 不影响对局 |
| 公告 | `MaintainAnnouncementsAsync` → `GET /v1/announcements` | 无鉴权 | 拿不到 → 只重试/无公告 |
| Discord VIP / Deluxe | `RefreshDiscordVipStatus` → `/auth/discord-vip` → `DeluxeEditionState.RefreshEntitlement`（`MembershipRole==Unlimited || HasDiscordVip`） | `/auth/discord-vip` | 默认 `not_linked`，无 VIP 内容 |
| AI 额度显示 | `RefreshAiCreditStatus` → `/auth/status` | `/auth/status` | 不显示/0 |
| 官方后端判定 | `OfficialEdgeLobbyId()`：`SteamManager.Initialized && NetworkClient.isConnected && ScammerGameManager.Instance && OfficialAiBackend && !(Server && (!listen || DirectSelected))`；`RequireEdgeLobby()` 不满足就抛 `AI access requires an active official-backend lobby.` | — | 没大厅/没官方 AI 开关时连 AI token 都申请不了（`RefreshEdgeAiTokenAsync` 直接抛） |
| 社区 Caller | `CommunityCallerService`（`CallSwitchboard` 等） | **Steam Workshop（UGC）**，不是 kolkata | 无影响（看 Steam 是否可用） |
| 遥测/Feedback | `AnalyticsCollector` / `FeedbackUi` | 遥测已关（`TryGetAnalyticsCredentials` 返回 false）；Feedback 仅手动提交时 | 无影响 |

结论：**登录成功之后，唯一「实质性」依赖官方后端的是 AI 文本（+可选云端 STT）**；联机/建房/开局/存档/Steam 大厅与后端无关。
`HostAiSettings` 里的 BYOK 直连（OpenRouter/Celeris）在正式版被 `OpenRouterByokEnabled => false` 关掉，`TrySetBackend(1)` 也会拒；
只有 `Backend=0`（Official Backend）或 `Backend=3`（Official Backend (DeepSeek)，`official_route=deepseek`）可用。

---

## 5. 联机到底靠什么（和官方后端的关系）

1. **建房**：`MainMenuUI.TryHostGame` → `NetworkingInitializer.EnqueueHost("localhost", port, level, callerManager)` → `NetworkManager.StartHost()`（Mirror）
   → `SteamCreateLobbyForServer.Update()` 在 `NetworkServer.active && listen` 时 `SteamMatchmaking.CreateLobby(type, size)`；
   把 `name/version/key/scene/gamemode/runmode/workday_mode/day/country/flag/player_count/version_match_*` 写进大厅数据。
   `key` = 随机 `Guid`（`metaFizzySteamworks.LobbyKeyGuid`）。**不向官方后端建大厅、不领凭证**。
2. **加入**：`MainMenuUI.JoinGame(code)` → `TryParseLobbyCode`：`ulong` 大厅 ID 或 `steam://joinlobby/<appid>/<lobbyid>` →
   `SteamJoinFriendsThroughOverlay.TryJoinLobby` → `SteamMatchmaking.JoinLobby` → 读 `key`（lobby data）→ `JoinGame(ownerSteamId, lobbyKeyGuid)`
   → `NetworkingInitializer.EnqueueClient(address=owner SteamId, lobbyKeyGuid, port)` → `NetworkManager.StartClient()`。
   Steam 好友邀请/好友列表也是 `OnGameLobbyJoinRequested` 走同一路。**没有服务端房间码/对局票据**。
3. **传输**：`NetworkingInitializer.Start()` 在非 Editor 下实例化 `steamPrefab`（`MetaFizzySteamworks`，`Transport.active`）。
   - Client：`SteamNetworkingSockets.ConnectP2P(hostSteamId, 0, connectionOptions)`（`MetaFizzySteamworks+Client.Connect`）。
   - Server：`SteamNetworkingSockets.CreateListenSocketP2P(0, …)`，`AcceptConnection`；`IsWhitelisted`、`CheckLobbyAdmission`（要求在大厅里）等校验；收发 `SendMessageToConnection` / `ReceiveMessagesOnConnection`。
   - 走 Steam 的 P2P（能打洞走直连，失败可走 Steam 中继；中继是 Steam 网络的一部分，不需要 jatater 后端）。
4. **Edgegap KCP**：`Mirror.Transports.dll` 里有但**没在游戏脚本里引用**（可能是预制体/资源里可选，静态未见启用）。
5. **WebRTC**：仅大厅内 TV/回放；Google STUN + 占位 TURN，信令走 Mirror RPC（`CmdRelayIce`/`TargetReceiveIce`）。
6. **官方后端在大厅/对局中唯一的角色**：`/auth/ai-token` 需要 `lobby_id`（把 Steam 大厅 ID 报给官方做 AI 计费/权限），
   以及游戏内 AI 请求的 `lobby_session_id`（仅 `DeveloperSpectatorNetworkManager.AiLobbySessionId`，开发观战用）。拿不到就 AI 失败 → fallback。

---

## 6. 「patch 成登录成功」能做什么、不能做什么

| 场景 | 期望结果 |
|---|---|
| 只 patch 门禁（`CanStartGame`→true）与红屏（`ShowPiracyMarkers`/`ShouldShowPiracyWarning`→false） | 红屏/警报消失；主菜单出现、条款弹窗可接受、「开始游戏/来电管理器/设置/退出」可用；Play 进入多人菜单可 Host/Join |
| 单机 Host 开局（Campaign） | `NetworkingInitializer` 通过门禁 → `StartHost` → 场景加载 → 开局。**能玩流程**；`SteamCreateLobbyForServer` 仍会创建 Steam 大厅（gbe 下能不能建大厅未验证） |
| 多人（第二台机 Join by code / Steam 好友邀请） | 依赖 Steam 大厅 + `MetaFizzySteamworks` P2P；**不依赖官方后端**。gbe_fork 下 `SteamMatchmaking`/`SteamNetworkingSockets` 的可用性**未验证** |
| AI Caller 对话 | **失败 → 固定 fallback 台词**（`[VictimCall] Caller AI pipeline failed`）；流程能推进但无 AI 智能；每回合还要等 `/auth` 失败（若离线/401 快则快；网络超时可能慢——未测） |
| 云端语音 | 不可用 → 本地 Whisper/Vosk+PocketTTS（本地模型资源存在） |
| Discord VIP / 公告 / 额度 / 社区默认 Caller | 不可用（社区 Caller 走 Steam Workshop，不受影响） |
| 登录成功后的「真 AI」 | **不可能免费拿到**：`/auth` 必须真 Steam web auth ticket 过 Valve 校验；`/auth/ai-token` 需 session + 官方后端签发 ai JWT；JWT claims 客户端还校验。客户端伪造 token 只能骗过本地校验，服务端仍 401 |

对 SteamLAN 的结论：**「有机会做成 LAN」，但只能做成「能联机/能开局、AI 哑火」的降级版**；
同时要验证 gbe_fork 对 Steam 大厅 + `SteamNetworkingSockets` 的模拟程度（这是能否真正 LAN 的关键）。

---

## 7. B1：客户端绕过登录门禁补丁（静态已完成，未做运行时验证）

### 7.1 改法（4 个方法体，都在 `Assembly-CSharp.dll` / `KolkataApi`）

| 方法 | 原行为 | 改后 IL | 反编译结果 |
|---|---|---|---|
| `get_CanStartGame()` | 查 `SteamManager.Initialized && SteamUser.BLoggedOn() && BackendAuthenticated && edgeScope==CurrentEdgeScope && edgeAuthStatus==SignedIn` | `ldc.i4.1; ret` | `public bool CanStartGame => true;` |
| `get_ShowPiracyMarkers()` | `ShouldShowPiracyWarning(BackendAuthStatus==5, Steam在线)` | `ldc.i4.0; ret` | `internal bool ShowPiracyMarkers => false;` |
| `get_BackendAuthStatus()` | 按 `AiBanned`/`edgeOwnershipMissing`/`BackendAuthenticated` 综合返回 | `ldc.i4.2; ret` | `public BackendAuthenticationStatus BackendAuthStatus => BackendAuthenticationStatus.SignedIn;` |
| `ShouldShowPiracyWarning(bool,bool)` | `ownershipRejected & steamOnline` | `ldc.i4.0; ret` | `return false;` |

为什么这样选：

- `CanStartGame` 是 `BackendAuthenticationStatusSource.RequireGameSignIn()` 唯一读取的属性 → 一处改掉所有入口（主菜单/联机/邀请）。
- `ShowPiracyMarkers` 是红屏（`OnGUI`）、`PiracyAlarm`（`Update`）与所有 `PiracyWarningActive` UI 的总闸。
- `BackendAuthStatus => SignedIn` 让 `MainMenuConnectionStatus` 不再显示"未登录/不拥有"警告条（Play 按钮的 enabled 由 `CanStartGame` 控制，已为 true）。
- **不改** `BackendAuthenticated` / `edgeSession*`（保持 false/空），避免游戏以为有真 token 去发一堆 AI 请求；后台登录循环照旧（每 15 s 一次 `/auth` → 401 → `/auth/ownership`，只写日志，不影响界面）。
  也**没动** `ScriptsAssDef.dll`、`steam_api64.dll`、资源、配置。
- 备选方案（未采用）：伪造 `/auth` 响应（需要造包含全部 claims 的 JWT，且 `/auth/status`、`/auth/ai-token` 仍要过服务端）或直接改 `BackendAuthenticationStatusSource`（在 `ScriptsAssDef.dll`，还需另改红屏）；改 4 个 getter 更小、更可回滚。

### 7.2 产物（`D:\SteamLANTest\scam_b1\`）

- `Assembly-CSharp.patched.dll`（3,366,400 B，sha256 `3FD4EF033F167140AFC0058D5EAA524D4F8AD5F92A98E26EAFD457E2CAAA2B83`）
- `Assembly-CSharp.original.dll`（3,366,400 B，sha256 `42C109935616A1A016DDC5414FA239A16C12C0B6E7414BDCA9087EF19E847901`）
- `patcher/`（Mono.Cecil 0.11.6 源码：`dump` / `patch` / `verify` / `diff` 四个子命令）
- `apply.ps1` / `revert.ps1`（默认目标 `F:\SteamLANTest\scam_test`；拒绝作用于正版目录；先删后拷避免写穿 hardlink；带回 hash 校验）
- `KolkataApi.patched.decompiled.cs`（ilspycmd 反编译核对用）、`static-verify.txt`（验证日志）、`README.md`

### 7.3 静态验证（命令 + 退出码，详见 `D:\SteamLANTest\scam_b1\static-verify.txt`）

- `patcher.exe verify Assembly-CSharp.patched.dll` → rc=0：4 个方法均为 `ldc.i4.X; ret`，`VERIFY OK`。
- `patcher.exe diff original patched` → rc=0：`TOTAL methods orig=13673 patched=13673 changed=4 same=13669`
  （改的正好是 `KolkataApi::get_ShowPiracyMarkers`、`ShouldShowPiracyWarning`、`get_BackendAuthStatus`、`get_CanStartGame`）。
- `ilspycmd -t KolkataApi` 反编译补丁版 → rc=0，4 个方法分别显示为 `=> false` / `=> SignedIn` / `=> true` / `return false;`；
  程序集名/版本/公钥令牌（无强名称）与原版一致。
- 正版目录 `F:\SteamLibrary\steamapps\common\Scam With Your Friends\…\Managed\Assembly-CSharp.dll` hash 仍为 `42C10993…7901`（未动）。
- 测试副本 `F:\SteamLANTest\scam_test\`（重建：1334 文件 6.53 GB，172 个 ≥1 MiB 的非 Managed 文件 hardlink、其余独立拷贝；
  `Managed\Assembly-CSharp.dll` 为独立文件=补丁版）：`patcher.exe diff retail testcopy` → rc=0（同样 4 个方法差异）；
  `apply.ps1` → 补丁 hash；`revert.ps1` → 原版 hash（来回实测通过）。
- 未验证：**运行时**（没启动游戏——主人还在用电脑，且要求桌面/运行时测试先缓）。

### 7.4 待做的运行时验证（等主人允许后再做）

1. 在 `F:\SteamLANTest\scam_test` 装入 gbe_fork 离线基座（管理器 `--try --dir "F:\SteamLANTest\scam_test" --method recommended` 或手动 `steam-base-v1`；不动正版目录）。
2. 启动 `scam_test\Scam With Your Friends.exe`：确认**不再红屏/响警报**、能到主菜单、Play/联机菜单可用；`Player.log` 里应仍有 `/auth` 401 `STEAM_REJECTED` 与 15 s 重试（预期）。
3. 单机：开始游戏 → 建房 → 进场景 → 打电话；看日志 `[VictimCall] Caller AI pipeline failed` / `deterministic fallback`，确认流程可推进、不卡死（留意 AI 请求是否等到超时）。
4. 联机：同机双开或两台机 Host + Join by code（大厅码 = Steam lobby id）；看 `[MetaterSteam] Lobby creation requested/ready`、`Incoming Steam P2P connection / Accepted`、
   `[MetaterSteam] Preparing Mirror client …` 是否成功（分别看真 Steam 与 gbe 伪 Steam）。
5. 记录异常点（若某处假设 `BackendAuthenticated == true`），必要时补第 2 个补丁点。
6. 测完 `revert.ps1` 还原，确认 hash 回 `42C10993…7901`。

---

## 8. 未验证 / 风险 / 备注

- 未启动游戏，所有运行时结论基于静态 IL + 之前两次 `Player.log`/实测（`docs/universal-rollout.md` §5）。
- `gbe_fork` 是否模拟 `SteamMatchmaking.CreateLobby/JoinLobby` 与 `SteamNetworkingSockets` P2P（以及无 Valve 中继时能否直连）**未验证**——决定「能不能 LAN」。
- AI 请求在后端不可达时的等待时间：`/auth` 超时 30 s、AI 请求也有超时；离线（DNS 失败）应该快失败，但断网/被墙时可能一次请求等较久才 fallback，需运行时观察。
- `HostAiSettings` 的 `OpenRouterByokEnabled=false` 是常量（若以后版本打开，BYOK 可绕开官方 AI，但当前版本没有）。
- `Kolkata.API.Wip` 旧路由、`Edgegap`、`SimpleWebTransport` 当前都没启用/没引用；后续版本可能变化。
- B1 补丁只针对 `0.1.106-swyf`（Steam 更新后 DLL hash 变化需重打）。
