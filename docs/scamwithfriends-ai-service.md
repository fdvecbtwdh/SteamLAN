# Scam With Your Friends — LLM AI 服务实现与「接 OpenAI 兼容协议」方案

> 2027-01-02。**只读调研**（未启动游戏、未改任何游戏文件、未弹窗）。样本：`F:\SteamLibrary\steamapps\common\Scam With Your Friends`，
> 版本 `0.1.106-swyf`（Unity 6000.3.26f1，Mono）。
> 相关：`docs/scamwithfriends-kolkataapi.md`（KolkataApi 全部端点 / 登录门禁 / B1 补丁）。
> 反编译产物在临时目录 `C:\Users\gusiy\AppData\Local\Temp\opencode\scam_ai\`（`cs\` = Assembly-CSharp 728 个 .cs；`def\` = ScriptsAssDef），**未进仓库**。

---

## 0. 结论（先看这里）

1. **官方 `/v1/chat/completions` 只是「像」OpenAI，并不是 OpenAI 兼容协议**：
   请求里**没有 `model`**，系统提示词在服务端（按 `prompt_version` 取），客户端只发 `ai_category` + `prompt_appendix` + `messages` + 自定义字段；
   响应倒是标准的 `choices[0].message.content` / `usage` / `finish_reason`。
2. **但游戏里已经有一条完整的「直连 OpenAI 兼容协议」代码路径**：`KolkataApi.CompleteOpenRouterAsync`
   → `PrepareDirectOpenRouterBody` → `SendDirectOpenRouterAsync`（`Authorization: Bearer <key>`，标准 `messages`、
   `response_format`、解析 `choices[0].message.content`）。它同时支持 **OpenRouter**（`https://openrouter.ai/api/v1/chat/completions`）
   和 **Celeris**（`https://inference.celeris.ai/celeris-1/v1/chat/completions`），**只是在当前版本被一个常量关掉**：
   `HostAiSettings.OpenRouterByokEnabled => false`（`ScriptsAssDef.dll`，IL 就是 `ldc.i4.0; ret`）。
   游戏自己的 UI 文案也写了原因：`"Sadly, Steam does not allow bring-your-own-key AI integration. This feature has been removed."`
   （`PauseMenuToolkitController.CreateBackendMenu`）——**功能被刻意下架，代码并没删**。
3. **提示词不需要再从服务器偷**：本地 `StreamingAssets\kolkata-json\` 里已经有全套 prompt（`core-prompts/system-prompt.json` 8.4 KB、
   `dialogue-support.json`、`call-mode-prompts.json`、`game-event-prompts.json`、`core-prompts/{customer-info,boss-review,boss-taunt}-prompt.json` 及对应 schema）。
   直连路径（`Backend == 1`）会自动跳过 `/v1/prompts` 和 `/v1/limits`，直接用本地 prompt，**不需要 `kolkata-auth` 的 session/ai token**。
4. **最省事的接入路线**：
   - 第一步（PoC，1 个方法补丁）：把 `HostAiSettings.get_OpenRouterByokEnabled` 的 `ldc.i4.0` 改成 `ldc.i4.1` → 游戏设置里
     「Host Settings → AI backend」出现可用的 **OpenRouter** 选项，填 OpenRouter key + 选模型即可跑通整条直连链路。
   - 目标（用户可自接 URL/Key，**推荐方案 B2**）：同样的 BYOK 开关 + 把 `CompleteOpenRouterAsync` 里的 endpoint 字面量改成
     本地 OpenAI 兼容网关（如 `http://127.0.0.1:18495/v1/chat/completions`，由 SteamLAN 管理器常驻），
     网关把游戏发来的 OpenRouter 风格 body 清成干净 OpenAI body 转发到用户配置的 Base URL/Key，并伪造 OpenRouter 形状的
     `/v1/models` 让游戏原生模型下拉可用。URL/Key 全在管理器里，可热改、不用重打 DLL。
   - 不想加常驻进程就选 **B1**（Cecil 直接把 endpoint 改写成用户 URL + 管理器预置 MetaSave 的 key/model），但需要额外去掉
     `provider` / `session_id` 两个非标准字段，否则严格 OpenAI 接口（如 api.openai.com）会 400。
5. **语音和 LLM 是分开的**：`wss …/v1/speech/dialogue` 只是云端 **STT**（Inworld / DeepInfra Whisper），TTS 一直是本地
   （PocketTTS / QwenTts / MossTtsNano）。切直连后 `NetworkbackendSpeechAllowed=false`，自动退回本地识别（Whisper/Moonshine），
   不需要为本次改动碰语音。
6. **降级链路已经存在且不卡流程**：任何 LLM 失败（含直连失败）都会落确定性 fallback 台词（`CallerDialogueLanguage.FallbackDialogue`），
   客户信息报错「Try again」，Boss 评价用兜底 deck，Boss 嘲讽跳过。
7. **两个需要注意的「当前版本坑」**：
   - `GameplayPromptStore.Sources` 里 dialogue 的 schema 文件名是 `core-prompts/system-prompt.schema.json`，但安装目录里实际文件叫
     `official-system-prompt.schema.json`（内容就是 `gameplay_caller_turn` 严格 schema）。结果 `GameplayPrompts.ResponseFormat(Dialogue)`
     返回 `null` → 直连对话请求里**没有 `response_format`**（验证器仍会校验 JSON 并重试）。补一份 `system-prompt.schema.json` 即可恢复 structured outputs
     （`byok` 组件已顺手补上，见 §7.2）。
   - 直连路径 `SendDirectOpenRouterAsync` 会把**完整请求/响应**按 6000 字符分块写进 `Player.log`（`[KolkataOpenRouter] route=OpenRouter-byok …`），
     日志会非常大（key 本身不打，但对话内容会打）。

---

## 1. 证据与复现（命令 + 退出码）

| 动作 | 命令 | 结果 |
|---|---|---|
| 整包反编译（两个程序集） | `ilspycmd -o "C:\Users\gusiy\AppData\Local\Temp\opencode\scam_ai\cs" -p "F:\…\Managed\Assembly-CSharp.dll"`；`ilspycmd -o "…\scam_ai\def" -p "F:\…\Managed\ScriptsAssDef.dll"` | rc=0；`cs\` 728 个 .cs，`def\` 755 个 .cs |
| 查 `HostAiSettings.OpenRouterByokEnabled` 的 IL（Mono.Cecil 0.11.6 只读） | PowerShell `Add-Type` 加载 `Mono.Cecil.dll`，读 `ScriptsAssDef.dll` 的 `HostAiSettings::get_OpenRouterByokEnabled` | `IL_0000: ldc.i4.0 | IL_0001: ret`（确认是编译期常量，改 1 个字节的 IL 即可） |
| 查旧 `KolkataApi.patched.decompiled.cs` | `Select-String … 'OpenRouterByokEnabled\|chat/completions\|/v1/prompts'` | 与本次新反编译一致（`D:\SteamLANTest\scam_b1\KolkataApi.patched.decompiled.cs`） |
| 静态确认本地 prompt 存在 | `Get-ChildItem "F:\…\StreamingAssets\kolkata-json" -Recurse` | `core-prompts\system-prompt.json` 8422 B、`dialogue-support.json` 5650 B、`call-mode-prompts.json`、`game-event-prompts.json`、`core-prompts\official-system-prompt.schema.json` 1812 B、`boss-*-prompt(.schema).json`、`customer-info-prompt(.schema).json`、`model-settings.json` 等 |
| 确认本机 MetaSave 的 AI 相关键 | 读 `C:\Users\gusiy\AppData\LocalLow\Jatater Worldwide\Scam With Your Friends\MetaSave\local.json` | 当前**没有** `HostAI.*` 键（默认 Official Backend）；有 `GameplayModelSettings.<buildGuid>` 字符串 |
| 确认当前 `StreamingAssets\kolkata-json\core-prompts\` 文件清单 | `Get-ChildItem …\core-prompts` | 无 `system-prompt.schema.json`，只有 `official-system-prompt.schema.json`（见 §0.7） |
| 没做的事 | — | 未启动游戏、未改任何游戏文件、未运行补丁、未访问官方后端 |

---

## 2. 结构图 / 调用链

### 2.1 两条路径（由 `HostAiSettings.Backend` 选择）

`HostAiSettings.Backend`（MetaSave 键 `HostAI.Backend`）：`0` = Official Backend（默认）、`1` = OpenRouter（BYOK，**当前被常量禁用**）、`3` = Official Backend (DeepSeek)。
`DirectSelected => OpenRouterSelected => Backend == 1`；`UseDirectOpenRouter => NetworkServer.active && NetworkServer.listen && OpenRouterSelected`。

```text
                          ┌──────────────────────────── 玩法调用点 ────────────────────────────┐
                          │ VictimCall.ServerTryBuildDirectResponseAsync   （Caller 对话）        │
                          │   └ CallerAiPipeline.SendTurnAsync → AIConversation.SendMessageAsync │
                          │ VictimCall.GenerateCustomerInfoAsync          （客户信息）           │
                          │ BossBattleController.GenerateTauntAsync       （Boss 嘲讽）          │
                          │ ReviewWhiteboardController → ReviewBossAiClient（Boss 日评价）       │
                          └───────────────────────────────┬──────────────────────────────────────┘
                                                          │  OpenAIConversationProvider.CreateConversation / AIConversation
                                                          ▼
                                       KolkataApi.CompleteOpenRouterAsync(body, token, background)
                                                          │
                 ┌────────────────────────────────────────┴─────────────────────────────────────────┐
                 │ 直连分支（Backend==1 且 OpenRouterByokEnabled==true）                            │
                 │   PrepareDirectOpenRouterBody / HostCelerisSettings.PrepareBody                  │
                 │   → SendDirectOpenRouterAsync（UnityWebRequest POST，Bearer key，45s 默认）       │
                 │   → https://openrouter.ai/api/v1/chat/completions（或 Celeris）                   │
                 │   → 直接解析 choices[0].message.content（OpenAI 兼容）                             │
                 │   ✗ 不调 /auth/ai-token、/v1/limits、/v1/prompts；✗ 不走 kolkata-auth              │
                 └──────────────────────────────────────────────────────────────────────────────────┘
                 │ 官方分支（Backend==0/3）
                 ▼
        NetworkedCall.CompleteEdgeForCallerAsync(body)
                 │ 校验 call 仍在、gameplay_player / gameplay_owner_revision 匹配
                 ├─ 当前 Networktalker 是本机玩家 → KolkataApi.CompleteEdgeLocalAsync(body)
                 └─ 远端玩家 → TargetEdgeRequest RPC → 客户端 RunEdgeClientRequestAsync
                                 → KolkataApi.CompleteEdgeLocalAsync(body) → CmdEdgeResponse 回传
                 ▼
        KolkataApi.CompleteEdgeLocalAsync(body)
                 1) PrepareEdgeBody：把 system 剥离 → prompt_appendix + 非 system messages
                 2) EdgeAiTokenAsync()：等 /auth/ai-token 的 ai JWT 有效（OfficialEdgeLobbyId()!=0 才轮询）
                 3) EdgeLimitsAsync()：GET /v1/limits（缓存到 token 换为止）
                 4) ValidateOfficialRoute / ValidateEdgeHistoryLimits（客户端预检 + 压缩）
                 5) 每类别节流：dialogue 6.1s、boss_taunt 4.1s、customer_info 15.1s、boss_review 3 次/60s
                 6) EdgePostAsync(ai:true, "/v1/chat/completions", Bearer <ai JWT>, timeout 40s)
                 7) 若 INVALID_TOKEN 重试一次（清 edgeAi 缓存再拉）
```

`AIConversation.FreezePromptAsync`（每条会话第一次请求前执行一次，冻结 prompt 版本）：

- 若 `GameplayRoute == "official"`，或 `GameplayRoute == null && !UseDirectOpenRouter`（Boss 评价 / Boss 嘲讽走这里）→
  调 `KolkataApi.CompleteOpenRouterAsync({resolve_prompt_version:true, ai_category, session_id, response_format, gameplay_route:"official"})`
  → `ResolveEdgePromptAsync` → `GET /v1/prompts?ai_category=<cat>[&boss_review_version=2]`；
  用服务端返回的 `system_prompt + frozenPromptAppendix`、`response_format`、`limits`，并记下 `prompt_version`。
- 否则（直连 / 本地）→ 直接用本地 `SystemPrompt` 与本地 `ResponseFormat`（不访问 `/v1/prompts`、`/v1/limits`）。

> 直连时 `CompleteOpenRouterAsync` 里：
> `if (!(text == "celeris_official_caller_turn") && !(text2 == "official") &&
>  (((text2 == "celeris") | flag) || (HostAiSettings.OpenRouterByokEnabled && (text2 == "openrouter" || HostAiSettings.UseDirectOpenRouter))))`
> 其中 `text2 = gameplay_route`（只对 dialogue / `customer_info_record` 取；Boss 评价/嘲讽为 `null`，靠 `UseDirectOpenRouter` 命中）。

### 2.2 关键类一览

| 程序集 | 类 | 作用 |
|---|---|---|
| ScriptsAssDef | `HostAiSettings`（静态） | 后端选择、OpenRouter key/model/favorites 的存取与校验，`OpenRouterByokEnabled`（≡false） |
| ScriptsAssDef | `HostAiSettingsPanel` / `HostAiTuningPanel` / `HostAiTuning` | 暂停菜单 Host Settings 的 UI/参数（`openrouter-panel` 仅 `OpenRouterSelected` 时显示） |
| ScriptsAssDef | `PauseMenuToolkitController` | `BindAiSettings` / `CreateBackendMenu`：`OpenRouter` 选项被 `AddDisabledItem`（disabled 提示就是那句 Steam BYOK 已移除） |
| ScriptsAssDef | `OpenRouterModel` / `OpenRouterModelCatalog` | 模型描述（Id/Name/SupportedParameters/MaxCompletionTokens…）与 `GET https://openrouter.ai/api/v1/models` 解析 |
| ScriptsAssDef | `HostCelerisSettings` | 另一条直连实验分支（`HostAI.CelerisKey` / `HostAI.CelerisOptions`，模型写死 `celeris-1`） |
| ScriptsAssDef | `ScammerGameManager` | `OfficialAiBackend`（SyncVar）、`SetOfficialAiBackend(!HostAiSettings.DirectSelected)`（`OnStartServer`） |
| Assembly-CSharp | `KolkataApi`（MonoBehaviour） | 全部 HTTP：`/auth*`、`/v1/limits`、`/v1/prompts`、`/v1/chat/completions`、`/v1/speech/dialogue`；直连实现 `CompleteOpenRouterAsync` / `PrepareDirectOpenRouterBody` / `SendDirectOpenRouterAsync` |
| Assembly-CSharp | `NetworkedCall` | 官方请求的 Host↔Client 转发（`CompleteEdgeForCallerAsync` / `ServerRequestEdgeAsync` / `RunEdgeClientRequestAsync`）与 `RecordGameplayResponse` 诊断 |
| Assembly-CSharp | `OpenAIConversationProvider` | `CreateConversation` 建 `AIConversation`；`HasConfiguredBackend => KolkataApi.Instance != null`；默认 model `google/gemini-2.5-flash-lite` |
| Assembly-CSharp | `AIConversation` | 会话状态机：不可变协议、prompt 冻结、历史压缩、请求体构造、响应解析、校验/修复/fallback |
| Assembly-CSharp | `CallerAiPipeline` | Caller 回合封装（15s 预算 `TurnBudgetSeconds=15.0`）、fallback 结果组装 |
| Assembly-CSharp | `CallerDialogueSession` | 路由（`official`/`openrouter`）、`Turn.Options()` 组装 `AIConversationTurnOptions`、JSON 校验、fallback 台词 |
| Assembly-CSharp | `CallerCustomerInfoGeneration` | 客户信息请求体（`customer_info_record`）与响应解析 |
| Assembly-CSharp | `CallerAiResponseContract` / `CallerJsonContract` / `CallerAiContract` | 响应契约、fallback 生成（`BuildFallback`）、严格 JSON 校验 |
| Assembly-CSharp | `GameplayPrompts` / `GameplayPromptStore` / `GameplayPromptDefaults` / `GameplayPromptSession` | 本地 prompt 与 schema 加载、Host→Client 分块同步（8192 B/块） |
| Assembly-CSharp | `VictimCall` / `BossBattleController` / `Kolkata.UI.ReviewBossAiClient` + `ReviewWhiteboardController` | 具体玩法调用点与各自降级 |
| Assembly-CSharp | `KolkataPlayerVoice` / `BackendSpeechTurn` | 云端 STT（WS `/v1/speech/dialogue`）与本地语音边界 |
| Assembly-CSharp | `Kolkata.API.Wip.*`（`LobbyAiCompletionRequest` 等） | 旧版/废弃协议，全程序集无引用（上次文档已确认） |

---

## 3. 逐题回答

### 3.1 AI 客户端结构（问题 1）

- **没有** `KolkataAI` / `KolkataAi` / `AiClient` 类。核心就是 `KolkataApi`（HTTP 客户端）+ `OpenAIConversationProvider` / `AIConversation`（协议与会话）。
- `KolkataApi` 里与 AI 相关的方法：
  - `CompleteOpenRouterAsync`（路由入口，`KolkataApi.cs` 2604 行附近）
  - `PrepareDirectOpenRouterBody`、`SendDirectOpenRouterAsync`、`GetDirectOverloadRetryDelaySeconds`、`CreateDirectOpenRouterFailure`
  - `CompleteEdgeLocalAsync`、`PrepareEdgeBody`、`ValidateEdgeHistoryLimits`、`ResolveEdgePromptAsync`、`EdgePromptPath`
  - `EdgeLimitsAsync` / `FetchEdgeLimitsAsync` / `WarmEdgeLimitsAsync`、`ValidateOfficialRoute`
  - `EdgeAiTokenAsync` / `RefreshEdgeAiTokenAsync` / `MaintainEdgeAiTokenAsync` / `StoreEdgeToken` / `ReadEdgeTokenExpiry`
  - `HasBackendSpeechAsync` / `ConnectBackendSpeechAsync` / `SetSpeechProviderHeaders`
  - `EdgePostAsync` / `EdgePostAttemptAsync`（`/auth/*` 与 AI 共用；AI 走 `ai:true`）
- `CompleteOpenRouterAsync` 的必选前提：
  `if (!NetworkServer.active || !NetworkServer.listen) throw new KolkataAiServiceException("AI requests require the active lobby host.");`
  ——**直连只允许 Host 发**（官方分支则通过 RPC 把请求发给「当前通话玩家」的客户端代发，用玩家自己的 ai token）。
- 调用点（全部走 `OpenAIConversationProvider`）：
  - `VictimCall.ServerTryBuildDirectResponseAsync`（编译器生成的 `<ServerTryBuildDirectResponseAsync>d__161`）→ `CallerAiPipeline`
  - `VictimCall.GenerateCustomerInfoAsync`（`CreateConversation(snapshot.Text("customerInfo.systemPrompt"), null, 1024, 0.6f, -1f, 0, …)`)
  - `BossBattleController.GenerateTauntAsync`（`CreateConversation(TauntPrompt, null, 64, 1f, -1f, 0, "boss-taunt-"+…)`）
  - `Kolkata.UI.ReviewWhiteboardController` → `ReviewBossAiClient.TryBuildBossReviewAsync`（`CreateConversation(overview.evidencePacket.SystemPrompt, model, 2400, 0.88f, 0.95f, 0)`）
- `KolkataApi` 里 ai-token 的处理见 §3.4。

### 3.2 `/v1/chat/completions` 的协议（问题 2）

**官方路径（`KolkataApi.PrepareEdgeBody` + `CompleteEdgeLocalAsync` + `EdgePostAsync`）**

| 项 | 内容（证据） |
|---|---|
| 方法/URL | `POST https://kolkata-ai.jataterworldwide.com/v1/chat/completions`；`timeout=40`，`redirectLimit=0`，响应 >1 MiB 报错 |
| Header | `Content-Type: application/json`、`Authorization: Bearer <ai JWT>`、`X-Client-Version: <Application.version>`、`X-AI-Latency-ID: <guid>`（`EdgePostAttemptAsync`） |
| 请求体（固定 6–9 个键，由 `PrepareEdgeBody` 新建的 JObject 决定） | `ai_category`（`dialogue`/`boss_review`/`boss_taunt`/`customer_info`）；`prompt_appendix`（本地 SystemPrompt 去掉 `BackendPromptLength` 前缀后的后缀——callMode / personality / familyFriendly 等；若服务器 prompt 已冻结则原样带 `source["prompt_appendix"]`）；`messages`（**已去掉 system**，user message 是 JSON 数组字符串、assistant message 是 JSON 字符串）；`session_id`；`lobby_session_id`；`prompt_version`（已冻结时）或 `response_format`（未冻结时，如客户信息）；另外 `CompleteEdgeLocalAsync` 可能加 `official_route: "deepseek"`（`HostAiSettings.OfficialDeepSeekSelected`）、`speech_input`（`limits.speechAnalytics==true` 且本地语音元数据非空）；`CompleteOpenRouterAsync` 可能加 `lobby_session_id`（DeveloperSpectator 的 `AiLobbySessionId`） |
| **没有的字段** | 没有 `model`、没有 `stream`、没有 `temperature`/`max_tokens`（`PrepareEdgeBody` 重建对象，把 `AIConversation` 里的 `model/max_tokens/temperature/top_p` 全部丢弃；模型/参数由服务端按 `prompt_version`/类别决定）。`messages` 的 system prompt 也在服务端 |
| 响应解析 | `choices[0].message.content`（`ExtractProtocolAssistantText`）；`choices[0].finish_reason == "length"` 视为截断；`usage.prompt_tokens`、`usage.prompt_tokens_details.cached_tokens` 或 `usage.prompt_cache_hit_tokens`（`RecordInputUsage`）；语音回合读 `speech_receipt`（必须 `@kolkata-stt:` 开头且 ≤2100 字符）；错误体 `{"error":{"code":"…"}}`（`ReadEdgeReply` / `MetadataDiagnosticErrorCode`） |
| 结论 | **响应格式是 OpenAI 风格；请求协议不是**（无 model、服务端 prompt 拼装、大量自定义字段） |

**直连路径（`PrepareDirectOpenRouterBody` + `SendDirectOpenRouterAsync`，本来就是 OpenAI 兼容）**

- Endpoint：`https://openrouter.ai/api/v1/chat/completions`（Celeris 分支：`https://inference.celeris.ai/celeris-1/v1/chat/completions`）。
- Header：`Content-Type: application/json`、`Authorization: Bearer <HostAiSettings.ApiKey>`。
- 请求体（`CompleteOpenRouterAsync` 先 `DeepClone` 后删掉游戏内部字段：`lobby_session_id`、`ai_category`、`backend_prompt_length`、`prompt_revision`、`gameplay_route`、`gameplay_player`、`gameplay_owner_revision`、`prompt_sources`、`model_settings`、`conversation_protocol`、`prompt_version`、`prompt_appendix`、`conversation_diagnostics`）：
  - `model` = `HostAiSettings.SelectedModel.Id`（`ResolveModel` → `SelectedModel?.Id`）
  - `messages` = 标准 `[{role, content}]`：第一条 `system` = 完整本地 `SystemPrompt`（含 personality/context）；之后的 user/assistant 仍是 JSON 字符串（`AIConversation.BuildRequestMessages` 不可变协议）
  - `session_id`（= 原 `lobby_session_id`，若存在）、`stream: false`
  - `max_tokens`（经 `HostAiTuning.Apply` 恢复自原请求，受 `model.MaxCompletionTokens` 截断）、`temperature`/`top_p` 等**只有在 `HostAI.OpenRouterTuning` 里保存过该模型参数时才会带**（`HostAiTuning.Apply` 会先移除这些键）
  - `response_format`（若有；见 §0.7 的 schema 缺失坑）→ 当模型 `Supports("structured_outputs")==false` 时，改为把 schema 文本拼到 system prompt 末尾并降级成 `{"type":"json_object"}`（若模型支持 `response_format`），否则删掉；`inclusionai/ling-3.0-flash` 对话专用分支硬编码 `provider.only=["novita"]`
  - OpenRouter 专有字段：`provider: {require_parameters: true}`（可能还有 `only/allow_fallbacks`）、`session_id`（严格 OpenAI 端点可能拒收）
- 响应解析：`JsonConvert`（`JObject.Parse`）→ 检查 `jObject["error"] == null` 且 `choices` 非空数组 → 原样返回给 `AIConversation`，后者读 `choices[0].message.content`；大小限制 1 MiB；HTTP 401 会经 `HostAiSettings.RecordKeyResponse` 标记为坏 key；仅对 OpenRouter 特有的 429 `engine_overloaded` 做一次重试（`GetDirectOverloadRetryDelaySeconds`），其余直接抛 `KolkataAiServiceException`。
- 超时：`HostAiTuning.Timeout(model)`（默认 45 s；模型参数里可配 `timeout_seconds`）；`CallerAiPipeline` 外围另有 15 s 截止；`BossBattleController` 12 s；Boss 评价外层 30 s（`m_hostAiTimeoutSeconds`）。

### 3.3 `/v1/prompts`（问题 3）

| 项 | 内容 |
|---|---|
| 请求 | `GET <ai>/v1/prompts?ai_category=<dialogue\|boss_review\|boss_taunt\|customer_info>`，`boss_review` 额外 `&boss_review_version=2`（`EdgePromptPath`）；`Authorization: Bearer <ai JWT>`；`timeout=15`、响应 ≤131072 B（`ResolveEdgePromptAsync`） |
| 响应字段（客户端实际读取） | `prompt_version`（string）、`system_prompt`（string）、`response_format`（JObject，OpenAI `json_schema` 形态）；客户端再把 `limits`（来自 `/v1/limits`）塞进同一个 bundle |
| 用途 | 冻结一条会话的「服务端系统提示词 + 版本号 + 响应 schema + 传输上限」；之后每轮 `/v1/chat/completions` 只带 `prompt_version` + `prompt_appendix`（本地后缀）+ 对话，服务端把 `system_prompt` 拼回去 |
| 本地 fallback prompt | **有且完整**：`StreamingAssets\kolkata-json\`（`core-prompts/system-prompt.json` 8422 B 等，见 §1）；`GameplayPromptStore` 优先读 `%LocalLow%\Jatater Worldwide\Scam With Your Friends\prompts\builds\<buildGuid>\` 的本地覆盖（Host 通过 `GameplayPromptSession` 分块下发给客户端；Host 就是唯一真源） |
| 调用点 | 只有 `AIConversation.FreezePromptAsync`（`resolve_prompt_version:true`） |
| 失败会怎样 | 抛 `KolkataAiServiceException("Unable to resolve the conversation prompt version.")` → 在 `FreezePromptAsync` 里未捕获 → `CallerAiPipeline` 捕获 → 本回合用确定性 fallback；Boss 评价 `ReviewBossAiClient` 返回 null → 「AI error notice」deck；Boss 嘲讽记 warning 并跳过。**不会卡流程，也不会自动退回本地 prompt**（官方路由下） |
| 注意 | 直连模式（`Backend==1`）**不调用** `/v1/prompts`（`AIConversation.FreezePromptAsync` 的条件判断），直接用本地 prompt；本地 `systemPrompt` 长度 = `BackendPromptLength`，官方模式下服务端 `system_prompt` 应该就是同一份基础 prompt，本地只补 `frozenPromptAppendix`（callMode/personality/boundary/familyFriendly 等） |

### 3.4 `/auth/ai-token` 与 token / `/v1/limits`（问题 4）

- **`POST /auth/ai-token`**（在 `kolkata-auth` 主机，`EdgePostAsync(ai:false, …)`）：`Authorization: Bearer <session JWT>`，body `{"lobby_id":"<Steam 大厅 ID 字符串>","cloud_speech":true}`（`RefreshEdgeAiTokenAsync`），响应 `token`（ai JWT，600 s）+ 与 `/auth/status` 相同的状态字段（`StoreEdgeToken` 写 `MetaSave <scope>.AI`，`ApplyEdgeStatus`）。
- 触发条件：`ObserveEdgeLobbyAsync` 每 500 ms 看 `OfficialEdgeLobbyId()`——要求 `SteamManager.Initialized && NetworkClient.isConnected && ScammerGameManager.Instance.OfficialAiBackend && (非 Host 或 (NetworkServer.listen && !HostAiSettings.DirectSelected))`；变化即启动 `MaintainEdgeAiTokenAsync`，每 500 ms 检查 `edgeAiExpires <= now || edgeAiRefreshAt(exp-60) <= now`，到期前 60 s 刷新，失败按 `EdgeRenewalRetrySeconds` 重试；成功后 `WarmEdgeLimitsAsync`。
- token 校验：`ReadEdgeTokenExpiry` 只解码 payload（**无签名校验**），要求 `iss="kolkata-auth"`、`aud="kolkata-ai"`、`kind="ai"`、`appid="4954910"`、`steamid == sub`、`iat/exp` 且 `exp-iat<=600`；`iss` 来自 `GetAuthTicketForWebApi("kolkata-auth")`。过期/无效 → `INVALID_TOKEN` → `CompleteEdgeLocalAsync` 清缓存重拉一次。
- **直连模式下完全不需要它**：`DirectSelected=true` → `OfficialEdgeLobbyId()` 返回 0 → 不轮询 ai-token；`CompleteOpenRouterAsync` 直连分支不读任何 edge 状态；`NetworkbackendSpeechAllowed = !DirectSelected && KolkataApi.Instance != null` 会变 false（语音走本地）。注意 M1 的 `/auth` 会话循环（session JWT，12 h）仍会跑（除非 B1 那种绕过或没有 Steam 时直接失败）。
- **`GET /v1/limits`**（`FetchEdgeLimitsAsync`）：GET + `Authorization: Bearer <ai JWT>`（预热时也可能用 session JWT），`timeout=15`，响应 ≤4096 B，404 时回退一套 legacy 默认值。**必填整数**：`maxBodyBytes`、`maxInputUnits`、`maxMessages`、`messageFramingUnits`、`baseInputUnits`、`providerReserveUnits`；**可选**：`categories.<cat>.{maxInputUnits,maxMessages,providerReserveUnits}`、`officialRoutes`（如 `["deepseek"]`）、`speechAnalytics`、`inworldSttSpeech`、`deepInfraWhisperSpeech`、`access` 等。用途：
  1. 客户端**预检请求大小/条数**（`ValidateEdgeHistoryLimits`：超了就触发 `AIConversation.CompactImmutableLocked` 压缩历史；`prompt_appendix`/systemPrompt/response_format 字节都算 input units）；
  2. 校验 `official_route:"deepseek"` 是否被支持（`ValidateOfficialRoute` → `AI_ROUTE_UNAVAILABLE`）；
  3. 语音开关：`HasBackendSpeechAsync(provider)` 读 `inworldSttSpeech` / `deepInfraWhisperSpeech`；
  4. `speechAnalytics` 决定是否附带 `speech_input`。
- 直连模式不调 `/v1/limits`（`transportLimits` 为 null，只剩 120000 B 的硬编码检查 + 10k token 估算压缩）。

### 3.5 `HostAiSettings` / `OpenRouterByokEnabled`（问题 5，重点）

**是什么**
- `ScriptsAssDef.HostAiSettings`（静态类）：Host 侧 AI 后端设置。
  - `OpenRouterByokEnabled => false`（`ldc.i4.0; ret`）—— 总开关；`Backend` getter、`TrySetBackend`、暂停菜单 `CreateBackendMenu` 三处都查它。
  - `Backend`：`MetaSave.Local.GetInt("HostAI.Backend")`；只接受 `0` / `3` / `1`（`1` 需 `OpenRouterByokEnabled`），否则重置为 0。
  - `ApiKey`：`MetaSave.Local.GetString("HostAI.OpenRouterKey")`（≤512、无空白/控制字符，`HasInvalidKey` 由 `RecordKeyResponse(401)` 驱动）。
  - `SelectedModel`：`HostAI.OpenRouterModel` 里存的 `OpenRouterModel` JSON（`Id/Name/SupportedParameters/MaxCompletionTokens/ReasoningMandatory/ReasoningEfforts/ReasoningSupportsTokenBudget/PriceLabel`）；`FavoriteModels` → `HostAI.OpenRouterFavorites`。
  - `TrySetBackend`：`CanEdit`（`NetworkServer.active`，只有 Host）且 `backend==1` 时要求 `OpenRouterByokEnabled`；同时 `ScammerGameManager.Instance.SetOfficialAiBackend(backend != 1)`。
  - `UseDirectOpenRouter`：`NetworkServer.active && NetworkServer.listen && OpenRouterSelected`；`ResolveModel(configured)` 在此为 true 时返回 `SelectedModel?.Id`。
- `HostAiSettingsPanel`：暂停菜单 Host Settings 的 `openrouter-panel`（`host-ai-backend` 下拉、`openrouter-key` 密码框、搜索/模型列表/收藏、`HostAiTuningPanel`）。`panel.style.display` 仅当 `canEdit && HostAiSettings.OpenRouterSelected`。
- `HostCelerisSettings`：另一条被保留的直连分支（`HostAI.CelerisKey`、`HostAI.CelerisOptions`、`HostAI.CelerisExperiment*`）；`PrepareBody` 构造 `model:"celeris-1"` 的 body（去掉 `cache_control`、`chat_template_kwargs.enable_thinking`、`include_reasoning:false`）；只有 schema 名 `celeris_caller_turn` 或 `gameplay_route=="celeris"` 才走（正式玩法不产生这两种值）。可当「自定义 provider body 变换」的现成模板。

**打开常量就够了吗？**
- 够跑通「直连 OpenRouter」：`get_OpenRouterByokEnabled` 的 IL 只有两条指令（`ldc.i4.0; ret`），改成 `ldc.i4.1; ret` 后：
  - 下拉菜单里 `OpenRouter` 变为可选项（`CreateBackendMenu` 的 `AddDisabledItem` 分支不再命中）；
  - `TrySetBackend(1)` 成功并写 `HostAI.Backend=1`；
  - `ScammerGameManager.SetOfficialAiBackend(false)`（`OnStartServer` 以及切后端时）→ `OfficialAiBackend=false` → 所有客户端都不再轮询 `/auth/ai-token`，`NetworkbackendSpeechAllowed=false`；
  - `CallerDialogueSession(!DirectSelected)` → route `"openrouter"`；`VictimCall.ResetCustomerInfo` → 客户信息 route `"openrouter"`；
  - `FreezePromptAsync` 跳过 `/v1/prompts`；`CompleteOpenRouterAsync` 命中直连分支 → `PrepareDirectOpenRouterBody` → `SendDirectOpenRouterAsync`；
  - key/model 来自游戏内 Host Settings（或直接写 `MetaSave/local.json` 的 `values`：`HostAI.Backend`（int 1）、`HostAI.OpenRouterKey`（string）、`HostAI.OpenRouterModel`（JSON 字符串））。
- **不完整/不满足「自接 URL」的地方**：
  1. URL 写死 `https://openrouter.ai/api/v1/chat/completions`（Celeris 分支写死 `https://inference.celeris.ai/...`），没有 URL 输入框；
  2. 模型下拉固定请求 `https://openrouter.ai/api/v1/models`（`OpenRouterModelCatalog.LoadAsync`），且 `Parse` 要求 `architecture.input_modalities` 含 `text`、`output_modalities` 含 `text` → **换成任意 OpenAI 兼容 `/v1/models`（只有 `{data:[{id}]}`）会解析出 0 个模型**；模型选择只能靠预置 MetaSave 或本地网关伪造 OpenRouter 形状的 `/models`；
  3. `PrepareDirectOpenRouterBody` 会带 OpenRouter 专有字段 `provider:{require_parameters:true}` 和 `session_id` → 严格 OpenAI 端点（如 `api.openai.com`）大概率 400；
  4. 直连路径 `SendDirectOpenRouterAsync` 只识别 OpenRouter 特有 429 重试；`HostAiTuning.Apply` 会把 `temperature`/`top_p` 去掉（除非在 tuning 里配过）；`HostAiTuning.Timeout` 默认 45 s；
  5. `max_tokens` 语义：`AIConversation` 传 `max_tokens`，`Apply` 里按 `model.MaxCompletionTokens` 截断（`MaxCompletionTokens<=0` 不截）。
- 结论：**这条路代码是完整的、不是半成品**（连模型列表、收藏、参数面板、key 失效检测、429 重试、日志都有）；只是被 Steam 政策原因用一个常量关掉，并缺一个「自定义 Base URL」。

### 3.6 语音边界（问题 6）

- **云端 WS `/v1/speech/dialogue` 只做 STT**（`ConnectBackendSpeechAsync`，`Authorization: Bearer <ai JWT>`，头 `X-Client-Version` / `X-Kolkata-Call` / `X-Kolkata-Turn` / `X-Kolkata-Lobby` / `X-Kolkata-Speech-Provider`(`inworld-stt`/`deepinfra-whisper`) / `X-Kolkata-Speech-Language`（Inworld 还有 `X-Kolkata-Speech-Preview:1` / `X-Kolkata-Speech-Protocol:2` / `X-Kolkata-Speech-Mode`））。走不走云端由 `HasBackendSpeechAsync`（读 `/v1/limits` 的 `inworldSttSpeech`/`deepInfraWhisperSpeech`）+ `VictimCall.BackendSpeechAllowed` 决定，后者在 `SetupCall` 里设为 `!DirectSelected && KolkataApi.Instance != null`。
- **TTS 始终本地**：`PocketTtsSingleton`（`StreamingAssets\pocket-tts-unity`、`kolkata-voices`）、`QwenTtsSingleton`（`kolkata-qwen-runtime` + `qwen-models.jataterworldwide.com` 下载模型）、`MossTtsNano`。
- **本地 STT fallback 存在**：`StreamingAssets\Whisper`、`Moonshine` 模型（`WhisperVcPipeline`；`KolkataPlayerVoice` 里 `PlayerVoiceSingleton.SetSpeechRecognitionSuspended(...)` 区分 `usingBackendSpeech`）；直连模式下 `backendSpeechAllowed=false` 自动走本地识别。所以 **「换 LLM」和「云端语音」互不影响**，这次不用碰语音；只要接受「关掉直连后云端 STT 不再可用、改用本地 STT」即可（B1 之前离线也是本地 STT/TTS）。

### 3.7 调用点 / 降级（问题 7）

`AiRequestCategory`（枚举 → wire 字符串）：`Dialogue`=`dialogue`、`BossReview`=`boss_review`、`BossTaunt`=`boss_taunt`、`CustomerInfo`=`customer_info`。共 4 个 LLM 用途：

| 玩法 | 入口 | 关键参数 | 失败/超时行为 |
|---|---|---|---|
| Caller 对话（每回合，主体） | `VictimCall.ServerTryBuildDirectResponseAsync` → `CallerAiPipeline.SendTurnAsync` → `CallerDialogueSession.Turn` | `SetupCall` 里 `dialogueOptions = new HostCelerisSettings.Options{MaxTokens=1024, Temperature=0.6f, TopP=1f, Thinking=false}`；`EnsureAiPipeline` 把它传给 `CallerAiPipeline`（`max_tokens=1024`、`temperature=0.6`、`top_p=1.0`）；15 s 超时（`CallerAiPipeline.TurnBudgetSeconds`） | `CallerAiPipeline` catch → `turn.Fallback()` = `CallerAiResponseContract.BuildFallback`（`CallerDialogueLanguage.FallbackDialogue(language)`，如 en「Sorry, what were you saying?」，保留 trust/emotion，`UsedApplicationFallback=true`，记 `ONLINE_AI_*` trace 与 `[VictimCall] Caller AI used a deterministic fallback: '<error>'`）；`TimedOut` 时提示 VPN。`EnsureAiPipeline` 为 null（`KolkataApi.Instance==null`）或结果为空 → `GetFallbackLine()` 同源。**流程继续** |
| 客户信息 | `KolkataOs` 按钮 → `VictimCall.RequestCustomerInfo` → `CmdRequestCustomerInfo` → `ServerGenerateCustomerInfo` → `GenerateCustomerInfoAsync` | `systemPrompt` = `customerInfo.systemPrompt`；`max_tokens=1024`、`temperature=0.6`、`stream=false`、`response_format` = customer-info schema；user message = `[language, customer_info{name,gender,personality,conversation(最近8条)}]`；90 s 外层截止；`BackgroundRequest=true` | catch → `customerInfoError="Couldn't load customer info. Try again."` + `[CustomerInfo]` warning；不影响通话 |
| Boss 日评价 | `ReviewWhiteboardController`（`m_useHostAiReview`）→ `ReviewBossAiClient.TryBuildBossReviewAsync` | `systemPrompt` = `bossReview.systemPrompt`；`max_tokens=2400`、`temperature=0.88`、`top_p=0.95`、`maxHistoryTurns=0`；默认 outer timeout 30 s | 返回 null → `[ReviewWhiteboardController] Host AI review unavailable. Preserving the day's results and verdict with an AI error notice.` + `BuildAiReviewUnavailableDeck`（保留结果/判决，加提示）；竞争模式走确定性 deck |
| Boss 战嘲讽 | `BossBattleController.Update` → `GenerateTauntAsync`（每 18–30 s 一次，12 s 超时） | `systemPrompt` = `bossTaunt.systemPrompt`；`max_tokens=64`、`temperature=1`、`BackgroundRequest=true`；user = `{taunt:{request,previous}}` | catch → `[BossBattle] Could not generate a boss taunt: …` warning，跳过本次嘲讽，战斗继续 |

补充：`ReviewBossAiClient` 里还有一条**本地 Ollama/LM Studio** 备用分支（`m_hostAiEndpoint="http://127.0.0.1:11434/api/chat"`、`m_hostAiModel="llama3.1"`、env `KOLKATA_REVIEW_AI_URL`/`KOLKATA_REVIEW_AI_MODEL`/`KOLKATA_REVIEW_AI_API_KEY`，候选还包括 `127.0.0.1:1234/v1/chat/completions`），但前提是 `OpenAIConversationProvider.HasConfiguredBackend == false`（= `KolkataApi.Instance == null`），正常游戏里拿不到 → 实际是死代码，只对 Boss 评价有效、管不了对话。

### 3.8 要换成「自接 OpenAI 兼容」需要替换的东西（问题 8）

| 项 | 位置（类/方法/字符串） | 直连方案下怎么处理 |
|---|---|---|
| 开关 | `ScriptsAssDef.HostAiSettings.get_OpenRouterByokEnabled`（`ldc.i4.0; ret`） | 补丁成 `ldc.i4.1`（1 个方法） |
| Endpoint URL | `Assembly-CSharp.KolkataApi.CompleteOpenRouterAsync` 的 `ldstr "https://openrouter.ai/api/v1/chat/completions"`（另有 Celeris 字面量） | B1：Cecil 直接替换字符串；B2：替换为 `http://127.0.0.1:<port>/v1/chat/completions` |
| 模型列表 URL | `ScriptsAssDef.OpenRouterModelCatalog.LoadAsync` 的 `ldstr "https://openrouter.ai/api/v1/models"`（`Parse` 还要求 OpenRouter 的 `architecture`/`supported_parameters`） | B2 网关按 OpenRouter 形状返回；B1 改 MetaSave 预置模型（UI 列表加载会失败但不影响 SelectedModel） |
| 鉴权 | `SendDirectOpenRouterAsync` 设 `Authorization: Bearer <HostAiSettings.ApiKey>`；key 存 `MetaSave local.json → values["HostAI.OpenRouterKey"]` | 直接用游戏 Host Settings 的 key 框，或管理器写 MetaSave / 网关侧替换 |
| 请求/响应结构 | 标准 OpenAI：`model`、`messages`、`max_tokens`、`temperature`/`top_p`（仅 tuning 配置过才带）、`response_format`、`stream:false`；额外 `provider`、`session_id` | 网关 stripping 或补丁去掉 `provider`/`session_id`；响应读 `choices[0].message.content` / `finish_reason` / `error` |
| model 名 | `HostAiSettings.SelectedModel.Id`（`HostAI.OpenRouterModel` JSON，`ResolveModel`） | 游戏 UI 选择（B2 `/models`）或管理器写 MetaSave |
| prompt 来源 | 本地 `StreamingAssets\kolkata-json\`（完整）；`/v1/prompts` 只在官方路由用 | 直连不需要 `/v1/prompts`；建议补 `core-prompts\system-prompt.schema.json`（= 现在的 `official-system-prompt.schema.json`）恢复 structured outputs |
| `/auth/ai-token`、`/v1/limits` | 官方路由才用 | 直连都不调用（`DirectSelected` 让 `OfficialEdgeLobbyId()=0`；`FreezePromptAsync` 跳过）；`/auth` 会话循环可保留（B1 忽略 401），完全不需要改 |
| 超时/重试/限流 | `HostAiTuning.Timeout(model)` 默认 45 s（`HostAiTuningPanel` 有 `timeout_seconds` 输入，存 `HostAI.OpenRouterTuning`）；`SendDirectOpenRouterAsync` 2 次仅针对 OpenRouter 429；无客户端 rate gate；`AIConversation` 15 s（对话） | 用户自接服务慢的话注意 15 s 对话预算（改 `CallerAiPipeline.TurnBudgetSeconds` 或网关加速） |
| 降级 | `CallerDialogueSession.Turn.Fallback`、`CallerAiPipeline` catch、`ReviewBossAiClient` null、`BossBattleController` catch | 不改，自动生效 |
| 语音 | `VictimCall.NetworkbackendSpeechAllowed=false`（`DirectSelected` 时）→ 本地 Whisper/Moonshine STT；TTS 本地 | 不改 |

---

## 4. 方案对比：把 LLM 换成「OpenAI 兼容（用户可自接 URL/Key）」

### 方案 A：只开 BYOK → 固定走 OpenRouter（最低风险 PoC；**已实现为 `byok` 组件，见 §7**）

- **改法**：仅打 1 个方法补丁（`HostAiSettings.get_OpenRouterByokEnabled` → `ldc.i4.1; ret`，加进现有 `D:\SteamLANTest\scam_b1\patcher` 的 Mono.Cecil 流程，或作为新组件/新 patch）。
- **用法**：游戏暂停菜单 Host Settings → 后端选 `OpenRouter` → 填 OpenRouter API key → 从列表选模型（`OpenRouterModelCatalog` 正常可用）。
- **布线**：host 直连 `https://openrouter.ai/api/v1/chat/completions`，不经过任何官方后端/ai-token；`/v1/prompts` 改走本地 prompt；语音转本地 STT。
- **优点**：改动最小（4 字节 IL 级）、复用官方完整链路（List/收藏/参数/超时/401/429 都有）；OpenRouter 本身就是 OpenAI 兼容聚合器，几乎所有模型可选用。
- **缺点**：URL 仍固定为 OpenRouter，不满足「用户自接 URL」；需要 OpenRouter key。
- **风险**：`UseDirectOpenRouter` 需要 `NetworkServer.active && NetworkServer.listen`（Host 建房/单机开局应为 true，**未运行时验证**）；本地 drizzle 的 schema 缺失（见 §0.7）会让对话不带 `response_format`；Player.log 会很大；`CanEdit` 只在 Host 生效。
- **工作量**：S（~0.5 人日含静态验证）。

### 方案 B：开 BYOK + 自定义 endpoint（目标方案，两个变体）

#### B1：纯补丁直连用户 URL（无额外进程）

- **改法**（都在 `Assembly-CSharp.dll` / `ScriptsAssDef.dll`，Mono.Cecil）：
  1. `HostAiSettings.get_OpenRouterByokEnabled` → true；
  2. `KolkataApi.CompleteOpenRouterAsync` 里 endpoint `ldstr` → 用户完整 URL（如 `https://api.deepseek.com/v1/chat/completions` 或 `http://127.0.0.1:8080/v1/chat/completions`）；
  3. （可选）`PrepareDirectOpenRouterBody` 不再写 `provider`/`session_id`，或改 `SendDirectOpenRouterAsync` 复制 body 后 Remove 这两个键（Cecil 改 IL 比常量/字符串补丁复杂，建议改成网关更稳）；
  4. （可选）`OpenRouterModelCatalog.LoadAsync` 改成本地 `/v1/models` 并放宽 `Parse` 过滤；不做则用管理器预置 `HostAI.OpenRouterModel`。
- **配置**：管理器按用户输入的 URL 重新生成/打补丁；key + 模型预置进 `MetaSave\local.json`（`HostAI.Backend=1`、`HostAI.OpenRouterKey`、`HostAI.OpenRouterModel`），或用户在游戏 Host Settings 里填（模型需预置/选）。
- **优点**：零常驻进程、配置最少、性能直连。
- **缺点**：换 URL 要重打 DLL；严格 OpenAI 端点需去掉 `provider`/`session_id`；模型列表 UI 基本不可用（只能预置模型）；每个用户不同 URL 导致补丁产物多样（管理器需本地打补丁而不是下发固定 DLL）。
- **工作量**：M（~1–1.5 人日）。

#### B2（推荐）：开 BYOK + endpoint 指向本地 OpenAI 兼容网关，由管理器持有 URL/Key

- **改法**（3 个常量/字符串级补丁，固定不变）：
  1. `HostAiSettings.get_OpenRouterByokEnabled` → true；
  2. `KolkataApi.CompleteOpenRouterAsync` endpoint → `http://127.0.0.1:<固定端口，如 18495>/v1/chat/completions`；
  3. `OpenRouterModelCatalog.LoadAsync` URL → `http://127.0.0.1:18495/v1/models`（网关按 OpenRouter 形状返回 `{data:[{id,name,architecture:{input_modalities:["text"],output_modalities:["text"]},supported_parameters:[...],top_provider:{max_completion_tokens},pricing:{...}}]}`，让游戏原生模型下拉/检索/收藏全部可用）。
- **网关（SteamLAN 管理器内或随附小进程，本地 HTTP，需按需启停）**：
  - `/v1/models`：转发用户 Base URL 的 `GET /models`，映射成 OpenRouter 形状（`supported_parameters` 可给保守集合 `["max_tokens","temperature","top_p","response_format","structured_outputs","reasoning"]` 或按用户选项给）。
  - `/v1/chat/completions`：接收游戏发来的 OpenRouter 风格 body，**删掉 `provider`、`session_id`、`models`、`route`、`transforms` 等非标准键**，保留 `model/messages/max_tokens/temperature/top_p/response_format/stream:false`，用管理器的 key 设 `Authorization: Bearer`，转发到用户 Base URL + `/chat/completions`；返回上游 JSON（`choices[0].message.content` 等原样）。
  - 游戏里的 OpenRouter key 框随便填（如 `local`），或者网关忽略游戏传来的 Authorization、统一用管理器配置的 key（更省事：用户只需在管理器填 URL+Key）。
  - 兼容 `response_format: json_schema`：上游不支持时降级成 `json_object` + 提示词补 schema（可以照 `PrepareDirectOpenRouterBody` 的逻辑），或直接透传。
  - 顺手可把 `Player.log` 里的 `[KolkataOpenRouter]` 全量 dump 问题屏蔽（网关层面不改变游戏 logging；要消掉需另打补丁或接受）。
- **优点**：游戏侧补丁固定且极小（1 方法 + 2 字符串）；URL/Key/模型热改（用户换服务不用重装/重打补丁）；能把游戏发的 OpenRouter 专有字段洗掉，兼容严格 OpenAI 服务（OpenAI/DeepSeek/Qwen/vLLM/LM Studio/Ollama 等）；模型下拉可用；单机/联机都由 Host 走 `127.0.0.1`，无外网依赖（除上游）。
- **缺点**：多一个常驻本地进程（管理器已有进程/配置体系，成本可控）；需要处理端口占用、上游超时（对话 15 s 预算）、错误映射（401/429/5xx → 游戏会走 fallback）；仍是 host-only（与官方一致，客户端不需要也不能直连）。
- **风险**：`CanEdit`/`UseDirectOpenRouter` 对单机 Host 的语义要运行时验证（`NetworkServer.listen` 在 Steam 传输下是否 true）；本地网关在 Host 上，联机时其他玩家通过 Host 的 AI 输出（与官方路径不同：官方是玩家各自客户端发请求）；`OpenRouterModel.MaxCompletionTokens` 为 0 时不截断 `max_tokens`（旧值 1024/64/2400 直接发上游，可能超过某些模型的输出上限）；`HostAiTuning.Apply` 默认不带 temperature/top_p（可用 tuning 配置）。
- **工作量**：M–L（补丁 M + 网关与管理器配置 L，约 2–3 人日 + 运行时验证）。

### 方案 C：假 `kolkata-ai` 官方后端（不改 BYOK，改 DNS/EdgeBase + 本地假服务）

- **改法**：patch `KolkataApi.EdgeBase(true)` / `DirectBackendOrigin("ai")` 指向 `http://127.0.0.1:<port>`（或 hosts + 本地 HTTPS + 自签根证书，后者风险高），本地实现 `/auth`、`/auth/ai-token`（伪造满足 `ReadEdgeTokenExpiry` 的 JWT：`iss/aud/kind/appid/steamid/sub/iat/exp`，无签名校验）、`/v1/limits`、`/v1/prompts`（从游戏 StreamingAssets 的本地 prompt 组装 `prompt_version/system_prompt/response_format`，或直接从 `/v1/prompts` 录制）、`/v1/chat/completions`（按 `prompt_version` 组装 system prompt + 把自定义字段剥掉转成 OpenAI 请求；响应要补 `choices/usage/speech_receipt` 等字段）。
- **优点**：不动直连/`ScriptsAssDef`；官方路由语义（每个玩家客户端用自己的 token、自动带 `speech_input`、`/v1/limits` 节流）保持。
- **缺点/风险**：要仿真的端点最多（`/auth`、`/auth/status`、`/auth/ai-token`、`/v1/limits`、`/v1/prompts`、`/v1/chat/completions` + 可能的 `/v1/announcements` 等）；客户端 JWT 校验、lobby 观察、`WarmEdgeLimitsAsync`、`EdgePostAsync` 的路由探测（`StartSelectedBackendAsync`/`ProbeBackendAsync`）都要照顾；官方请求没有 `model` 字段，需要按 `ai_category`/`prompt_version` 映射；多玩家时每个客户端都会调本地服务（要监听非 loopback 或每机自带）；`/v1/prompts` 必须与客户端期望的 `prompt_version` 自洽。**工作量最大、回归面最大，不推荐**。

### 对比与推荐

| | 方案 A（仅开 BYOK→OpenRouter） | 方案 B1（BYOK + 改 endpoint 直连） | 方案 B2（BYOK + 本地网关，**推荐**） | 方案 C（假官方后端） |
|---|---|---|---|---|
| 游戏补丁 | 1 方法（4 字节） | 1 方法 + endpoint 字符串（+可选去字段/模型） | 1 方法 + 2 个 URL 字符串 | 改 EdgeBase/hosts + 多个假端点 |
| 用户自接 URL | ✗（固定 OpenRouter） | ✓（重打补丁生效） | ✓（管理器里热改） | ✓ |
| 用户 Key 放哪 | 游戏设置（MetaSave） | 游戏设置或预置 MetaSave | 管理器（推荐），或游戏设置 | 本地假服务 |
| 模型选择 UI | ✓ OpenRouter 列表 | △ 预置 MetaSave（列表失败） | ✓（网关伪造 `/v1/models`） | 需自定义 |
| 严格 OpenAI 兼容 | 不需要（OpenRouter 接受专有字段） | 需去掉 `provider`/`session_id` | ✓ 网关洗字段 | 需自己拼 |
| 额外进程 | 无 | 无 | 1 个本地 HTTP 网关 | 1 个本地 HTTP 服务（多端点） |
| 风险/回归面 | 低 | 中 | 中 | 高 |
| 工作量 | S | M | M–L | L+ |

**推荐**：先做 **方案 A** 把运行时链路（`Backend=1` → 本地 prompt → 直连 body → 解析 → 失败 fallback → 本地 STT）一次性验证（只需 1 个方法补丁，最快确认 §0.7 的两个坑与 `UseDirectOpenRouter` 的条件）；
验证通过后落 **方案 B2** 作为交付形态（3 个小补丁 + 管理器本地网关，URL/Key/模型全在管理器、可热改、兼容严格 OpenAI 接口）；
若产品上不想要常驻进程，则退到 **B1**，并把「去掉 `provider`/`session_id`」和「预置 `HostAI.OpenRouterModel`」一起做进补丁/安装脚本。

> 合规提示：游戏自己在菜单里写明 BYOK 是被 Steam 政策移除的（`"Sadly, Steam does not allow bring-your-own-key AI integration. This feature has been removed."`）。属于离线/LAN 降级玩法，建议只作为本地面板/本地网关用途，别做成官方服务器中转。

---

## 5. 未验证 / 待确认

1. **运行时未验证**：`UseDirectOpenRouter` 依赖 `NetworkServer.active && NetworkServer.listen`（单机「Host」和联机 Host 下是否都为 true）；`HostAiSettings.CanEdit` 同理（只有能编辑 Host Settings 的 Host 才能切后端/填 key）。
2. 补丁后的实际玩家体验未验证：Host Settings UI 是否正常显示 OpenRouter 面板、key 校验、模型列表加载、对话/评价/嘲讽四条链路的请求体与响应。
3. 官方 `/v1/prompts` 的真实返回内容未抓包（只有客户端读取字段的证据；`system_prompt` 是否与本地 `system-prompt.json` 完全一致仅可推断）；直连不需要它，但若要保证「本地 prompt 与原版一致」最好在真账号在线时录一次 `/v1/prompts` 做 diff（可选）。
4. 当前缺失的 `system-prompt.schema.json` 是否会导致直连对话质量/重试率上升：需要实测；若补该文件，确认 `GameplayPrompts.ResponseFormat(Dialogue)` 与 `CallerDialogueSession.Validate` 兼容（现有 `official-system-prompt.schema.json` 的 schema name 是 `gameplay_caller_turn`、required 含 `completed_objectives`+`comedy`）。
5. 直连路径的 `HostAiTuning` 默认值（无 `temperature`/`top_p`，需在 Host Settings 的 tuning 面板逐模型配置才会带上）是否影响对话质量；`max_tokens` 对上游模型是否合适（默认 1024 / boss review 2400 / taunt 64）。
6. 直连模式下 `Player.log` 全量 payload 日志（`[KolkataOpenRouter]`）体积/隐私影响；是否要一并打补丁关掉（`LogOpenRouterPayload` 是 `private static`，可以补丁成空方法；注意会同时影响官方路由的 `LogOpenRouterPayload("official-backend", …)` 日志）。
7. 上游严格 OpenAI 接口对 `provider`/`session_id`/`response_format` 的实际容忍度（B1 需实测；B2 网关负责清洗）。
8. 多人联机时 Host 单点出网（所有 LLM 请求在 Host 机器发）：用户流量/延迟分配与官方「每玩家自己发」不同，需要确认可接受。
9. `GameplayPromptStore` 本地覆盖的同步（Host→Client）在直连模式下仍工作，但没跑过运行时；客户端本地 prompt 与 Host 不一致时是否影响验证（AI 请求在 Host 做，客户端只显示，应无影响）。
10. 反编译工具版本差异（ilspycmd 11.1.0.9782；提示有 11.3.0.10298）不影响结论，但打补丁需锁定 DLL hash（原版 `42C10993…7901`）。

---

## 6. 关键证据索引（便于打补丁时定位）

- `ScriptsAssDef.dll`
  - `HostAiSettings::get_OpenRouterByokEnabled` → IL `ldc.i4.0; ret`
  - `HostAiSettings`：`Backend`（`HostAI.Backend`）、`ApiKey`（`HostAI.OpenRouterKey`）、`SelectedModel`（`HostAI.OpenRouterModel`）、`UseDirectOpenRouter`、`ResolveModel`、`TrySetBackend`、`TrySetKey`、`TrySetModel`
  - `HostAiSettingsPanel`（`openrouter-panel` / `host-ai-backend` / `openrouter-key`）
  - `PauseMenuToolkitController.CreateBackendMenu`（`get_OpenRouterByokEnabled` + `AddDisabledItem` + "Sadly, Steam does not allow bring-your-own-key AI integration. This feature has been removed."）
  - `OpenRouterModelCatalog.LoadAsync` → `ldstr "https://openrouter.ai/api/v1/models"`；`OpenRouterModelCatalog.Parse`（`architecture.input_modalities` / `output_modalities` / `supported_parameters`）
  - `HostAiTuning`（`timeout_seconds` 默认 45、`Apply`、`Validate`、`Reserved` 集合）
  - `HostCelerisSettings`（`Endpoint="https://inference.celeris.ai/celeris-1/v1/chat/completions"`、`KeyPreference="HostAI.CelerisKey"`）
  - `ScammerGameManager.SetOfficialAiBackend` / `OnStartServer`（`SetOfficialAiBackend(!HostAiSettings.DirectSelected)`）
- `Assembly-CSharp.dll`
  - `KolkataApi.CompleteOpenRouterAsync`（`ldstr "https://openrouter.ai/api/v1/chat/completions"`、`ldstr "https://inference.celeris.ai/celeris-1/v1/chat/completions"`）
  - `KolkataApi.PrepareDirectOpenRouterBody`（`provider.require_parameters=true`、`stream=false`、`inclusionai/ling-3.0-flash` → `novita`）
  - `KolkataApi.SendDirectOpenRouterAsync`（Bearer key、1 MiB 限制、429 engine_overloaded 重试、`RecordKeyResponse`）
  - `KolkataApi.PrepareEdgeBody` / `CompleteEdgeLocalAsync` / `EdgePostAttemptAsync`（官方请求构造与超时/头）
  - `KolkataApi.FetchEdgeLimitsAsync` / `ResolveEdgePromptAsync` / `EdgePromptPath`
  - `KolkataApi.EdgeAiTokenAsync` / `RefreshEdgeAiTokenAsync` / `ReadEdgeTokenExpiry`
  - `AIConversation.FreezePromptAsync` / `CompleteChatAsync` / `BuildRequestMessages` / `RecordInputUsage`
  - `CallerDialogueSession`（`SchemaName="gameplay_caller_turn"`、`Turn.Options()`、`Validate`、`Fallback`）
  - `CallerAiPipeline.TurnBudgetSeconds=15.0`、`SendExperimentalTurnAsync`
  - `CallerCustomerInfoGeneration.SchemaName="customer_info_record"`
  - `GameplayPrompts.SourcePath` = `…/kolkata-json/core-prompts/system-prompt.json`；`GameplayPromptStore.Sources[7]` = `core-prompts/system-prompt.schema.json`
  - `VictimCall.ServerTryBuildDirectResponseAsync`（`GetFallbackLine` / `EnsureAiPipeline` / `BuildGameplaySystemPrompt`）、`NetworkbackendSpeechAllowed = !HostAiSettings.DirectSelected && KolkataApi.Instance != null`
  - `BossBattleController.GenerateTauntAsync`（`TauntPrompt`、`Category=BossTaunt`、64 tokens、12 s）
  - `ReviewBossAiClient.TryBuildBossReviewAsync` / `CreateReviewTurnOptions` / `BuildLocalMessages`（默认 11434/1234）
  - `NetworkedCall.CompleteEdgeForCallerAsync` / `ServerRequestEdgeAsync` / `RunEdgeClientRequestAsync`（90 s / 4 pending / 128 KiB / 256 KiB）
- 本地数据：`StreamingAssets\kolkata-json\core-prompts\official-system-prompt.schema.json`（实为 dialogue schema，`json_schema.name="gameplay_caller_turn"`）、`model-settings.json`（各 provider 的 model 配置，如 `deepseek/deepseek-v4.1-flash`、`inclusionai/ling-3.0-flash`）、`MetaSave\local.json`（`HostAI.*` 键的落盘位置）

---

## 7. 方案 A 已实现：`byok` 组件（2027-01-02，静态验证 + 已装正版目录；未做运行时测试）

> 按方案 A 做成 SteamLAN 组件（组件 id `byok`），**未启动游戏**。产物与工具在 `D:\SteamLANTest\scam_byok\`（不进仓库）。

### 7.1 补丁内容（`ScriptsAssDef.dll`，1 个方法）

| 项 | 值 |
|---|---|
| 目标 | `ScriptsAssDef.dll`（3,454,976 B）→ `HostAiSettings::get_OpenRouterByokEnabled` |
| IL | `ldc.i4.0; ret` → `ldc.i4.1; ret`（C# 反编译结果 `public static bool OpenRouterByokEnabled => true;`） |
| 原版 sha256 | `531c781229691c4e35dcbc64037f1093b4f46ced41f3208ceb86e8fdd1d0eb7b`（= 安装前正版目录里的 `ScriptsAssDef.dll`） |
| 补丁版 sha256 | `d39e10beeccaf8d16b3c8046ae4d3833445b3d10ccd888c9983bff5aba4f05e6`（大小不变 3,454,976 B） |
| 方法差异 | `patcher diff`：`TOTAL methods orig=16352 patched=16352 changed=1 same=16351`（唯一变化 `HostAiSettings::get_OpenRouterByokEnabled/0`） |
| 程序集身份 | `ScriptsAssDef, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null`（无强名称，原/补丁一致） |
| 工具 | `D:\SteamLANTest\scam_byok\patcher\`（Mono.Cecil 0.11.6；`dump`/`patch`/`verify`/`diff`，照 `scam_b1\patcher` 改写；`patcher verify` 断言目标方法体只有 `ldc.i4.1; ret`，`diff` 断言 `changed==1`） |

### 7.2 同组件补的本地 schema（§0.7 的坑）

- 新增 `Scam With Your Friends_Data\StreamingAssets\kolkata-json\core-prompts\system-prompt.schema.json`
  （1,812 B，sha256 `e1469d1a82f61635b7c29d4081b4377734ecf8dbf93669e756aa67ab399844eb`）＝ 现有
  `official-system-prompt.schema.json` 的副本（`json_schema.name="gameplay_caller_turn"`，`strict=true`，required
  `dialogue/trust_percent/emotion/completed_objectives/comedy`）。这样 `GameplayPrompts.ResponseFormat(Dialogue)` 不再返回 null，
  直连对话请求会带 `response_format`（模型不支持 structured outputs 时由 `PrepareDirectOpenRouterBody` 自动降级成 system 提示 + `json_object`）。
- 因为组件的 `target_dir` 只能有一个前缀，而 DLL 与 schema 在不同目录，`byok` 组件**不写 `target_dir`（根级 manifest）**：
  `manifest.files[].to` / `backup` / `restore` 全是相对游戏根的完整路径（`manager` 的 `PrefixRel` 空前缀 = 原样使用，`SafePath` 无越界；
  和 defilade 的 `zh` 组件在根目录放 `hid.dll` + `defilade_zh/` 是同一机制）。

### 7.3 组件包 / preset / 构建

- zip：`dist\scamwithfriends-byok-v1.zip`，**1,205,830 B**，sha256 `a10b575d070ca09903fbb9176125c70fd9652e0ff964ff6bd92adcdbd433b3d0`（3 个 entry：`manifest.json` + 2 个 payload；
  已 `gh release upload components-v1 --clobber`，镜像 `components-v1` 下载回来的 sha 一致）。
- `manifest.json`（id `byok`，game `scamwithfriends`，version `1`）：
  - `files`: `Scam With Your Friends_Data/Managed/ScriptsAssDef.dll`（补丁版）→ 同路径；`…/StreamingAssets/kolkata-json/core-prompts/system-prompt.schema.json` → 同路径
  - `backup`: `…/Managed/ScriptsAssDef.dll` → `…/Managed/ScriptsAssDef_orig.dll`；schema → `system-prompt.schema.json.orig`（当前没有原文件 → 不产生 `.orig`）
  - `uninstall.restore`: `ScriptsAssDef_orig.dll` → `ScriptsAssDef.dll`；`system-prompt.schema.json.orig` → `system-prompt.schema.json`
    （无 `.orig` 时管理器按 `installed_files` 里的 sha 比对：是我们装的才删，否则保留）
  - `uninstall.remove`: `[]`；`installed_if`: `["Scam With Your Friends_Data/Managed/ScriptsAssDef_orig.dll"]`
- preset `presets/scamwithfriends.json`：`components` = `b1`, `lan`, **`byok`**（新增，`requires` 空，不写 `target_dir`，`installed_if` 同上；b1/lan 未动）。
- `manager/build_components.py`：新增 `build_scam_byok()` + 常量 `DEFAULT_SCAM_BYOK_DLL`（`D:\SteamLANTest\scam_byok\ScriptsAssDef.patched.dll`）、
  `DEFAULT_SCAM_BYOK_SCHEMA`（`D:\SteamLANTest\scam_byok\system-prompt.schema.json`）+ CLI `--scam-byok-dll` / `--scam-byok-schema`，
  `--only byok` 可单独构建；`--only byok --preset presets\scamwithfriends.json --update-presets` 回填了 size/sha256/url。

### 7.4 正版目录安装状态（管理器 CLI，实测可逆；未启动游戏）

命令（本地 presets/dist，离线装；`SteamLAN-Manager-v2.7.exe` 由 `python manager\build_manager.py` 现编）：

```powershell
$env:STEAMLAN_PRESETS_BASE='D:\Code\SteamLAN\presets'; $env:STEAMLAN_ASSETS_BASE='D:\Code\SteamLAN\dist'
dist\SteamLAN-Manager-v2.7.exe --install --dir "F:\SteamLibrary\steamapps\common\Scam With Your Friends" --game scamwithfriends --components byok
# rc=0；[install] 已安装：OpenRouter BYOK 开关（Scam With Your Friends）（来源：GitHub 仓库） / [install] OK
dist\SteamLAN-Manager-v2.7.exe --uninstall --dir "F:\SteamLibrary\steamapps\common\Scam With Your Friends" --components byok
# rc=0；卸载后 ScriptsAssDef.dll 回原版 531c…eb7b，ScriptsAssDef_orig.dll / system-prompt.schema.json / SteamLAN_byok.json 均删除
```

卸载后又重新装回 `byok`。最终正版目录状态：

| 路径 | sha256 | 说明 |
|---|---|---|
| `Scam With Your Friends_Data/Managed/ScriptsAssDef.dll` | `d39e10be…05e6` | byok 补丁版 |
| `Scam With Your Friends_Data/Managed/ScriptsAssDef_orig.dll` | `531c7812…eb7b` | 自动备份的原版（卸载还原用） |
| `Scam With Your Friends_Data/StreamingAssets/kolkata-json/core-prompts/system-prompt.schema.json` | `e1469d1a…44eb` | 新增的本地对话 schema |
| `Scam With Your Friends_Data/Managed/Assembly-CSharp.dll` | `3fd4ef03…2b83` | b1 仍装，**未动** |
| `Scam With Your Friends_Data/Managed/Assembly-CSharp_orig.dll` | `42c10993…7901` | b1 备份，未动 |
| `SteamLAN_byok.json` | — | 新组件安装清单（`source=github`、`files`/`backup`/`uninstall`/`installed_files`） |
| `SteamLAN_b1.json` / `SteamLAN_lan.json` / `SteamLAN_安装信息.txt` | — | 保留；`安装信息` 的 `components=b1,lan,byok` |

### 7.5 用法（等运行时测试时验证）

1. 正版目录已装 `b1` + `lan` + `byok`（或用管理器「安装全部」）。启动游戏到主菜单/开局（**未启动，未验证**）。
2. 暂停菜单 → **Host Settings** → **AI 后端** 下拉：`OpenRouter` 不再置灰（之前是 disabled + "Sadly, Steam does not allow bring-your-own-key AI integration…"）→ 选 **OpenRouter**。
3. 在 Host Settings 的 OpenRouter 面板：粘贴 **OpenRouter API Key**（`HostAI.OpenRouterKey`，存 MetaSave `local.json`）→ Refresh 模型列表（`https://openrouter.ai/api/v1/models`）→ 选模型（存 `HostAI.OpenRouterModel`）→ 需要时在 tuning 面板配 `temperature/top_p/timeout_seconds`（默认 45 s，不带 temperature/top_p）。
4. 之后 Caller 对话 / 客户信息 / Boss 评价 / Boss 嘲讽全部走 `Host → https://openrouter.ai/api/v1/chat/completions`（`PrepareDirectOpenRouterBody` + `SendDirectOpenRouterAsync`，Bearer key）；不再需要 `/auth/ai-token`、`/v1/limits`、`/v1/prompts`；云端 STT 自动关闭并回退本地 Whisper/Moonshine；失败仍走确定性 fallback。
5. 日志：`Player.log` 搜 `[KolkataOpenRouter] route=OpenRouter-byok`（会打印完整请求/响应，按 6000 字符分块）；`[KolkataApi] Token validated` 等 AI 轮询日志在 `DirectSelected` 下应消失。

### 7.6 未验证 / 待运行时测试

- 按主人要求**没有启动游戏**：下面全部是静态/文件级验证，运行时在后续测试里确认。
  - 暂停菜单下拉是否真的取消置灰、`OpenRouter` 可选、面板出现、key 保存、模型列表加载/选择。
  - `UseDirectOpenRouter` 依赖 `NetworkServer.active && NetworkServer.listen`（单机 Host / 联机 Host 下是否 true）与 `HostAiSettings.CanEdit`（只有 Host 能改）。
  - 实际 OpenRouter 请求：请求体字段（`provider.require_parameters` / `session_id` 是否被 OpenRouter 接受——它是 OpenRouter 自家字段，按理没问题）、响应解析、429 重试、401 坏 key 标记、`response_format` 是否被所选模型支持。
  - `byok` 的 schema 文件会不会影响官方后端路径（理论：官方 `/v1/prompts` 的 `response_format` 仍覆盖本地；仅 `resolve_prompt_version` 的请求体多了 `response_format`，需要在线测一次确认）。
  - `Player.log` 体积/隐私影响（`LogOpenRouterPayload` 打印完整 payload）；如需处理可另打补丁把该方法置空（未做）。
- 管理器 `--install` 用的是本地 `STEAMLAN_ASSETS_BASE=dist`；GitHub Release 资产的下载/校验已单独用 `curl` 验证（1,205,830 B / sha 一致），但「从 GitHub 远程跑一遍 `--install`」未单独跑；远端 presets 要等本次 push 后才包含 `byok`。
- v2.7 管理器 exe 未重新发 Release（本次只改 `build_components.py` / preset / 组件 zip / 文档；`ManagerGui.cs` 未改，旧 Release v2.7 仍可用）。
