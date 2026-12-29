# 通用化方案：任意游戏的「侦察 → 改离线 → 局域网补丁」

> 草案 v0.1（2026-12-29）——给主人过目，确认后再开工。
> 目标：不再为每个游戏单独立项；给 SteamLAN 管理器加一个「**未知游戏**」流程：
> 选游戏 → **自动侦察联机方式** → 判定归类 → 一键「改离线」+「生成/安装局域网补丁」→ 测试 → 存成 preset（可复用）。

## 1. 总体流程

```
选游戏（Steam 库 / 手动目录）
   │
   ├─ 1. 静态侦察（只读，秒级）
   │     ├ Steam 元数据：appmanifest、商店 categories/tags（有没有 Multi/Co-op/PvP/LAN）
   │     ├ 引擎识别：Unity / Godot / Unreal / GameMaker / .NET / 其它
   │     ├ 联网库指纹（DLL、PE 导入表、字符串）：
   │     │    steam_api64.dll（ISteamMatchmaking / ISteamNetworkingSockets / ISteamNetworking…）
   │     │    EOSSDK-Win64-Shipping.dll（EOS_Lobby / EOS_Sessions / EOS_P2P）
   │     │    Photon / Mirror / FishNet / NGO / Facepunch.Steamworks / Lidgren / ENet / RakNet …
   │     ├ 反作弊检测：EAC / BattlEye / 驱动 → 标红，不再往下
   │     └ 输出：候选类型（S1–S7）
   │
   ├─ 2. 动态侦察（可选，最强证据）
   │     生成「导出转发 + 调用日志」代理 DLL（自动，按该 DLL 的导出表生成）
   │     → 放到轻量测试副本 → 启动游戏，让用户点一遍「多人 → 建房 → 加入」
   │     → 读日志判断真正调用的接口族 → 定类型
   │
   ├─ 3. 判定归类（见 §2）→ 界面给出结论 + 可用的方法
   │
   ├─ 4. 一键执行：
   │     ├ 「改离线」：基座 = gbe_fork(Steam 假账号/离线) 或 EOS-Reimagined(EOS) …
   │     └ 「局域网补丁」：基座 + 该游戏的 profile（appid、安装/卸载动作、特殊处理）
   │
   └─ 5. 测试记录 → 成功则存成 presets/<id>.json（进仓库，其它人也能用）；
          失败则记录原因（类型判断错 / 缺接口 / 反作弊…）
```

## 2. 联网类型分类（判定路由）

| 类型 | 特征（静态/动态） | 方案 | 基座 |
|---|---|---|---|
| **S1** Steam 大厅 + SNS P2P | 调 `ISteamMatchmaking_*` + `ISteamNetworkingSockets_ConnectP2P/CreateListenSocketP2P` | 与 Defilade 同：gbe_fork 的局域网大厅+P2P | 基座 A（proxy + gbe_fork + steam_settings） |
| **S2** Steam 大厅 + SNS IP 直连 | 大厅 + `ConnectByIPAddress/CreateListenSocketIP` | 大厅部分用 gbe_fork，数据面本来就是 IP | 基座 A |
| **S3** Steam 大厅 + 游戏自有 UDP/TCP | 大厅只用来交换 IP:端口；传输自己实现 | 需要「大厅 shim」（局域网假大厅）＋直连照旧 | 基座 A'（大厅重定向子集） |
| **S4** EOS 联机 | 导入/调用 EOSSDK（Lobby/Sessions/P2P） | EOS-Reimagined fork（Big Walk 同） | 基座 B |
| **S5** 第三方/官方中继 | Photon / 厂商服务器（api 域名、专用端口） | **一般放弃**（不在局域网改造范围；除非该游戏有 IP 直连模式） | — |
| **S6** 原生 LAN / 直接 IP | 游戏设置/命令行里能填 IP，或商店带 LAN 标签 | **不需要联机补丁**，只需「改离线」身份 | 基座 A 的离线部分 或 不做 |
| **S7** 不可行 | 服务器权威（MMO/竞技场）、内核反作弊、无多人 | 界面标红说明 | — |

> 一个游戏可能多型并存（例如大厅用于好友列表 + 数据面自建）→ 判定给主类型 + 备注。

## 3. 「改离线」方法

- **Steam 系（通用）**：`steam_api64.dll` 代理（导出全转发 + 日志）→ gbe_fork + `steam_settings`（appid、按机器生成假 SteamID、昵称）。
  - 覆盖：所有权门禁（`[gate]`）、Steam 名称/ID、离线大厅与 P2P（gbe_fork 的 LAN 实现）。
  - 若检测到 SteamStub DRM（.bind 节）→ 提示需先 Steamless 解包（单独工具，不自动做）。
- **EOS 系**：EOSSDK 替换成 EOS-Reimagined 分叉（我们已有 Big Walk 用的版本 + Connect SteamID 补丁）。
- **不需要任何东西的**：游戏自带离线/局域网模式（S6）→ 只写「怎么开」的说明。
- 产物都是 **组件 zip + manifest.json**（现有 schema：files/generate/backup/uninstall），所以能被管理器直接装/卸。

## 4. 「生成局域网补丁」= 基座 + profile（数据驱动）

- 基座（所有 Steam 系游戏共用，不用每游戏打包）：
  - `steam_api64.dll` 代理（我们已做的）
  - `steam_api64_orig.dll` = gbe_fork
  - 组件 zip 里的 manifest 描述文件落点/备份
- 每个游戏只差一个 **profile**（presets/<id>.json 的扩展字段）：
  ```json
  {
    "id": "deeprock", "appid": "548430", "name": "Deep Rock Galactic",
    "status": "experimental",
    "match": { "files": ["FSD/Binaries/Win64/FSD-Win64-Shipping.exe"], "imports": ["steam_api64.dll"], "tags": ["Co-op"] },
    "method": "S1",
    "engine": "Unreal", "tested_version": "…",
    "components": [ { "id": "lan", "…": "指向基座 zip（同一份 URL/sha256）", "…": "" } ],
    "notes": "此游戏…特殊处理"
  }
  ```
- 生成器（管理器里的「未知游戏」向导）：
  1. 侦察 → 得出 method + 建议；
  2. 生成 profile 草稿（appid/name/检测条件/基座组件引用）→ 存 `presets/<id>.json`（本地先存，测过再决定是否贡献到仓库）；
  3. 一键装到「轻量测试副本」（hardlink/junction，见 §5）→ 启动 → 让用户点一遍 → 记录结果。

## 5. 测试方法（在你已装的游戏上，不占额外空间）

- **不复制大文件**：在别的卷（或同卷其它目录）建测试目录，大文件（exe/pck/data）用 **hardlink**（同卷）或 **目录 junction**（跨卷也行），小文件/DLL 才复制 —— 这和我们给 Defilade/Big Walk 测试用的办法一样，**几乎零额外空间**；测试完删测试目录即可，正版目录完全不动。
  - 注意 hardlink 意味着对「大文件」的修改会写回原文件——所以我们只对小文件（dll/exe 等）做真实拷贝，大文件（数据包）只读 hardlink。对要替换的 DLL 一定是副本，没问题。
- **可以拿同一台机器双开**做联通性测试（gbe_fork / EOS-Reimagined 都支持用不同 setting 双开；我们已经在 Defilade、Big Walk 上这么测）。
- 每个游戏验收清单：
  1. 静态侦察报告（类型对不对）；
  2. 「改离线」后能进游戏（不依赖 Steam 在线）；
  3. 能建房 / 看到对方 / 加入 / 进入同一局；
  4. 卸载后目录回到原样（原版 dll 哈希一致）。
- 测试顺序建议（按类型覆盖）：
  1. **Project Zomboid**（S6/S3：原生 IP 直连，最省事，验证「改离线」流程）
  2. **Don't Starve Together**（商店带 LAN 标签，可能 S6）
  3. **Deep Rock Galactic**（S1：Steam 大厅 + SNS P2P，和 Defilade 同型）
  4. **Euro Truck Simulator 2** / **Barotrauma**（S1/S3）
  5. **Cosmoteer**（S6/S1，小体量）
  6. 可能 EOS 的（Ready or Not / Subnautica 2）→ S4

## 6. 管理器 UI 上的样子（草案）

- 现有「已支持」列表之外，多一个入口：**「未知游戏 → 侦察并尝试支持」**（或右键游戏列表里的未支持游戏 → 「分析这个游戏」）。
- 分析结果卡片：类型徽章（S1…）、证据摘要（引擎 / 库 / 调用到了什么）、可执行动作：
  - 「改离线」/「生成局域网补丁」/「在副本里测试」/「保存为预设」。
- 成功后可一键把 preset 提交到仓库（用户可选）。

## 7. 工作量 / 里程碑（建议）

| 阶段 | 内容 | 说明 |
|---|---|---|
| A. 静态侦察器 | 引擎/导入表/DLL/反作弊/标签识别；输出类型判定 + 置信度 | 纯客户端、离线；CLI 也出 |
| B. 通用「基座」组件化 | 把 Defilade 的 steam proxy+gbe 打包成**与游戏无关**的基座 zip；扩展 preset schema（match/method/engine/tag） | 复用现成东西，改动小 |
| C. 轻量测试副本 + 双开测试引导 | hardlink/junction 建副本、自动启动、日志抓取 | 已有脚本经验 |
| D. 动态侦察（可选升级） | 自动为 `steam_api64.dll`/`EOSSDK*.dll` 生成 trace 代理；引导用户操作 1 分钟 → 判型 | 现有 trace proxy 的泛化 |
| E. 落地试点 | 先 PZ / DST / DRG 三个跑通 → 存 presets | 按上面顺序 |
| F. 管理器接入 | 「分析这个游戏」按钮 + 结果卡 + 生成 preset | 最后接 UI |

## 8. 风险 / 边界

- 反作弊（EAC/BattlEye/驱动）→ 直接标不可行，不碰。
- 服务器权威的在线游戏（匹配/账号在服务器）→ 判定 S5/S7 放弃。
- 有些游戏大厅只是「好友列表」，网络自建（S3）→ 只改大厅可能不够，需要看情况。
- 游戏更新会改引擎/接口 → preset 里记 tested_version，失效就重新侦察。
- 镜像/许可：基座含 gbe_fork（LGPL-3.0）/ EOS-Reimagined fork（GPL-3.0），照现有的 THIRD_PARTY_NOTICES 走。
