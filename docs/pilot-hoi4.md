# 试点：Hearts of Iron IV（AppID 394360）+ gbe_fork DLC 列表

> 日期：2026-12-29。接 `docs/universal-rollout.md` §2.9：上一轮 HOI4 基座离线能进主菜单，但右下角红字 `COULDN'T VERIFY OWNERSHIP OF ITEM(S) / Please verify integrity of game files in steam`。
> 本次把 **gbe_fork 原生 DLC 列表**接进通用基座（preset `dlc` 字段 + manifest 模板），并用 HOI4 复测。
> 结论先行：**DLC 列表机制本身确认有效**（gbe API 实测 + HOI4 `Active DLC Count` 从 8 → **40**、23 条 `Could not find DLC … in store backend` 错误消失）；红色警告框**仍在**，但它**在用户原本的 Juij 破解（不装基座）上也一样出现**，根因是本地 DLC 文件 checksum 不符（`error.log: incorrect checksum for DLC`）而不是 DLC 所有权列表。

## 1. gbe_fork 的 DLC 列表：文件名与格式（先查证，不猜）

我们用的 gbe_fork 是 release-2026_09_27（`D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll`，11,235,240 B）。查证结果：

- **不是** `steam_settings/DLC.txt`：该 release 的 `steam_api64.dll` 字符串里没有 `DLC.txt`（`CHANGELOG.md` 只提到其他/较新构建里 `generate_emu_config` 会生成 `DLC.txt`），有 `configs.app.ini`、`app::dlcs`、`unlock_all`。
- **是 `steam_settings/configs.app.ini` 的 `[app::dlcs]` 段**（release 自带 `steam_settings.EXAMPLE/configs.app.EXAMPLE.ini` 写明）：

  ```ini
  [app::dlcs]
  # 1=report all DLCs as unlocked
  # 0=report only the DLCs mentioned
  # default=1
  unlock_all=0
  # format: ID=name
  1234=DLCNAME
  56789=This is another example DLC name
  ```

- gbe_fork 源码（`dev`：`dll/steam_apps.cpp` / `dll/settings.cpp`）对应关系：`BIsDlcInstalled(appID)` → `settings->hasDLC()`（`unlock_all` 为真时恒 true，否则看列表里该项 `available`）；`GetDLCCount()` = 列表条数；`BGetDLCDataByIndex(i, &id, &available, name)` 从列表取 `ID`/`available`/`name`；`BIsSubscribedApp`/`BIsAppInstalled`/`GetEarliestPurchaseUnixTime` 也把列表里的 DLC 算作已拥有。
- 实测验证（自写 probe 直连 `steam_api64.dll` → proxy → gbe_fork，控制台程序 `Probe.exe`，运行目录=测试副本）：`steam_settings/configs.app.ini` 写 `unlock_all=0` + 65 行 `ID=Name`：

  ```
  SteamAPI_Init -> True
  GetDLCCount -> 65
    [0] ok=True id=1032150 avail=True name=《钢铁雄心4》- Man the Guns Wallpaper (Pre-Order)
    [1] ok=True id=1086480 avail=True name=Cosmetic Pack - Hearts of Iron IV: Axis Armor
    [2] ok=True id=1086481 avail=True name=Music - Hearts of Iron IV: Radio Pack
  BIsDlcInstalled(460550) -> True
  BIsDlcInstalled(4758580) -> True
  BIsDlcInstalled(999999) -> False
  ```

  只写 `unlock_all=0` 不写列表时：`GetDLCCount -> 0`、`BIsDlcInstalled -> False`；HOI4 主菜单的订阅文案从 `SUBSCRIPTION IS ACTIVE!` 变回 `SUBSCRIBE AND GET ACCESS TO ALL DLC!` —— 说明 gbe 确实读取并应用了 `configs.app.ini`。

## 2. 管理器/基座的 DLC 接入（v1.8）

- **preset schema（`presets/<id>.json` 顶层，均可选）**：
  - `dlc`: 字符串数组，每项 `"<appid>"` 或 `"<appid>=<Name>"`（Name 缺省 = `DLC <appid>`）。
  - `dlc_unlock_all`: 布尔（可选）。缺省规则：没有 `dlc` 列表时 = `1`（保持 gbe 默认：所有 DLC 都算已拥有，和加这个功能前完全一致）；有 `dlc` 列表时 = `0`（只报列表里的 DLC，可用 `unlock_all: true` 强制 1）。
- **manifest `generate` 模板新增变量**：`${DLC}`（`ID=Name` 行，CRLF 连接）与 `${DLC_UNLOCK_ALL}`（`0`/`1`），由管理器 `ApplyInstall` 按当前 preset 替换（类似 `${APPID}`）。
- **通用基座 `steam-base-v1.zip`** 新增一条 generate：

  ```json
  {
    "to": "steam_settings/configs.app.ini",
    "template": "[app::dlcs]\r\nunlock_all=${DLC_UNLOCK_ALL}\r\n${DLC}\r\n"
  }
  ```

  新 zip：3,734,627 B，sha256 `372218c7a1f91cd8f5c33d5248d9a180e7e703910eff59de09383df4eb626656`（已 `gh release upload components-v1 … --clobber` 只覆盖这一个资产；`pz.json`/`drg.json`/`_template.json`/文档里的 size+sha256 已同步）。
- **DLC id 来源**：`tools/fetch_dlc_list.py <appid>` —— 查 Steam 商店 `appdetails` 的 `data.dlc` 数组，再逐个查 `appdetails?appids=<dlc>&filters=basic` 取名字，输出 `["<id>=<Name>", …]`（带 7 天缓存、支持 `HTTPS_PROXY`/`STEAMLAN_PROXY`）。
  - HOI4：`appdetails` 的 `dlc` 只有 29 个（新 DLC）；游戏目录 `dlc/*/*.dlc` 里 `steam_id = "…"` 共 40 个（含老 unit packs / preorder bonus），另有 `dlc_metadata/dlc_info/00_dlc_info.txt`；与目录里第三方 `Juij_Steam.json` 已知 id 取并集 → **65 个**（`presets/hoi4.json` 的 `dlc` 就是这个列表，带名字）。
- **管理器 v1.8**：`Core.Version = "1.8"`；`build_components.py --only base` → 新 zip；`build_manager.py` → `SteamLAN-Manager-v1.8.exe`（215,552 B，sha256 `322036d07a6ae45507ed43a6821c77432035c8593fbe1c07c2edf4a2d8cf80aa`）；发布 Release `v1.8`，`manager/latest.json` 指到它。

## 3. HOI4 复测（`docs/pilot-hoi4-main-menu.png`）

- 副本：`F:\SteamLANTest\hoi4_dlc_test\`（hardlink 59,319 个 / 10.4 GB + 拷贝 33 个 / 33 MB；正版 `F:\SteamLibrary\steamapps\common\Hearts of Iron IV` 全程只读）。原版 `steam_api64.dll` 289,568 B，sha256 `F1EB582E…`。
- 安装（本地 `STEAMLAN_PRESETS_BASE=presets`、`STEAMLAN_ASSETS_BASE=dist`）：

  ```powershell
  SteamLAN-Manager-v1.8.exe --install --dir F:\SteamLANTest\hoi4_dlc_test --game hoi4 --components lan --nick HOI4
  ```

  → rc=0，`steam_settings/configs.app.ini` 67 行：`[app::dlcs]`、`unlock_all=0`、65 行 `id=Name`；`steam_settings/steam_appid.txt=394360`；原版 dll 备份 `steam_api64_valve_backup.dll`。
- 启动 `hoi4.exe`（等 55 s 到主菜单），读游戏日志（`%USERPROFILE%\Documents\Paradox Interactive\Hearts of Iron IV\logs\`）：
  - **基座 + DLC 列表（Juij 的 winmm/version/Juij_Steam 代理 DLL 已移走）**：
    - `system.log`: `Active DLC Count: 40`，40 个 `Active DLC: …`（Allied Armor / Arms Against Tyranny / By Blood Alone / Gotterdammerung / No Compromise, No Surrender / Trial of Allegiance / … 本地全部 40 个 DLC 内容都激活）
    - `error.log`: 没有 `Could not find DLC … in store backend`；仅 1 行 `incorrect checksum for DLC`
    - 主菜单右下角红框 `COULDN'T VERIFY OWNERSHIP OF ITEM(S) / Please verify integrity of game files in steam` **仍然显示**（`docs/pilot-hoi4-main-menu.png`）
  - **对照：原版 Juij 破解（恢复原版 steam_api64.dll、无 steam_settings、Juij 的 winmm/version/Juij_Steam.dll 在位）**：
    - `system.log`: `Active DLC Count: 8`（只有 8 个 DLC 激活）
    - `error.log`: 23 行 `Could not find DLC '…' in store backend` + `incorrect checksum for DLC`
    - 主菜单右下角**同样**显示 `COULDN'T VERIFY OWNERSHIP OF ITEM(S)` 红框
- 卸载：`SteamLAN-Manager-v1.8.exe --uninstall --dir F:\SteamLANTest\hoi4_dlc_test` → rc=0；`steam_api64.dll` sha256 回到 `F1EB58…`（与正版一致），`steam_settings/`、`steam_api64_orig.dll`、备份、`SteamLAN_*.json` 清掉。测试副本已删除。

## 4. 结论 / 说明

- **gbe_fork DLC 列表对 HOI4 生效**：`Active DLC 8 → 40`、23 条 store-backend 错误消失、probe 的 `GetDLCCount=65 / BIsDlcInstalled=true` 全通过。工程上「preset `dlc` → `configs.app.ini [app::dlcs]`」这条路可用，其它调用 `BIsDlcInstalled`/`GetDLCCount`/`BGetDLCDataByIndex` 的 Steam 游戏通用（本机没再逐个测）。
- **红色警告框 `COULDN'T VERIFY OWNERSHIP OF ITEM(S)` 不是 DLC 列表能消除的**：用户原版（Juij 破解）上同样显示；它与 `error.log` 的 `incorrect checksum for DLC`（`Documents\…\Hearts of Iron IV\dlc_signature = a835fe56…`，删掉让游戏重算仍是同值）相关，属本地 DLC 文件 checksum/完整性校验（提示语也写着 verify integrity of game files in steam）。不影响 40 个 DLC 被识别激活。
- 遗留：HOI4 联机（S1 Steam 大厅 Host/加入）仍未实测；红框若要消掉得修本地 DLC 文件 checksum（例如校验/重下 DLC 文件）或用 Steam 客户端验证文件完整性，不在基座范围内。
