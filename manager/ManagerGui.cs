// SteamLAN Manager v1.6  (thin client)
// -----------------------------------------------------------------------------
// Small standalone C# WinForms exe (no payload embedded).  Every start it:
//   1. scans the local Steam libraries (registry + libraryfolders.vdf +
//      appmanifest_*.acf) to list every installed Steam game;
//   2. fetches the compatibility presets from the SteamLAN GitHub repository
//      (presets/index.json + presets/<id>.json; mirrors raw.githubusercontent /
//      cdn.jsdelivr / github.com raw; env STEAMLAN_PRESETS_BASE can point to a
//      local folder or another URL for offline/testing);
//   3. for a supported game shows its components (checkbox + installed state),
//      downloads the component zip from the URL in the preset (GitHub Release
//      asset; env STEAMLAN_ASSETS_BASE overrides the base for tests/offline),
//      verifies sha256/size, reads manifest.json from the zip and applies the
//      install actions described there (copy files, generate templates, backup);
//   4. uninstall uses the component manifest saved in the game dir at install.
//   5. detects a local Radmin VPN (Radmin LAN) install (uninstall registry entry /
//      install directory / service / adapter); when missing offers "安装 Radmin VPN…"
//      (download from the official URL in presets/tools.json, verify size+sha256,
//      fall back to the GitHub Release mirror, silent-install with Inno Setup
//      /VERYSILENT /DIR=… via runas) or a manual interactive install.
//
// All game/component specifics live in presets/*.json and the component zips'
// manifest.json — nothing about Defilade is hardcoded here.  Tool download info
// lives in presets/tools.json (fetched from the same mirrors as the presets).
//
// Command line (scripts / tests):
//   SteamLAN-Manager-v1.6.exe --scan
//   SteamLAN-Manager-v1.6.exe --install   [--dir <gameDir>] [--game <presetId>] [--components a,b] [--nick N]
//   SteamLAN-Manager-v1.6.exe --uninstall [--dir <gameDir>] [--components a,b]
//   SteamLAN-Manager-v1.6.exe --radmin-status
//   SteamLAN-Manager-v1.6.exe --radmin-download [--out <file>]
//   SteamLAN-Manager-v1.6.exe --radmin-install  [--dir <installDir>]
//   SteamLAN-Manager-v1.7.exe --version
//   SteamLAN-Manager-v1.7.exe --check-update
//   SteamLAN-Manager-v1.7.exe --analyse --dir <gameDir> [--appid <id>] [--json]
//   SteamLAN-Manager-v1.7.exe --analyse --appid <id>   (locate dir in Steam libraries)
// Environment:
//   STEAMLAN_GAME_DIR      custom game directory (listed first and selected)
//   STEAMLAN_PRESETS_BASE  base URL or local directory with presets/index.json (and presets/tools.json)
//   STEAMLAN_ASSETS_BASE   base URL or local directory replacing the directory
//                          part of component asset URLs (uses the file name)
//   STEAMLAN_NICK          nickname written into generated config (default %USERNAME%)
//   STEAMLAN_PROXY         HTTP proxy for downloads, e.g. http://127.0.0.1:7890
//   NEXUS_API_KEY          Nexus Mods API key (overrides %APPDATA%\SteamLAN\settings.json)
//   STEAMLAN_NEXUS_API_BASE / STEAMLAN_NEXUS_TIMEOUT_MS
//                          test hooks: override the Nexus API base URL / timeout (default 10000 ms)
//   STEAMLAN_UPDATE_BASE   base URL or local directory with manager/latest.json (or latest.json)
//   STEAMLAN_UPDATE_DISABLE=1  do not check for a manager update at startup
//   STEAMLAN_UPDATE_ONLY_MIRROR=1  test hook: skip latest.json "url" and use "mirror_url"
//   STEAMLAN_GITLAB_RAW_BASE / STEAMLAN_GITLAB_PACKAGE_URL
//                          test hooks: override the built-in GitLab mirror addresses
//                          (e.g. point them at an unreachable host to test old fallbacks)
//   STEAMLAN_RADMIN_STATE  test hook: "notinstalled" hides an existing install from detection
//   STEAMLAN_RADMIN_OFFICIAL_URL / STEAMLAN_RADMIN_MIRROR_URL
//                          test hooks: override the Radmin VPN download URLs (local path or URL)
//   STEAMLAN_RADMIN_NO_ELEVATE=1
//                          test hook: do not use the runas (UAC) verb when starting the installer
// -----------------------------------------------------------------------------
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace SteamLAN
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // GitHub (raw.githubusercontent / jsdelivr / release assets) needs TLS 1.2+;
            // .NET Framework 4.x defaults to old protocols unless we opt in.
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }
            // CLI output is Chinese; make pipes / redirected files UTF-8
            // (on a non-Chinese code page the ANSI fallback would turn it into '?').
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            try
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            }
            catch { }
            // v1.4 auto-update: delete the leftover "<exe>.old" from a previous update
            Core.CleanupOldExe();
            bool scan = false, install = false, uninstall = false;
            bool radminStatus = false, radminInstall = false, radminDownload = false;
            bool showVersion = false, checkUpdate = false, updateDownload = false, analyse = false, json = false;
            bool tryFlow = false, dryRun = false, savePreset = false;
            string dir = null, nick = null, game = null, comps = null, outPath = null, appid = null;
            string method = null, componentZip = null, targetDir = null, gameName = null;
            for (int i = 0; i < args.Length; i++)
            {
                string al = args[i].ToLowerInvariant();
                if (al == "--scan" || al == "--list-games") scan = true;
                else if (al == "--silent") { install = true; }
                else if (al == "--install") install = true;
                else if (al == "--uninstall") uninstall = true;
                else if (al == "--radmin-status") radminStatus = true;
                else if (al == "--radmin-install") radminInstall = true;
                else if (al == "--radmin-download") radminDownload = true;
                else if (al == "--version") showVersion = true;
                else if (al == "--check-update") checkUpdate = true;
                else if (al == "--download-update") updateDownload = true;
                else if (al == "--analyse" || al == "--analyze") analyse = true;
                else if (al == "--try") tryFlow = true;
                else if (al == "--dry-run") dryRun = true;
                else if (al == "--save-preset") savePreset = true;
                else if (al == "--method" && i + 1 < args.Length) method = args[++i];
                else if (al == "--component-zip" && i + 1 < args.Length) componentZip = args[++i];
                else if (al == "--target-dir" && i + 1 < args.Length) targetDir = args[++i];
                else if (al == "--name" && i + 1 < args.Length) gameName = args[++i];
                else if (al == "--json") json = true;
                else if (al == "--appid" && i + 1 < args.Length) appid = args[++i];
                else if (al == "--dir" && i + 1 < args.Length) dir = args[++i];
                else if (al == "--nick" && i + 1 < args.Length) nick = args[++i];
                else if (al == "--game" && i + 1 < args.Length) game = args[++i];
                else if (al == "--components" && i + 1 < args.Length) comps = args[++i];
                else if (al == "--out" && i + 1 < args.Length) outPath = args[++i];
            }

            if (showVersion)
            {
                Console.WriteLine("SteamLAN Manager v" + Core.Version);
                return 0;
            }
            if (checkUpdate)
            {
                try
                {
                    string usrc, uerr;
                    UpdateInfo ui = UpdateClient.Load(out usrc, out uerr);
                    if (ui == null) throw new Exception(uerr ?? "检查更新失败");
                    bool newer = UpdateClient.IsNewer(ui.Version, Core.Version);
                    Console.WriteLine("[update] source=" + usrc + " current=" + Core.Version + " latest=" + ui.Version + " newer=" + (newer ? "1" : "0"));
                    string ulbl = PresetClient.SourceLabel(usrc);
                    if (ulbl != "GitHub 直连" && ulbl != "本地/自定义") Console.WriteLine("[update] mirror=" + ulbl);
                    if (newer)
                        Console.WriteLine("[update] url=" + ui.Url +
                                          (string.IsNullOrEmpty(ui.MirrorUrl) ? "" : " mirror_url=" + ui.MirrorUrl) +
                                          " size=" + ui.Size + " sha256=" + ui.Sha256 +
                                          (string.IsNullOrEmpty(ui.Notes) ? "" : " notes=" + ui.Notes));
                    Console.WriteLine("[update] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[update] ERROR: " + ex.Message);
                    return 1;
                }
            }

            if (updateDownload)
            {
                try
                {
                    string usrc, uerr;
                    UpdateInfo ui = UpdateClient.Load(out usrc, out uerr);
                    if (ui == null) throw new Exception(uerr ?? "检查更新失败");
                    string dest = outPath;
                    if (string.IsNullOrEmpty(dest))
                        dest = Path.Combine(Path.GetTempPath(), "SteamLAN-Manager-v" + ui.Version + ".exe");
                    string usedUrl; bool usedMirror;
                    UpdateClient.DownloadVerified(ui, dest, null, out usedUrl, out usedMirror);
                    Console.WriteLine("[update-download] source=" + usrc + " version=" + ui.Version +
                                      " used=" + usedUrl + " last=" + PresetClient.LastDownloadSource +
                                      " mirror=" + (usedMirror ? "1" : "0") +
                                      " size=" + new FileInfo(dest).Length + " sha256=" + Core.Sha256Hex(dest) +
                                      " dest=" + dest);
                    Console.WriteLine("[update-download] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[update-download] ERROR: " + ex.Message);
                    return 1;
                }
            }

            if (radminStatus)
            {
                RadminInfo ri = Core.DetectRadmin();
                Console.WriteLine(Core.RadminStatusLine(ri));
                return 0;
            }
            if (radminDownload || radminInstall)
            {
                try
                {
                    string toolsSrc, terr;
                    List<ToolDef> tools = ToolClient.Load(out toolsSrc, out terr);
                    if (terr != null) throw new Exception("读取工具列表失败：" + terr);
                    ToolDef rt = ToolClient.Find(tools, "radmin-vpn");
                    if (rt == null) throw new Exception("工具列表里没有 radmin-vpn：" + toolsSrc);
                    Console.WriteLine("[tools] source=" + toolsSrc + " count=" + tools.Count + " tool=" + rt.Id +
                                      " version=" + rt.Version + " build=" + rt.Build + " size=" + rt.Size);
                    if (radminDownload)
                    {
                        string dest = outPath;
                        if (string.IsNullOrEmpty(dest))
                            dest = Path.Combine(Path.GetTempPath(), "SteamLAN_" + ToolClient.AssetName(rt.Url));
                        string used; bool mirror;
                        Core.DownloadRadminInstaller(rt, dest, delegate(int p, string msg) { Console.WriteLine("[radmin] " + msg); }, out used, out mirror);
                        Console.WriteLine("[radmin] downloaded=" + dest + " size=" + new FileInfo(dest).Length +
                                          " sha256=" + Core.Sha256Hex(dest) + " source=" + (mirror ? "mirror" : "official") +
                                          " url=" + used);
                        Console.WriteLine("[radmin] OK");
                        return 0;
                    }
                    RadminInfo pre = Core.DetectRadmin();
                    if (pre.Installed)
                        throw new Exception("Radmin VPN 已经安装（版本 " + pre.VersionText() +
                                            (string.IsNullOrEmpty(pre.InstallDir) ? "" : " · " + pre.InstallDir) +
                                            "），不再重复安装。");
                    string target = dir;
                    if (string.IsNullOrEmpty(target)) target = Core.DefaultRadminDir();
                    Console.WriteLine("[radmin] target=" + target);
                    RadminOutcome ro = Core.InstallRadmin(rt, target, true, delegate(int p, string msg) { Console.WriteLine("[radmin] " + msg); });
                    Console.WriteLine(Core.RadminStatusLine(ro.After));
                    if (!ro.After.Installed) throw new Exception("安装后没有检测到 Radmin VPN");
                    Console.WriteLine("[radmin] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[radmin] ERROR: " + ex.Message);
                    return 1;
                }
            }

            if (analyse)
            {
                try
                {
                    string adir = dir;
                    string aappid = appid;
                    if (string.IsNullOrEmpty(adir) && !string.IsNullOrEmpty(aappid))
                    {
                        List<GameItem> all = Core.ScanGames(new List<Preset>());
                        foreach (GameItem it in all)
                            if (string.Equals(it.AppId, aappid, StringComparison.OrdinalIgnoreCase)) { adir = it.Dir; break; }
                        if (string.IsNullOrEmpty(adir)) throw new Exception("Steam 库里找不到 AppID " + aappid + " 的游戏（可用 --dir 直接指定目录）");
                    }
                    if (string.IsNullOrEmpty(adir)) adir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
                    if (string.IsNullOrEmpty(adir)) throw new Exception("请用 --dir <游戏目录> 指定（或 --appid <id> / 设 STEAMLAN_GAME_DIR）");
                    if (!Directory.Exists(adir)) throw new Exception("目录不存在：" + adir);
                    bool fetchStore = true;
                    string nos = Environment.GetEnvironmentVariable("STEAMLAN_ANALYSE_NO_STORE");
                    if (!string.IsNullOrEmpty(nos) && nos.Trim() == "1") fetchStore = false;
                    GameAnalysis res = GameAnalyzer.Analyse(adir, aappid, fetchStore);
                    if (json) Console.Write(res.ToJson());
                    else { Console.Write(res.ToText()); Console.WriteLine("[analyse] OK"); }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (json) Console.WriteLine("{\"ok\": false, \"error\": \"" + GameAnalysis.JsonEscape(ex.Message) + "\"}");
                    else Console.WriteLine("[analyse] ERROR: " + ex.Message);
                    return 1;
                }
            }
            if (tryFlow)
            {
                try
                {
                    string adir = dir;
                    string aappid = appid;
                    if (string.IsNullOrEmpty(adir) && !string.IsNullOrEmpty(aappid))
                    {
                        List<GameItem> all = Core.ScanGames(new List<Preset>());
                        foreach (GameItem it in all)
                            if (string.Equals(it.AppId, aappid, StringComparison.OrdinalIgnoreCase)) { adir = it.Dir; break; }
                        if (string.IsNullOrEmpty(adir)) throw new Exception("Steam 库里找不到 AppID " + aappid + " 的游戏（可用 --dir 直接指定目录）");
                    }
                    if (string.IsNullOrEmpty(adir)) adir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
                    if (string.IsNullOrEmpty(adir)) throw new Exception("请用 --dir <游戏目录> 指定（或 --appid <id> / 设 STEAMLAN_GAME_DIR）");
                    if (!Directory.Exists(adir)) throw new Exception("目录不存在：" + adir);
                    adir = Path.GetFullPath(adir);
                    bool fetchStore = true;
                    string nos = Environment.GetEnvironmentVariable("STEAMLAN_ANALYSE_NO_STORE");
                    if (!string.IsNullOrEmpty(nos) && nos.Trim() == "1") fetchStore = false;
                    string aname = gameName;
                    if (string.IsNullOrEmpty(aname)) aname = Path.GetFileName(adir.TrimEnd('\\', '/'));
                    GameAnalysis res = GameAnalyzer.Analyse(adir, aappid, fetchStore);
                    Console.WriteLine("[try] dir=" + adir);
                    Console.WriteLine("[try] method=" + res.Method + " confidence=" + res.Confidence + "% engine=" + res.Engine);
                    Console.WriteLine("[try] recommend=" + res.Recommend + " " + res.RecommendText);
                    Console.WriteLine("[try] steam_api_dir=" + (res.SteamApiDir.Length > 0 ? res.SteamApiDir : "(root)") +
                                      " eos_dir=" + (res.EosDir.Length > 0 ? res.EosDir : "(root)") +
                                      " main_exe=" + (res.MainExe.Length > 0 ? res.MainExe : "(unknown)"));
                    string req = string.IsNullOrEmpty(method) ? "recommended" : method.Trim().ToLowerInvariant();
                    if (req == "manual")
                    {
                        if (string.IsNullOrEmpty(componentZip)) throw new Exception("--method manual 需要 --component-zip <组件 zip 路径>");
                        Console.WriteLine("[try] plan: manual component zip=" + componentZip);
                        if (dryRun) { Console.WriteLine("[try] OK (dry-run)"); return 0; }
                        TryFlow.InstallZip(res, adir, aname, componentZip, appid, nick, delegate(int p, string m) { Console.WriteLine("[try] " + m); });
                        Console.WriteLine("[try] OK");
                        return 0;
                    }
                    string mk = TryFlow.ResolveMethod(res, req);
                    if (mk.Length == 0) throw new Exception("未知 --method：" + req + "（可用 recommended|s1|s2|s3|steam|s4|eos|offline|s6|manual|none）");
                    if (mk == "none")
                    {
                        Console.WriteLine("[try] SKIPPED: " + res.RecommendText);
                        return 2;
                    }
                    string tdir = targetDir ?? (mk == "eos" ? res.EosDir : res.SteamApiDir);
                    Console.WriteLine("[try] plan: " + TryFlow.MethodLabel(mk) + " target_dir=" + (string.IsNullOrEmpty(tdir) ? "(root)" : tdir));
                    if (dryRun)
                    {
                        if (savePreset)
                        {
                            string dd = TryFlow.SaveDraft(res, adir, aname);
                            Console.WriteLine("[try] draft=" + dd);
                        }
                        Console.WriteLine("[try] OK (dry-run)");
                        return 0;
                    }
                    TryFlow.Install(res, adir, aname, mk, targetDir, appid, nick, delegate(int p, string m) { Console.WriteLine("[try] " + m); });
                    if (savePreset)
                    {
                        string dd = TryFlow.SaveDraft(res, adir, aname);
                        Console.WriteLine("[try] draft=" + dd);
                    }
                    Console.WriteLine("[try] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[try] ERROR: " + ex.Message);
                    return 1;
                }
            }
            if (scan)
            {
                string src, err;
                List<Preset> presets = PresetClient.Load(out src, out err);
                if (err != null) Console.WriteLine("[presets] ERROR: " + err);
                else
                {
                    Console.WriteLine("[presets] source=" + src + " count=" + presets.Count);
                    string plbl = PresetClient.SourceLabel(src);
                    if (plbl != "GitHub 直连" && plbl != "本地/自定义") Console.WriteLine("[presets] mirror=" + plbl);
                }
                foreach (Preset p in presets)
                    Console.WriteLine("[preset] " + p.Id + " appid=" + p.AppId + " status=" + p.Status + " components=" + p.ComponentIds());
                List<GameItem> items = Core.ScanGames(presets);
                if (items.Count == 0) Console.WriteLine("[scan] no Steam games found");
                foreach (GameItem it in items)
                    Console.WriteLine("[scan] " + (string.IsNullOrEmpty(it.AppId) ? "-" : it.AppId) + " | " + it.Name + " | " +
                                      Core.SupportTag(it) + " | " + it.Dir);
                return 0;
            }
            if (install)
            {
                try
                {
                    string src, perr;
                    List<Preset> presets = PresetClient.Load(out src, out perr);
                    if (perr != null) throw new Exception("读取兼容列表失败：" + perr);
                    if (string.IsNullOrEmpty(dir)) dir = Core.AutoDetectDir(presets);
                    Preset preset = Core.ResolvePreset(presets, game, dir);
                    if (preset == null) throw new Exception("找不到适用的预设：" + (dir == null ? "(没有找到游戏目录)" : dir));
                    List<ComponentDef> cs = Core.SelectComponents(preset, comps);
                    if (string.IsNullOrEmpty(nick)) nick = Core.DefaultNick();
                    Core.InstallComponents(dir, preset, cs, nick, delegate(int p, string msg) { Console.WriteLine("[install] " + msg); });
                    Console.WriteLine("[install] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[install] ERROR: " + ex.Message);
                    return 1;
                }
            }
            if (uninstall)
            {
                try
                {
                    if (string.IsNullOrEmpty(dir))
                    {
                        string envDir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
                        if (!string.IsNullOrEmpty(envDir)) dir = envDir;
                    }
                    if (string.IsNullOrEmpty(dir)) throw new Exception("请用 --dir 指定游戏目录（或设 STEAMLAN_GAME_DIR）");
                    List<string> ids = Core.ParseComponentList(comps);
                    if (ids.Count == 0) ids = Core.SavedCompIds(dir);
                    if (ids.Count == 0) throw new Exception("目录里没有找到已安装的 SteamLAN 组件：" + dir);
                    Core.UninstallComponents(dir, ids, delegate(int p, string msg) { Console.WriteLine("[uninstall] " + msg); });
                    Console.WriteLine("[uninstall] OK");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[uninstall] ERROR: " + ex.Message);
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }

    // ------------------------------------------------------------- presets
    // v1.4: optional Nexus-first download config (preset component `nexus`).
    // The Nexus zip is the upstream archive (no manifest.json): `expect` validates
    // it, `remap` moves files, `backup`/`uninstall` describe how to replace/restore
    // game files (same shape as the manifest fields; saved into SteamLAN_<id>.json).
    class NexusConfig
    {
        public string Game = "";          // Nexus game domain, e.g. "defilade"
        public int ModId;                 // Nexus mod id
        public int FileId;                // 0 = pick latest MAIN file from files.json
        public List<string> Expect = new List<string>();
        public List<FileMap> Remap = new List<FileMap>();
        public List<BackupRule> Backup = new List<BackupRule>();
        public List<RestoreRule> Restore = new List<RestoreRule>();
        public List<string> Remove = new List<string>();
    }

    // v2.2: optional upstream-first download config (preset component `upstream`).
    // Currently type "github-release": the upstream repo's latest GitHub release
    // (tag resolved from releases.atom -> api.github.com fallback, with mirrors)
    // is downloaded directly; the preset `url` zip stays as the fallback.  Like
    // `nexus`, the upstream zip has no manifest.json: `expect` validates it and
    // `remap`/`backup`/`uninstall` describe how to install/uninstall it.
    class UpstreamConfig
    {
        public string Type = "github-release";
        public string Repo = "";           // owner/name, e.g. "Minidoracat/Defilade_zh"
        public string Asset = "";          // "Defilade_zh-win64-${TAG}.zip" (${TAG} = v0.5.4, ${VERSION} = 0.5.4)
        public string Sums = "SHA256SUMS.txt"; // optional asset with sha256sum lines; "" = disabled
        public List<string> Expect = new List<string>();
        public List<FileMap> Remap = new List<FileMap>();
        public List<BackupRule> Backup = new List<BackupRule>();
        public List<RestoreRule> Restore = new List<RestoreRule>();
        public List<string> Remove = new List<string>();
    }

    class ComponentDef
    {
        public string Id = "";
        public string Name = "";
        public string Description = "";
        public string Version = "";
        public string Url = "";
        public string Sha256 = "";
        public long Size;
        public List<string> InstalledIf = new List<string>();
        // v1.3: details / dependency metadata (all optional in presets)
        public string Author = "";
        public string Page = "";
        public string Details = "";
        public string Kind = "";   // "" / "component" = core component card; "mod" = third-party mod (collapsible MOD section)
        public List<string> Requires = new List<string>();
        // v1.7: optional sub-directory prefix for the component manifest paths
        // (e.g. "FSD/Binaries/Win64" for Unreal games whose steam_api64.dll
        // lives next to the shipping exe). Relative to the game root.
        public string TargetDir = "";
        // v1.4: Nexus-first download (null = GitHub repo zip only)
        public NexusConfig Nexus;
        // v2.2: upstream-first download (null = preset url only)
        public UpstreamConfig Upstream;
        // v2.2 runtime-only: latest upstream release resolved for this component
        // (tag "v0.5.4" / version "0.5.4"); empty when not resolved (use preset Version).
        public string UpstreamTag = "";
        public string UpstreamVersion = "";
        public string UpstreamError = "";
        public bool UpstreamChecked;
    }

    // ------------------------------------------------------------- tools
    // Non-game helpers described by presets/tools.json (fetched from the same
    // GitHub mirrors as the presets; env STEAMLAN_PRESETS_BASE overrides).
    // Currently only Radmin VPN (id "radmin-vpn"): the manager never embeds the
    // 55 MB installer, it downloads it at runtime from the official URL and falls
    // back to the GitHub Release mirror ("radmin-vpn" tag).
    class ToolDef
    {
        public string Id = "";
        public string Name = "";
        public string Version = "";
        public string Build = "";
        public string Homepage = "";
        public string DownloadPage = "";
        public string Url = "";
        public string MirrorUrl = "";
        public string Sha256 = "";
        public long Size;
        public string Installer = "";
    }

    static class ToolClient
    {
        public static List<ToolDef> Load(out string sourceUsed, out string error)
        {
            sourceUsed = null;
            error = null;
            List<string> bases = PresetClient.RepoBases();
            List<string> tried = new List<string>();
            foreach (string b in bases)
            {
                try
                {
                    string txt = PresetClient.FetchText(b, "presets/tools.json");
                    List<ToolDef> list = ParseTools(txt);
                    sourceUsed = b;
                    return list;
                }
                catch (Exception ex)
                {
                    tried.Add(PresetClient.SourceLabel(b) + "：" + GitHubMirror.ShortErr(ex.Message, 60));
                }
            }
            error = tried.Count == 0 ? "没有可用的工具列表来源" : "没有可用的工具列表来源（" + string.Join("；", tried.ToArray()) + "）";
            if (error.Length > 260) error = error.Substring(0, 260) + "…";
            return new List<ToolDef>();
        }

        static List<ToolDef> ParseTools(string json)
        {
            List<ToolDef> r = new List<ToolDef>();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> d = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (d == null) throw new Exception("presets/tools.json 格式错误");
            foreach (object o in JsonHelp.ListAt(d, "tools"))
            {
                Dictionary<string, object> od = o as Dictionary<string, object>;
                if (od == null) continue;
                ToolDef t = new ToolDef();
                t.Id = JsonHelp.Str(od, "id") ?? "";
                t.Name = JsonHelp.Str(od, "name") ?? t.Id;
                t.Version = JsonHelp.Str(od, "version") ?? "";
                t.Build = JsonHelp.Str(od, "build") ?? "";
                t.Homepage = JsonHelp.Str(od, "homepage") ?? "";
                t.DownloadPage = JsonHelp.Str(od, "download_page") ?? t.Homepage;
                t.Url = JsonHelp.Str(od, "url") ?? "";
                t.MirrorUrl = JsonHelp.Str(od, "mirror_url") ?? "";
                t.Sha256 = JsonHelp.Str(od, "sha256") ?? "";
                t.Size = JsonHelp.Long(od, "size");
                t.Installer = JsonHelp.Str(od, "installer") ?? "";
                if (t.Id.Length > 0) r.Add(t);
            }
            return r;
        }

        public static ToolDef Find(List<ToolDef> list, string id)
        {
            if (list == null) return null;
            foreach (ToolDef t in list)
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        // test/offline hooks: override one of the two URLs (local path or http(s) URL)
        public static string UrlOf(ToolDef t, bool mirror)
        {
            string env = Environment.GetEnvironmentVariable(mirror ? "STEAMLAN_RADMIN_MIRROR_URL" : "STEAMLAN_RADMIN_OFFICIAL_URL");
            if (!string.IsNullOrEmpty(env)) return env.Trim();
            if (t == null) return null;
            return mirror ? t.MirrorUrl : t.Url;
        }

        public static string AssetName(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            if (PresetClient.IsLocal(url))
            {
                try { return Path.GetFileName(url.Trim().Trim('"')); } catch { return ""; }
            }
            return PresetClient.AssetFileName(url);
        }
    }

    // ------------------------------------------------------- Nexus Mods API v1
    // Reusable Nexus-first download client for preset components with a `nexus`
    // block.  API key: env NEXUS_API_KEY wins, else
    // %APPDATA%\SteamLAN\settings.json ("nexus_api_key"; never echoed in UI).
    // v1 API notes (see docs/manager.md §10):
    //   GET /games/{game}/mods/{mod_id}/files.json            (metadata; free key OK)
    //   GET /games/{game}/mods/{mod_id}/files/{id}/download_link.json
    //       -> array of { name, short_name, URI }; Premium-only: free accounts
    //          get HTTP 403 ("...for premium users only"), so we fall back.
    class NexusResult
    {
        public int FileId;
        public string Version = "";
        public string Name = "";
        public string FileName = "";
        public string DownloadUrl = "";
    }

    static class NexusClient
    {
        public const string DefaultApiBase = "https://api.nexusmods.com/v1";
        public const int DefaultTimeoutMs = 10000;

        public static string SettingsDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SteamLAN");
        }
        public static string SettingsFile() { return Path.Combine(SettingsDir(), "settings.json"); }

        public static Dictionary<string, object> ReadSettings()
        {
            try
            {
                string p = SettingsFile();
                if (!File.Exists(p)) return new Dictionary<string, object>();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = ser.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                return d ?? new Dictionary<string, object>();
            }
            catch { return new Dictionary<string, object>(); }
        }

        public static void WriteSettings(Dictionary<string, object> d)
        {
            Directory.CreateDirectory(SettingsDir());
            File.WriteAllText(SettingsFile(), new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
        }

        public static string GetSavedApiKey()
        {
            object v;
            if (ReadSettings().TryGetValue("nexus_api_key", out v) && v != null) return v.ToString().Trim();
            return "";
        }

        public static bool HasEnvApiKey()
        {
            string e = Environment.GetEnvironmentVariable("NEXUS_API_KEY");
            return !string.IsNullOrEmpty(e) && e.Trim().Length > 0;
        }

        public static string GetApiKey()
        {
            string env = Environment.GetEnvironmentVariable("NEXUS_API_KEY");
            if (!string.IsNullOrEmpty(env) && env.Trim().Length > 0) return env.Trim();
            return GetSavedApiKey();
        }

        public static void SaveApiKey(string key)
        {
            Dictionary<string, object> d = ReadSettings();
            d["nexus_api_key"] = (key ?? "").Trim();
            WriteSettings(d);
        }

        public static void ClearApiKey()
        {
            Dictionary<string, object> d = ReadSettings();
            if (d.ContainsKey("nexus_api_key")) { d.Remove("nexus_api_key"); WriteSettings(d); }
        }

        public static string ApiBase()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_NEXUS_API_BASE");
            if (!string.IsNullOrEmpty(e)) return e.Trim().TrimEnd('/');
            return DefaultApiBase;
        }

        public static int TimeoutMs()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_NEXUS_TIMEOUT_MS");
            int n;
            if (!string.IsNullOrEmpty(e) && int.TryParse(e.Trim(), out n) && n >= 200) return n;
            return DefaultTimeoutMs;
        }

        static HttpWebRequest MakeApiRequest(string url, string apiKey, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = PresetClient.UserAgent();
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = false;
            req.Accept = "application/json";
            if (!string.IsNullOrEmpty(apiKey)) req.Headers["apikey"] = apiKey;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            PresetClient.ApplyProxy(req);
            return req;
        }

        static bool SameOrigin(Uri a, Uri b)
        {
            return a != null && b != null &&
                string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) &&
                a.Port == b.Port;
        }

        // API calls carry the apikey header. Redirects are followed manually (max 3)
        // and the header is dropped when the target is a different origin, so the key
        // never leaks to e.g. a download CDN.
        static string HttpGet(string url, string apiKey, int timeoutMs)
        {
            string curUrl = url;
            string curKey = apiKey;
            for (int hop = 0; hop <= 3; hop++)
            {
                HttpWebRequest req = MakeApiRequest(curUrl, curKey, timeoutMs);
                try
                {
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        int sc = (int)resp.StatusCode;
                        if (sc == 301 || sc == 302 || sc == 303 || sc == 307 || sc == 308)
                        {
                            if (hop == 3) throw new Exception("Nexus API 重定向次数过多");
                            string loc = resp.Headers["Location"];
                            if (string.IsNullOrEmpty(loc)) throw new Exception("Nexus API HTTP " + sc + "（重定向缺少 Location）");
                            Uri from, to;
                            if (!Uri.TryCreate(curUrl, UriKind.Absolute, out from) || !Uri.TryCreate(from, loc, out to))
                                throw new Exception("Nexus API HTTP " + sc + "（重定向地址无效）");
                            if (!SameOrigin(from, to)) curKey = null;
                            curUrl = to.AbsoluteUri;
                            continue;
                        }
                        using (Stream s = resp.GetResponseStream())
                        using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                            return sr.ReadToEnd();
                    }
                }
                catch (WebException ex)
                {
                    using (HttpWebResponse hr = ex.Response as HttpWebResponse)
                    {
                        if (hr != null)
                        {
                            int code = (int)hr.StatusCode;
                            string body = "";
                            try { using (Stream s = hr.GetResponseStream()) using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) body = sr.ReadToEnd(); } catch { }
                            string msg = body ?? "";
                            try
                            {
                                JavaScriptSerializer ser = new JavaScriptSerializer();
                                Dictionary<string, object> d = ser.DeserializeObject(body) as Dictionary<string, object>;
                                if (d != null && d.ContainsKey("message") && d["message"] != null) msg = d["message"].ToString();
                            }
                            catch { }
                            msg = Regex.Replace(msg, @"\s+", " ").Trim();
                            if (msg.Length > 140) msg = msg.Substring(0, 140) + "…";
                            if (code == 401) throw new Exception("Nexus API 401：API Key 无效或未生效" + (msg.Length > 0 ? "（" + msg + "）" : ""));
                            if (code == 403) throw new Exception("Nexus API 403：没有下载权限" + (msg.Length > 0 ? "（" + msg + "）" : "") + "；免费账号不能用 API 取下载链接，需要 Nexus Premium");
                            if (code == 404) throw new Exception("Nexus API 404：找不到 mod / 文件" + (msg.Length > 0 ? "（" + msg + "）" : ""));
                            if (code == 429) throw new Exception("Nexus API 429：请求过于频繁" + (msg.Length > 0 ? "（" + msg + "）" : ""));
                            throw new Exception("Nexus API HTTP " + code + (msg.Length > 0 ? "（" + msg + "）" : ""));
                        }
                    }
                    if (ex.Status == WebExceptionStatus.Timeout) throw new Exception("Nexus 请求超时（" + timeoutMs + " ms）");
                    throw new Exception("Nexus 连接失败：" + ex.Message);
                }
            }
            throw new Exception("Nexus API 重定向次数过多");
        }

        // Pick the requested file_id, or the latest MAIN file from files.json, then
        // ask download_link.json for a short-lived mirror URL.
        public static NexusResult ResolveDownload(ComponentDef c, int timeoutMs)
        {
            if (c == null || c.Nexus == null) throw new Exception("组件没有 Nexus 配置");
            string key = GetApiKey();
            if (string.IsNullOrEmpty(key)) throw new Exception("未配置 Nexus API Key");
            string api = ApiBase();
            string game = Uri.EscapeDataString(c.Nexus.Game);
            int modId = c.Nexus.ModId;
            int fileId = c.Nexus.FileId;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 16 * 1024 * 1024;
            string fileVersion = "", fileName = "", displayName = "";
            if (fileId <= 0)
            {
                string txt = HttpGet(api + "/games/" + game + "/mods/" + modId + "/files.json", key, timeoutMs);
                Dictionary<string, object> d = ser.DeserializeObject(txt) as Dictionary<string, object>;
                if (d == null) throw new Exception("Nexus files.json 返回格式错误");
                Dictionary<string, object> best = null;
                long bestTs = -1, bestId = -1;
                foreach (object o in JsonHelp.ListAt(d, "files"))
                {
                    Dictionary<string, object> f = o as Dictionary<string, object>;
                    if (f == null) continue;
                    long fid = JsonHelp.Long(f, "file_id");
                    if (fid <= 0) continue;
                    string cat = (JsonHelp.Str(f, "category_name") ?? "").Trim().ToUpperInvariant();
                    // Only MAIN files are eligible; OLD_VERSION / ARCHIVED are never picked
                    // (even if they also carry category_id 1), and without a MAIN file the
                    // whole Nexus attempt fails and falls back to GitHub.
                    bool archived = cat == "OLD_VERSION" || cat == "ARCHIVED";
                    bool isMain = cat == "MAIN" || JsonHelp.Long(f, "category_id") == 1;
                    if (archived || !isMain) continue;
                    long ts = JsonHelp.Long(f, "uploaded_timestamp");
                    bool better;
                    if (best == null) better = true;
                    else if (ts != bestTs) better = ts > bestTs;
                    else better = fid > bestId;
                    if (better) { best = f; bestTs = ts; bestId = fid; }
                }
                if (best == null) throw new Exception("Nexus mod " + modId + " 没有可用文件");
                fileId = (int)bestId;
                fileVersion = (JsonHelp.Str(best, "version") ?? "").Trim();
                if (fileVersion.Length == 0) fileVersion = (JsonHelp.Str(best, "mod_version") ?? "").Trim();
                fileName = (JsonHelp.Str(best, "file_name") ?? "").Trim();
                displayName = (JsonHelp.Str(best, "name") ?? "").Trim();
            }
            else
            {
                try
                {
                    string ftxt = HttpGet(api + "/games/" + game + "/mods/" + modId + "/files/" + fileId + ".json", key, timeoutMs);
                    Dictionary<string, object> f = ser.DeserializeObject(ftxt) as Dictionary<string, object>;
                    if (f != null)
                    {
                        fileVersion = (JsonHelp.Str(f, "version") ?? "").Trim();
                        if (fileVersion.Length == 0) fileVersion = (JsonHelp.Str(f, "mod_version") ?? "").Trim();
                        fileName = (JsonHelp.Str(f, "file_name") ?? "").Trim();
                        displayName = (JsonHelp.Str(f, "name") ?? "").Trim();
                    }
                }
                catch { }
            }
            string ltxt = HttpGet(api + "/games/" + game + "/mods/" + modId + "/files/" + fileId + "/download_link.json", key, timeoutMs);
            List<object> links = JsonHelp.ListOf(ser.DeserializeObject(ltxt));
            string url = null;
            foreach (object o in links)
            {
                Dictionary<string, object> ld = o as Dictionary<string, object>;
                if (ld == null) continue;
                string u = JsonHelp.Str(ld, "URI") ?? JsonHelp.Str(ld, "uri") ?? JsonHelp.Str(ld, "URL") ?? JsonHelp.Str(ld, "url");
                if (!string.IsNullOrEmpty(u) &&
                    (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                { url = u; break; }
            }
            if (string.IsNullOrEmpty(url)) throw new Exception("Nexus 未返回下载链接（可能不是 Premium 账号，或该文件不可下载）");
            NexusResult r = new NexusResult();
            r.DownloadUrl = url;
            r.FileId = fileId;
            r.Version = fileVersion;
            r.FileName = fileName;
            r.Name = displayName;
            return r;
        }

        public static void DownloadZip(string url, string destPath, int timeoutMs, Action<long, long> progress)
        {
            if (PresetClient.IsLocal(url))
            {
                if (!File.Exists(url)) throw new Exception("本地找不到 Nexus 包：" + url);
                long len = new FileInfo(url).Length;
                File.Copy(url, destPath, true);
                if (progress != null) progress(len, len);
                return;
            }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = PresetClient.UserAgent();
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = Math.Max(timeoutMs, 20000);
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.None;
            PresetClient.ApplyProxy(req);
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    long total = resp.ContentLength;
                    using (Stream s = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        long done = 0;
                        int lastPct = -1;
                        while (true)
                        {
                            int n = s.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            fs.Write(buf, 0, n);
                            done += n;
                            if (progress != null)
                            {
                                int pct = total > 0 ? (int)(done * 100 / total) : 0;
                                if (pct != lastPct) { lastPct = pct; progress(done, total); }
                            }
                        }
                        if (progress != null) progress(done, total > 0 ? total : done);
                    }
                }
            }
            catch (WebException ex)
            {
                if (ex.Status == WebExceptionStatus.Timeout) throw new Exception("Nexus 下载超时（" + timeoutMs + " ms）");
                throw new Exception("Nexus 下载失败：" + ex.Message);
            }
        }
    }

    // ------------------------------------------------- upstream release source (v2.2)
    // Preset component `upstream` block: resolve the latest GitHub release tag
    // of an upstream repo and download its release asset directly (upstream-
    // first); any failure falls back to the preset's own component zip.
    //   version discovery: https://github.com/<repo>/releases.atom
    //     (worked direct AND through the gh-proxy prefix mirrors in testing);
    //     fallback: https://api.github.com/repos/<repo>/releases/latest
    //     (gh-proxy mirrors also proxy api.github.com; direct is often 403
    //      rate-limited on shared IPs).
    //   latest tag cached for 10 minutes in
    //     %LOCALAPPDATA%\SteamLAN\upstream_cache.json (per repo).
    // Test hooks:
    //   STEAMLAN_UPSTREAM_OFFLINE=1       force query + download to fail (fallback test)
    //   STEAMLAN_UPSTREAM_BASE=<dir|url>  replace https://github.com:
    //        <base>/<repo>/releases.atom
    //        <base>/<repo>/releases/download/<tag>/<asset>
    //   STEAMLAN_UPSTREAM_TTL_MS=<ms>     cache TTL override (default 600000)
    static class UpstreamClient
    {
        public const int DefaultTtlMs = 600000;

        public static string CacheDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamLAN");
        }
        public static string CacheFile() { return Path.Combine(CacheDir(), "upstream_cache.json"); }

        public static bool Offline()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_UPSTREAM_OFFLINE");
            return e == "1" || string.Equals((e ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        public static string BaseOverride()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_UPSTREAM_BASE");
            return string.IsNullOrEmpty(e) ? "" : e.Trim();
        }

        public static int TtlMs()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_UPSTREAM_TTL_MS");
            int n;
            if (!string.IsNullOrEmpty(e) && int.TryParse(e.Trim(), out n) && n >= 0) return n;
            return DefaultTtlMs;
        }

        public static string VersionOfTag(string tag)
        {
            string s = (tag ?? "").Trim();
            if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V')) s = s.Substring(1).Trim();
            return s;
        }

        public static string AssetName(UpstreamConfig u, string tag)
        {
            string ver = VersionOfTag(tag);
            string a = u != null ? (u.Asset ?? "") : "";
            a = a.Replace("${TAG}", tag ?? "").Replace("${VERSION}", ver)
                 .Replace("{TAG}", tag ?? "").Replace("{VERSION}", ver);
            return a.Trim();
        }

        static long NowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        static Dictionary<string, object> ReadCache()
        {
            try
            {
                string p = CacheFile();
                if (!File.Exists(p)) return new Dictionary<string, object>();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = ser.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                return d ?? new Dictionary<string, object>();
            }
            catch { return new Dictionary<string, object>(); }
        }

        static bool TryCacheGet(string repo, out string tag)
        {
            tag = "";
            try
            {
                Dictionary<string, object> all = ReadCache();
                object raw;
                if (!all.TryGetValue((repo ?? "").ToLowerInvariant(), out raw)) return false;
                Dictionary<string, object> e = raw as Dictionary<string, object>;
                if (e == null) return false;
                long ts = JsonHelp.Long(e, "ts");
                long age = NowMs() - ts;
                if (age < 0 || age > TtlMs()) return false;
                string t = (JsonHelp.Str(e, "tag") ?? "").Trim();
                if (t.Length == 0) return false;
                tag = t;
                return true;
            }
            catch { return false; }
        }

        static void SaveCache(string repo, string tag)
        {
            try
            {
                Dictionary<string, object> all = ReadCache();
                Dictionary<string, object> e = new Dictionary<string, object>();
                e["tag"] = tag;
                e["ts"] = NowMs();
                all[(repo ?? "").ToLowerInvariant()] = e;
                Directory.CreateDirectory(CacheDir());
                File.WriteAllText(CacheFile(), new JavaScriptSerializer().Serialize(all), new UTF8Encoding(false));
            }
            catch { }
        }

        static string XmlUnescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'");
            try { s = Uri.UnescapeDataString(s); } catch { }
            return s.Trim();
        }

        static string ParseAtomTag(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            Match em = Regex.Match(xml, "<entry[\\s>][\\s\\S]*?</entry>");
            string entry = em.Success ? em.Value : xml;
            Match lm = Regex.Match(entry, "<link[^>]*href=\"[^\"]*/releases/tag/([^\"]+)\"");
            if (lm.Success)
            {
                string t = XmlUnescape(lm.Groups[1].Value);
                if (t.Length > 0) return t;
            }
            Match im = Regex.Match(entry, "<id>[^<]*Repository/[0-9]+/([^<]+)</id>");
            if (im.Success)
            {
                string t = XmlUnescape(im.Groups[1].Value);
                if (t.Length > 0) return t;
            }
            Match tm = Regex.Match(entry, "<title>\\s*([^<]+?)\\s*</title>");
            if (tm.Success)
            {
                Match vm = Regex.Match(tm.Groups[1].Value, @"[vV]?[0-9]+(?:\.[0-9]+)+");
                if (vm.Success) return vm.Value;
            }
            return "";
        }

        static string ParseApiTag(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            Match m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? XmlUnescape(m.Groups[1].Value) : "";
        }

        // canonical URL candidates (direct -> mirrors) or the test base override
        static List<KeyValuePair<string, string>> Sources(string canonicalUrl, string relPath)
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            string ov = BaseOverride();
            if (!string.IsNullOrEmpty(ov))
            {
                string u;
                if (PresetClient.IsLocal(ov))
                    u = Path.Combine(ov.Trim().Trim('"'), relPath.Replace('/', '\\'));
                else
                    u = ov.TrimEnd('/') + "/" + relPath;
                r.Add(new KeyValuePair<string, string>("测试上游源", u));
                return r;
            }
            foreach (GitHubMirror.Candidate c in GitHubMirror.Expand(canonicalUrl))
                r.Add(new KeyValuePair<string, string>(c.Label, c.Url));
            return r;
        }

        static string FetchSourceText(string url, int timeoutMs)
        {
            if (PresetClient.IsLocal(url))
            {
                if (!File.Exists(url)) throw new Exception("本地找不到上游文件：" + url);
                return File.ReadAllText(url, Encoding.UTF8);
            }
            return PresetClient.HttpGetText(url, timeoutMs);
        }

        public static string LatestTag(UpstreamConfig u, bool force, out string sourceLabel)
        {
            if (u == null) throw new Exception("缺少上游配置");
            sourceLabel = "";
            if (Offline()) throw new Exception("上游离线（STEAMLAN_UPSTREAM_OFFLINE=1）");
            if (!force && string.IsNullOrEmpty(BaseOverride()))
            {
                string ct;
                if (TryCacheGet(u.Repo, out ct)) { sourceLabel = "缓存"; return ct; }
            }
            List<string> errors = new List<string>();
            string repo = u.Repo;

            // 1) releases.atom (direct -> prefix mirrors)
            foreach (KeyValuePair<string, string> s in Sources("https://github.com/" + repo + "/releases.atom", repo + "/releases.atom"))
            {
                try
                {
                    string txt = FetchSourceText(s.Value, s.Key == "直连" ? 12000 : 7000);
                    string tag = ParseAtomTag(txt);
                    if (tag.Length == 0) throw new Exception("atom 里没有 release tag");
                    SaveCache(repo, tag);
                    sourceLabel = s.Key;
                    return tag;
                }
                catch (Exception ex) { errors.Add(s.Key + "：" + GitHubMirror.ShortErr(ex.Message, 60)); }
            }

            // 2) api.github.com fallback (skipped when a local/base test override is set)
            if (string.IsNullOrEmpty(BaseOverride()))
            {
                foreach (KeyValuePair<string, string> s in Sources("https://api.github.com/repos/" + repo + "/releases/latest", ""))
                {
                    try
                    {
                        string txt = FetchSourceText(s.Value, s.Key == "直连" ? 10000 : 7000);
                        string tag = ParseApiTag(txt);
                        if (tag.Length == 0) throw new Exception("API 返回里没有 tag_name");
                        SaveCache(repo, tag);
                        sourceLabel = s.Key;
                        return tag;
                    }
                    catch (Exception ex) { errors.Add(s.Key + "：" + GitHubMirror.ShortErr(ex.Message, 60)); }
                }
            }
            if (errors.Count == 0) errors.Add("没有可用的上游来源");
            throw new Exception(string.Join("；", errors.ToArray()));
        }

        public static string DownloadAsset(UpstreamConfig u, string tag, string destPath, Action<long, long> progress, out string sourceLabel)
        {
            if (Offline()) throw new Exception("上游离线（STEAMLAN_UPSTREAM_OFFLINE=1）");
            if (u == null) throw new Exception("缺少上游配置");
            string asset = AssetName(u, tag);
            if (asset.Length == 0) throw new Exception("上游 asset 为空");
            if (asset.IndexOfAny(new char[] { '/', '\\', ':' }) >= 0 || asset.IndexOf("..", StringComparison.Ordinal) >= 0)
                throw new Exception("上游 asset 名称非法：" + asset);
            string rel = u.Repo + "/releases/download/" + tag + "/" + asset;
            string url = "https://github.com/" + rel;
            string ov = BaseOverride();
            if (!string.IsNullOrEmpty(ov))
            {
                if (PresetClient.IsLocal(ov)) url = Path.Combine(ov.Trim().Trim('"'), rel.Replace('/', '\\'));
                else url = ov.TrimEnd('/') + "/" + u.Repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(asset);
            }
            else
            {
                url = "https://github.com/" + u.Repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(asset);
            }
            PresetClient.DownloadToFile(url, destPath, 0, null, progress);
            string src = PresetClient.LastDownloadSource ?? "";
            if (src == "本地") sourceLabel = "本地";
            else if (src == "直连") sourceLabel = "直连";
            else if (src.EndsWith("镜像", StringComparison.Ordinal))
                sourceLabel = "镜像 " + src.Substring(0, src.Length - 2).Trim();
            else sourceLabel = src.Length > 0 ? src : "直连";
            return asset;
        }

        // Optional sha256 check: if the release ships SHA256SUMS.txt (or the
        // configured `sums` asset) and it has an entry for `asset`, verify it;
        // missing/unreachable sums file just skips the check.
        public static string VerifySumsIfAvailable(UpstreamConfig u, string tag, string asset, string zipPath, string tmpDir)
        {
            if (u == null || string.IsNullOrEmpty(u.Sums)) return "未启用 SHA256SUMS";
            string sumsName = u.Sums;
            string url;
            string ov = BaseOverride();
            if (!string.IsNullOrEmpty(ov))
            {
                string rel = u.Repo + "/releases/download/" + tag + "/" + sumsName;
                url = PresetClient.IsLocal(ov) ? Path.Combine(ov.Trim().Trim('"'), rel.Replace('/', '\\')) : ov.TrimEnd('/') + "/" + rel;
            }
            else
            {
                url = "https://github.com/" + u.Repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(sumsName);
            }
            string sp = Path.Combine(tmpDir, "up_sums_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            try
            {
                PresetClient.DownloadToFile(url, sp, 0, null, null);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(sp)) File.Delete(sp); } catch { }
                return "未取到 " + sumsName + "（" + GitHubMirror.ShortErr(ex.Message, 40) + "），跳过";
            }
            try
            {
                string want = null;
                foreach (string line in File.ReadAllLines(sp, Encoding.UTF8))
                {
                    Match m = Regex.Match((line ?? "").Trim(), "^([0-9a-fA-F]{64})\\s+\\*?(.+)$");
                    if (!m.Success) continue;
                    string name = m.Groups[2].Value.Trim().TrimStart('.', '/', '\\');
                    if (string.Equals(Path.GetFileName(name), asset, StringComparison.OrdinalIgnoreCase))
                    { want = m.Groups[1].Value.ToLowerInvariant(); break; }
                }
                if (want == null) return sumsName + " 无 " + asset + " 条目（跳过）";
                string got = Core.Sha256Hex(zipPath);
                if (!string.Equals(got, want, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("上游 SHA256SUMS 校验失败（" + asset + " 期望 " + want.Substring(0, 12) + "… 实际 " + got.Substring(0, 12) + "…）");
                return "SHA256SUMS 校验通过";
            }
            finally
            {
                try { if (File.Exists(sp)) File.Delete(sp); } catch { }
            }
        }
    }

    // ------------------------------------------------------- EXE auto-update
    // manager/latest.json in the repo (same raw -> jsDelivr -> github.com mirrors
    // as the presets; env STEAMLAN_UPDATE_BASE overrides for tests/offline).
    class UpdateInfo
    {
        public string Version = "";
        public string Url = "";
        public string MirrorUrl = "";
        public long Size;
        public string Sha256 = "";
        public string Notes = "";
        public string Page = "";
    }

    static class UpdateClient
    {
        static List<int> ParseVer(string v)
        {
            List<int> r = new List<int>();
            if (string.IsNullOrEmpty(v)) return r;
            v = v.Trim().TrimStart('v', 'V');
            foreach (string part in v.Split('.'))
            {
                int n = 0; int digits = 0;
                foreach (char ch in part)
                {
                    if (ch >= '0' && ch <= '9') { n = n * 10 + (ch - '0'); digits++; }
                    else break;
                }
                r.Add(digits > 0 ? n : 0);
            }
            return r;
        }

        public static bool IsNewer(string latest, string current)
        {
            List<int> a = ParseVer(latest), b = ParseVer(current);
            int n = Math.Max(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                int x = i < a.Count ? a[i] : 0;
                int y = i < b.Count ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        static string FetchLatestText(string baseStr)
        {
            try { return PresetClient.FetchText(baseStr, "manager/latest.json"); }
            catch (Exception ex1)
            {
                try { return PresetClient.FetchText(baseStr, "latest.json"); }
                catch { throw ex1; }
            }
        }

        public static UpdateInfo Load(out string sourceUsed, out string error)
        {
            sourceUsed = null;
            error = null;
            List<string> bases = PresetClient.RepoBases();
            string envUpd = Environment.GetEnvironmentVariable("STEAMLAN_UPDATE_BASE");
            if (!string.IsNullOrEmpty(envUpd))
            {
                bases = new List<string>();
                bases.Add(envUpd.Trim());
            }
            List<string> tried = new List<string>();
            foreach (string b in bases)
            {
                try
                {
                    string txt = FetchLatestText(b);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.DeserializeObject(txt) as Dictionary<string, object>;
                    if (d == null) throw new Exception("manager/latest.json 格式错误");
                    UpdateInfo u = new UpdateInfo();
                    u.Version = (JsonHelp.Str(d, "version") ?? "").Trim();
                    u.Url = (JsonHelp.Str(d, "url") ?? "").Trim();
                    u.MirrorUrl = (JsonHelp.Str(d, "mirror_url") ?? "").Trim();
                    u.Size = JsonHelp.Long(d, "size");
                    u.Sha256 = (JsonHelp.Str(d, "sha256") ?? "").Trim();
                    u.Notes = JsonHelp.Str(d, "notes") ?? "";
                    u.Page = JsonHelp.Str(d, "page") ?? "";
                    if (u.Version.Length == 0) throw new Exception("manager/latest.json 缺少 version");
                    if (u.Url.Length == 0) throw new Exception("manager/latest.json 缺少 url");
                    if (u.Size <= 0) throw new Exception("manager/latest.json 缺少有效的 size");
                    if (!IsSha256Hex(u.Sha256)) throw new Exception("manager/latest.json 缺少有效的 sha256（64 位十六进制）");
                    sourceUsed = b;
                    PresetClient.SetLastGoodBase(b);
                    return u;
                }
                catch (Exception ex)
                {
                    tried.Add(PresetClient.SourceLabel(b) + "：" + GitHubMirror.ShortErr(ex.Message, 60));
                }
            }
            error = tried.Count == 0 ? "没有可用的更新源" : "没有可用的更新源（" + string.Join("；", tried.ToArray()) + "）";
            if (error.Length > 260) error = error.Substring(0, 260) + "…";
            return null;
        }

        static bool IsSha256Hex(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
            foreach (char ch in s)
            {
                bool ok = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        public static void DownloadVerified(UpdateInfo u, string destPath, Action<long, long> progress, out string usedUrl, out bool usedMirror)
        {
            usedUrl = null;
            usedMirror = false;
            if (u == null) throw new Exception("缺少更新信息");
            if (u.Size <= 0 || !IsSha256Hex(u.Sha256))
                throw new Exception("更新信息缺少有效的 size / sha256，拒绝下载");
            List<string> urls = new List<string>();
            bool onlyMirror = string.Equals(Environment.GetEnvironmentVariable("STEAMLAN_UPDATE_ONLY_MIRROR"), "1", StringComparison.Ordinal);
            if (!onlyMirror && !string.IsNullOrEmpty(u.Url)) urls.Add(u.Url);
            if (!string.IsNullOrEmpty(u.MirrorUrl) && (onlyMirror || !string.Equals(u.MirrorUrl, u.Url, StringComparison.OrdinalIgnoreCase))) urls.Add(u.MirrorUrl);
            if (urls.Count == 0) throw new Exception("更新信息缺少下载地址");
            string lastErr = null;
            for (int i = 0; i < urls.Count; i++)
            {
                string url = urls[i];
                try
                {
                    PresetClient.DownloadToFile(url, destPath, u.Size, u.Sha256, progress);
                    long actual = new FileInfo(destPath).Length;
                    if (actual != u.Size) throw new Exception("大小不符（期望 " + u.Size + "，实际 " + actual + "）");
                    string sha = Core.Sha256Hex(destPath);
                    if (!string.Equals(sha, u.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("sha256 不一致（期望 " + u.Sha256 + "，实际 " + sha + "）");
                    usedUrl = url;
                    usedMirror = onlyMirror || i > 0 || (PresetClient.LastDownloadSource != "直连" && PresetClient.LastDownloadSource != "本地");
                    return;
                }
                catch (Exception ex)
                {
                    lastErr = (i == 0 ? "主地址：" : "镜像：") + ex.Message;
                    try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
                }
            }
            throw new Exception("下载更新失败：" + lastErr);
        }
    }

    class Preset
    {
        public string Id = "";
        public string Name = "";
        public string AppId = "";
        public string Status = "supported";
        public string GameExe = "";
        public string Version = "";
        public string Summary = "";
        public List<string> GameFiles = new List<string>();
        public List<ComponentDef> Components = new List<ComponentDef>();
        // v1.8: optional DLC list for gbe_fork's steam_settings/configs.app.ini
        // [app::dlcs]: entries "appid" or "appid=Name"; templates get ${DLC} and
        // ${DLC_UNLOCK_ALL}.  With no list the gbe default (unlock_all=1) is kept.
        public List<string> Dlc = new List<string>();
        public bool DlcUnlockAllSet;
        public bool DlcUnlockAll;

        public bool IsSupported { get { return Status == "supported"; } }
        public bool IsPlanned { get { return Status == "planned"; } }

        // One "id=Name" line per DLC (Name defaults to "DLC <id>"); CRLF joined.
        public string DlcLines()
        {
            StringBuilder sb = new StringBuilder();
            foreach (string raw in Dlc)
            {
                string s = (raw ?? "").Trim();
                if (s.Length == 0) continue;
                int eq = s.IndexOf('=');
                string id = eq >= 0 ? s.Substring(0, eq).Trim() : s;
                string name = eq >= 0 ? s.Substring(eq + 1).Trim() : "";
                if (id.Length == 0) continue;
                if (name.Length == 0) name = "DLC " + id;
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(id).Append("=").Append(name);
            }
            return sb.ToString();
        }

        // gbe_fork configs.app.ini [app::dlcs] unlock_all: explicit preset flag wins;
        // otherwise keep gbe's default (1) when there is no DLC list, and use 0
        // (only the listed DLCs) when the preset names a list.
        public string DlcUnlockAllText()
        {
            bool v = DlcUnlockAllSet ? DlcUnlockAll : (Dlc.Count == 0);
            return v ? "1" : "0";
        }

        public string ComponentIds()
        {
            StringBuilder sb = new StringBuilder();
            foreach (ComponentDef c in Components)
            {
                if (sb.Length > 0) sb.Append(",");
                sb.Append(c.Id);
            }
            return sb.ToString();
        }
    }

    static class JsonHelp
    {
        public static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null) return v.ToString();
            return null;
        }

        public static long Long(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return 0;
            try
            {
                if (v is long) return (long)v;
                if (v is int) return (long)(int)v;
                if (v is double) return (long)(double)v;
                long r;
                if (long.TryParse(v.ToString(), out r)) return r;
            }
            catch { }
            return 0;
        }

        public static List<object> ListOf(object o)
        {
            List<object> r = new List<object>();
            if (o == null || o is string) return r;
            IEnumerable e = o as IEnumerable;
            if (e != null) foreach (object x in e) r.Add(x);
            return r;
        }

        public static List<object> ListAt(Dictionary<string, object> d, string k)
        {
            return ListOf(d != null && d.ContainsKey(k) ? d[k] : null);
        }

        public static List<string> StrListAt(Dictionary<string, object> d, string k)
        {
            List<string> r = new List<string>();
            foreach (object o in ListAt(d, k)) if (o != null) r.Add(o.ToString());
            return r;
        }

        public static Dictionary<string, object> DictAt(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k)) return null;
            return d[k] as Dictionary<string, object>;
        }
    }

    // ------------------------------------------------ presets from GitHub/disk
    // ------------------------------------------- GitHub mirror fallback (v1.6)
    // Data-driven mirror list: manager/mirrors.json in the repo (fetched at runtime
    // from whichever source is reachable); the built-in default below is identical
    // and used when the list cannot be fetched.
    // v2.6: manual download-node selection.  Settings (%APPDATA%\SteamLAN\
    // settings.json): download_node = auto (default) | off (direct only) |
    // direct | gitlab | prefix:<url> | cdn:<url> | custom (with
    // github_mirror_custom = prefix).  Legacy github_mirror = auto|off|custom
    // (plus github_mirror_custom) is still read and migrated.
    // Env overrides (tests): STEAMLAN_MIRROR_NODE (same values as download_node,
    // beats STEAMLAN_MIRROR_MODE and settings) / STEAMLAN_MIRROR_MODE (legacy
    // auto|off|custom) / STEAMLAN_MIRROR_CUSTOM / STEAMLAN_GH_DIRECT_BLOCK=1
    // (simulate GitHub being unreachable) / STEAMLAN_MIRROR_PREFIXES (comma
    // separated prefix list override).
    static class GitHubMirror
    {
        public const string RepoRootUrl = "https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main";
        public static readonly string[] DefaultPrefixes = new string[] {
            "https://gh-proxy.com/",
            "https://gh-proxy.org/",
            "https://fastgit.cc/",
            "https://ghproxy.imciel.com/",
            "https://github.ednovas.xyz/",
            "https://tvv.tw/",
            "https://xsadwsd.kdns.fr/",
            "https://gh.gh-proxy.cn/github/",
        };
        public static readonly string[] DefaultRawCdns = new string[] {
            "https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/",
            "https://fastly.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/",
            "https://gcore.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/",
        };
        // v2.5: GitLab mirror (public project steamlan/SteamLAN + Generic Package
        // Registry).  It is the first fallback right after GitHub direct; the
        // built-in values below are also written to manager/mirrors.json.
        public const string DefaultGitLabRawBase = "https://gitlab.com/steamlan/SteamLAN/-/raw/main/";
        public const string DefaultGitLabPackageUrl = "https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/{tag}/{file}";

        public class Candidate
        {
            public string Label = "";   // e.g. "直连", "GitLab 直连", "gh-proxy.com 镜像"
            public string Url = "";
            public bool Direct;
            public bool GitLab;
            public string Source = "";  // "" for direct, else the prefix/template
        }

        // v2.6: one selectable download node (settings dialog list; data-driven
        // from mirrors.json + built-in defaults).
        public class NodeOption
        {
            public string Key = "";     // auto | off | direct | gitlab | prefix:<url> | cdn:<url> | custom
            public string Label = "";   // short label, e.g. "gh-proxy.com", "GitLab", "jsDelivr (cdn)"
            public string Kind = "";
            public string Url = "";
            public NodeOption() { }
            public NodeOption(string key, string label, string kind, string url)
            { Key = key; Label = label; Kind = kind; Url = url; }
        }

        static readonly object _sync = new object();
        static bool _listTried;
        static string[] _prefixes = DefaultPrefixes;
        static string[] _rawCdns = DefaultRawCdns;
        static string _gitlabRawBase = DefaultGitLabRawBase;
        static string _gitlabPackageUrl = DefaultGitLabPackageUrl;
        static string _lastGood = "";      // Source of the last mirror that worked this session
        public static string ListInfo = "内置默认";

        // v2.6: normalize a download-node key.  Accepts auto/off/direct/gitlab/
        // custom, "prefix:<url>", "cdn:<url>" and a bare http(s) URL (prefix).
        // Returns "" when the value is not recognized.
        public static string NormalizeNode(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "";
            string low = s.ToLowerInvariant();
            if (low == "auto" || low == "off" || low == "direct" || low == "gitlab" || low == "custom") return low;
            if (s.StartsWith("prefix:", StringComparison.OrdinalIgnoreCase))
            {
                string u = NormUrl(s.Substring(7));
                return u.Length > 0 ? "prefix:" + u : "";
            }
            if (s.StartsWith("cdn:", StringComparison.OrdinalIgnoreCase))
            {
                string u = NormUrl(s.Substring(4));
                return u.Length > 0 ? "cdn:" + u : "";
            }
            if (IsHttp(s)) return "prefix:" + NormUrl(s);
            return "";
        }

        static string NormUrl(string u)
        {
            u = (u ?? "").Trim();
            if (u.Length == 0) return "";
            if (u.IndexOf("://", StringComparison.Ordinal) < 0) u = "https://" + u;
            if (!IsHttp(u)) return "";
            if (!u.EndsWith("/")) u += "/";
            return u;
        }

        // v2.5 legacy mode view (auto/off/custom) kept for old callers; v2.6 node
        // selection goes through Node().
        public static string Mode()
        {
            string n = Node();
            if (n == "off") return "off";
            if (n == "custom") return "custom";
            return "auto";
        }

        // v2.6: current download node (normalized).  Precedence:
        //   STEAMLAN_MIRROR_NODE env -> STEAMLAN_MIRROR_MODE env (legacy) ->
        //   settings download_node -> settings github_mirror (legacy) -> auto.
        public static string Node()
        {
            string en = Environment.GetEnvironmentVariable("STEAMLAN_MIRROR_NODE");
            if (!string.IsNullOrEmpty(en))
            {
                string n = NormalizeNode(en);
                if (n.Length > 0) return n;
            }
            string em = Environment.GetEnvironmentVariable("STEAMLAN_MIRROR_MODE");
            if (!string.IsNullOrEmpty(em))
            {
                string m = em.Trim().ToLowerInvariant();
                if (m == "off") return "off";
                if (m == "custom") return "custom";
                return "auto";
            }
            Dictionary<string, object> d = NexusClient.ReadSettings();
            object v;
            if (d.TryGetValue("download_node", out v) && v != null)
            {
                string n = NormalizeNode(v.ToString());
                if (n.Length > 0) return n;
            }
            if (d.TryGetValue("github_mirror", out v) && v != null)
            {
                string m = v.ToString().Trim().ToLowerInvariant();
                if (m == "off") return "off";
                if (m == "custom") return "custom";
            }
            return "auto";
        }

        public static string CustomPrefix()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_MIRROR_CUSTOM");
            string c = e;
            if (string.IsNullOrEmpty(c))
            {
                object v;
                c = NexusClient.ReadSettings().TryGetValue("github_mirror_custom", out v) && v != null ? v.ToString() : "";
            }
            c = (c ?? "").Trim();
            if (c.Length == 0) return "";
            if (c.IndexOf("://", StringComparison.Ordinal) < 0) c = "https://" + c;
            if (!c.EndsWith("/")) c += "/";
            return c;
        }

        // v2.6: persist the selected download node (+ custom prefix).  Keeps
        // legacy github_mirror / github_mirror_custom in sync (off/custom) and
        // removes stale keys so older exes reading settings still behave.
        public static void SaveNode(string node, string custom)
        {
            node = NormalizeNode(node);
            if (node.Length == 0) node = "auto";
            custom = NormUrl(custom);
            Dictionary<string, object> d = NexusClient.ReadSettings();
            if (node == "auto")
            {
                if (d.ContainsKey("download_node")) d.Remove("download_node");
                if (d.ContainsKey("github_mirror")) d.Remove("github_mirror");
            }
            else
            {
                d["download_node"] = node;
                if (node == "off") d["github_mirror"] = "off";
                else if (node == "custom") d["github_mirror"] = "custom";
                else if (d.ContainsKey("github_mirror")) d.Remove("github_mirror");
            }
            if (node == "custom" && custom.Length > 0) d["github_mirror_custom"] = custom;
            else if (d.ContainsKey("github_mirror_custom")) d.Remove("github_mirror_custom");
            NexusClient.WriteSettings(d);
        }

        // legacy name kept for callers: mode auto/off/custom + custom prefix.
        public static void SaveSettings(string mode, string custom)
        {
            string m = (mode ?? "auto").Trim().ToLowerInvariant();
            if (m != "off" && m != "custom") m = "auto";
            SaveNode(m, m == "custom" ? custom : "");
        }

        public static string CdnLabel(string url)
        {
            try
            {
                string h = new Uri(url).Host.ToLowerInvariant();
                if (h == "cdn.jsdelivr.net") return "jsDelivr (cdn)";
                if (h == "fastly.jsdelivr.net") return "jsDelivr (fastly)";
                if (h == "gcore.jsdelivr.net") return "jsDelivr (gcore)";
                if (h.EndsWith(".jsdelivr.net", StringComparison.Ordinal))
                    return "jsDelivr (" + h.Substring(0, h.Length - ".jsdelivr.net".Length) + ")";
                return h;
            }
            catch { return url; }
        }

        // v2.6: selectable download nodes for the settings dialog.  Data-driven:
        // built-in defaults + current list loaded from manager/mirrors.json
        // (prefix_mirrors / raw_cdns / gitlab).  The current node is always
        // present even if it is no longer listed in mirrors.json.
        public static List<NodeOption> Nodes()
        {
            EnsureLoaded();
            List<NodeOption> r = new List<NodeOption>();
            r.Add(new NodeOption("auto", "自动（推荐）", "auto", ""));
            r.Add(new NodeOption("off", "关闭（只直连）", "off", ""));
            r.Add(new NodeOption("direct", "GitHub 直连", "direct", ""));
            r.Add(new NodeOption("gitlab", "GitLab", "gitlab", GitLabRawBase()));
            foreach (string p in Prefixes())
                r.Add(new NodeOption("prefix:" + p, HostLabel(p), "prefix", p));
            foreach (string c in _rawCdns)
                r.Add(new NodeOption("cdn:" + c, CdnLabel(c), "cdn", c));
            r.Add(new NodeOption("custom", "自定义前缀", "custom", ""));
            string cur = Node();
            bool found = false;
            foreach (NodeOption o in r) if (o.Key == cur) { found = true; break; }
            if (!found && cur.StartsWith("prefix:", StringComparison.Ordinal))
            {
                string u = cur.Substring(7);
                r.Add(new NodeOption(cur, HostLabel(u), "prefix", u));
            }
            else if (!found && cur.StartsWith("cdn:", StringComparison.Ordinal))
            {
                string u = cur.Substring(4);
                r.Add(new NodeOption(cur, CdnLabel(u), "cdn", u));
            }
            return r;
        }

        // v2.6: one-line description of a node key (settings dialog + Describe).
        public static string DescribeNode(string node)
        {
            node = NormalizeNode(node);
            if (node.Length == 0) node = "auto";
            string fb = "失败后自动回退：直连 → GitLab → 上次成功 → 其它前缀 → CDN";
            if (node == "off") return "关闭：只直连 GitHub（不自动走镜像）";
            if (node == "direct") return "GitHub 直连：先试 GitHub 直连；" + fb;
            if (node == "gitlab") return "GitLab：先试 GitLab（raw + Generic Package）；" + fb;
            if (node.StartsWith("prefix:", StringComparison.Ordinal))
                return HostLabel(node.Substring(7)) + "：先试该前缀镜像；" + fb;
            if (node.StartsWith("cdn:", StringComparison.Ordinal))
                return CdnLabel(node.Substring(4)) + "：仅仓库 raw 文件先试该 CDN（release 资产自动跳过）；" + fb;
            if (node == "custom")
            {
                string cp = CustomPrefix();
                return cp.Length > 0
                    ? "自定义前缀 " + cp + "：先试它；" + fb
                    : "自定义前缀（未填写，等同自动）";
            }
            return "自动：直连优先，失败/超时先走 GitLab，再走上次成功源、前缀镜像、jsDelivr CDN（列表 " + ListInfo + "）";
        }

        public static bool DirectBlocked()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_GH_DIRECT_BLOCK");
            return e == "1" || string.Equals(e, "true", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsHttp(string u)
        {
            return !string.IsNullOrEmpty(u) &&
                (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        public static string HostLabel(string url)
        {
            try { return new Uri(url).Host; } catch { return url; }
        }

        public static string GitLabRawBase()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_GITLAB_RAW_BASE");
            string v = !string.IsNullOrEmpty(e) && e.Trim().Length > 0 ? e.Trim() : _gitlabRawBase;
            if (!IsHttp(v)) return DefaultGitLabRawBase;
            return v.EndsWith("/") ? v : v + "/";
        }

        public static string GitLabPackageUrl()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_GITLAB_PACKAGE_URL");
            string v = !string.IsNullOrEmpty(e) && e.Trim().Length > 0 ? e.Trim() : _gitlabPackageUrl;
            if (!IsHttp(v) || v.IndexOf("{tag}", StringComparison.Ordinal) < 0 || v.IndexOf("{file}", StringComparison.Ordinal) < 0)
                return DefaultGitLabPackageUrl;
            return v;
        }

        static bool IsGitHubUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            int i = url.IndexOf("://", StringComparison.Ordinal);
            if (i < 0) return false;
            string rest = url.Substring(i + 3);
            int slash = rest.IndexOf('/');
            string host = (slash >= 0 ? rest.Substring(0, slash) : rest).ToLowerInvariant();
            int colon = host.IndexOf(':');
            if (colon >= 0) host = host.Substring(0, colon);
            return host == "github.com" || host.EndsWith(".github.com", StringComparison.Ordinal) ||
                   host == "githubusercontent.com" || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
        }

        // null unless url is a raw repo file of fdvecbtwdh/SteamLAN (then: the path
        // inside the repo, possibly "" for the repo root)
        static string RepoRawPath(string url)
        {
            try
            {
                Uri u = new Uri(url);
                string h = u.Host.ToLowerInvariant();
                string p = u.AbsolutePath.TrimStart('/');
                if (h == "raw.githubusercontent.com")
                {
                    string[] seg = p.Split(new char[] { '/' }, 4);
                    if (seg.Length >= 2 && string.Equals(seg[0], "fdvecbtwdh", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(seg[1], "SteamLAN", StringComparison.OrdinalIgnoreCase))
                        return seg.Length >= 4 ? seg[3] : "";
                }
                if (h == "github.com")
                {
                    string[] parts = p.Split(new char[] { '/' }, 5);
                    if (parts.Length >= 5 && string.Equals(parts[0], "fdvecbtwdh", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(parts[1], "SteamLAN", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(parts[2], "raw", StringComparison.OrdinalIgnoreCase))
                        return parts[4];
                }
            }
            catch { }
            return null;
        }

        static void ParseList(string txt)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 4 * 1024 * 1024;
            Dictionary<string, object> d = ser.DeserializeObject(txt) as Dictionary<string, object>;
            if (d == null) throw new Exception("mirrors.json 格式错误");
            List<string> p = JsonHelp.StrListAt(d, "prefix_mirrors");
            List<string> c = JsonHelp.StrListAt(d, "raw_cdns");
            List<string> p2 = new List<string>(), c2 = new List<string>();
            foreach (string s in p) { string u = (s ?? "").Trim(); if (IsHttp(u)) p2.Add(u); }
            foreach (string s in c) { string u = (s ?? "").Trim(); if (IsHttp(u)) c2.Add(u); }
            if (p2.Count == 0 && c2.Count == 0) throw new Exception("mirrors.json 没有可用镜像");
            if (p2.Count > 0) _prefixes = p2.ToArray();
            if (c2.Count > 0) _rawCdns = c2.ToArray();
            // v2.5: optional gitlab block { raw_base, package_url }; missing/invalid
            // entries keep the built-in GitLab defaults.
            Dictionary<string, object> gl = JsonHelp.DictAt(d, "gitlab");
            if (gl != null)
            {
                string rb = (JsonHelp.Str(gl, "raw_base") ?? "").Trim();
                string pu = (JsonHelp.Str(gl, "package_url") ?? "").Trim();
                if (IsHttp(rb)) _gitlabRawBase = rb.EndsWith("/") ? rb : rb + "/";
                if (IsHttp(pu) && pu.IndexOf("{tag}", StringComparison.Ordinal) >= 0 &&
                    pu.IndexOf("{file}", StringComparison.Ordinal) >= 0)
                    _gitlabPackageUrl = pu;
            }
        }

        // Try to read the latest mirror list from manager/mirrors.json (any reachable
        // source); on failure keep the built-in defaults.  Runs once per session.
        // v2.6: candidate order follows the selected download node (Expand), so the
        // chosen node is also tried first for mirrors.json.
        public static void EnsureLoaded()
        {
            lock (_sync)
            {
                if (_listTried) return;
                _listTried = true;
                string rel = "manager/mirrors.json";
                List<KeyValuePair<string, string>> urls = new List<KeyValuePair<string, string>>();
                foreach (Candidate c in Expand(RepoRootUrl))
                {
                    if (PresetClient.IsLocal(c.Url)) continue;
                    string u = c.Url.TrimEnd('/') + "/" + rel;
                    bool dup = false;
                    foreach (KeyValuePair<string, string> kv in urls)
                        if (string.Equals(kv.Value, u, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) urls.Add(new KeyValuePair<string, string>(PresetClient.SourceLabel(c.Url), u));
                }
                if (!DirectBlocked())
                {
                    string gh = "https://github.com/fdvecbtwdh/SteamLAN/raw/main/" + rel;
                    bool dup = false;
                    foreach (KeyValuePair<string, string> kv in urls)
                        if (string.Equals(kv.Value, gh, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) urls.Add(new KeyValuePair<string, string>("GitHub 直连", gh));
                }
                foreach (KeyValuePair<string, string> kv in urls)
                {
                    try
                    {
                        string txt = PresetClient.HttpGetText(kv.Value, 5000);
                        ParseList(txt);
                        ListInfo = "mirrors.json（" + kv.Key + "）";
                        return;
                    }
                    catch { }
                }
                ListInfo = "内置默认";
            }
        }

        static string[] Prefixes()
        {
            string e = Environment.GetEnvironmentVariable("STEAMLAN_MIRROR_PREFIXES");
            if (!string.IsNullOrEmpty(e))
            {
                List<string> l = new List<string>();
                foreach (string s in e.Split(',')) { string u = (s ?? "").Trim(); if (IsHttp(u)) { if (!u.EndsWith("/")) u += "/"; l.Add(u); } }
                if (l.Count > 0) return l.ToArray();
            }
            return _prefixes;
        }

        // tag + file for a GitHub release asset URL of fdvecbtwdh/SteamLAN
        // (https://github.com/fdvecbtwdh/SteamLAN/releases/download/<tag>/<file>)
        static bool ReleaseAsset(string url, out string tag, out string file)
        {
            tag = null; file = null;
            try
            {
                Uri u = new Uri(url);
                string h = u.Host.ToLowerInvariant();
                if (h == "www.github.com") h = "github.com";
                if (h != "github.com") return false;
                string[] p = u.AbsolutePath.TrimStart('/').Split(new char[] { '/' }, 6);
                if (p.Length < 6) return false;
                if (!string.Equals(p[0], "fdvecbtwdh", StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(p[1], "SteamLAN", StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(p[2], "releases", StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(p[3], "download", StringComparison.OrdinalIgnoreCase)) return false;
                if (p[4].Length == 0 || p[5].Length == 0) return false;
                tag = Uri.UnescapeDataString(p[4]);
                file = Uri.UnescapeDataString(p[5]);
                return true;
            }
            catch { return false; }
        }

        // v2.5: GitLab mirror candidate for a GitHub URL (null when not mapped):
        //   repo raw file        -> raw_base + <path>
        //   repo release asset   -> package_url with {tag}/{file} filled in
        static Candidate GitLabCandidate(string url, string path)
        {
            Candidate c = new Candidate();
            c.Label = "GitLab 直连";
            c.GitLab = true;
            c.Source = "gitlab:" + GitLabRawBase();
            if (path != null)
            {
                c.Url = GitLabRawBase() + path;
                return c;
            }
            string tag, file;
            if (ReleaseAsset(url, out tag, out file))
            {
                c.Url = GitLabPackageUrl()
                    .Replace("{tag}", Uri.EscapeDataString(tag))
                    .Replace("{file}", Uri.EscapeDataString(file));
                return c;
            }
            return null;
        }

        // Expand a URL into ordered candidates (v2.6, selected download node first):
        //   auto:    direct -> GitLab -> (last good non-GitLab mirror) -> prefix mirrors -> raw CDNs
        //   direct:  direct -> GitLab -> last good -> prefixes -> CDNs
        //   gitlab:  GitLab -> direct -> last good -> prefixes -> CDNs
        //   prefix:<url>:  selected prefix -> direct -> GitLab -> last good -> other prefixes -> CDNs
        //   cdn:<url>:     selected raw CDN (only repo raw URLs; otherwise plain auto) -> auto
        //   custom:  custom prefix -> direct -> GitLab -> last good -> prefixes -> CDNs
        //   off:     direct only (legacy "关闭")
        // A selected node only adds its candidate for URL kinds it supports (raw
        // CDN cannot serve release assets / other repos) and falls back to auto.
        public static List<Candidate> Expand(string url)
        {
            List<Candidate> r = new List<Candidate>();
            if (string.IsNullOrEmpty(url)) return r;
            if (PresetClient.IsLocal(url))
            {
                Candidate lc = new Candidate(); lc.Label = "本地"; lc.Url = url; lc.Direct = true; r.Add(lc);
                return r;
            }
            string node = Node();
            Candidate direct = new Candidate();
            direct.Label = "直连"; direct.Url = url; direct.Direct = true;
            if (node == "off" || !IsGitHubUrl(url))
            {
                r.Add(direct);
                return r;
            }
            EnsureLoaded();
            string path = RepoRawPath(url);
            Candidate gl = GitLabCandidate(url, path);

            List<Candidate> prefixCands = new List<Candidate>();
            foreach (string p in Prefixes())
            {
                Candidate c = new Candidate();
                c.Label = HostLabel(p) + " 镜像"; c.Url = p + url; c.Source = p;
                prefixCands.Add(c);
            }
            List<Candidate> cdnCands = new List<Candidate>();
            if (path != null)
            {
                foreach (string t in _rawCdns)
                {
                    Candidate c = new Candidate();
                    c.Label = CdnLabel(t) + " 镜像"; c.Url = t + path; c.Source = t;
                    cdnCands.Add(c);
                }
            }

            // selected node first (if applicable to this URL kind)
            Candidate first = null;
            if (node.StartsWith("prefix:", StringComparison.Ordinal))
            {
                string p = node.Substring(7);
                Candidate c = new Candidate();
                c.Label = HostLabel(p) + " 镜像"; c.Url = p + url; c.Source = p;
                first = c;
                prefixCands.RemoveAll(delegate(Candidate x) { return x.Source == p; });
            }
            else if (node.StartsWith("cdn:", StringComparison.Ordinal))
            {
                string t = node.Substring(4);
                if (path != null)
                {
                    Candidate c = new Candidate();
                    c.Label = CdnLabel(t) + " 镜像"; c.Url = t + path; c.Source = t;
                    first = c;
                    cdnCands.RemoveAll(delegate(Candidate x) { return x.Source == t; });
                }
                // path == null (release asset / non-repo URL): CDN not applicable, plain auto order
            }
            else if (node == "gitlab")
            {
                if (gl != null) first = gl;
            }
            else if (node == "custom")
            {
                string cp = CustomPrefix();
                if (cp.Length > 0)
                {
                    Candidate c = new Candidate();
                    c.Label = HostLabel(cp) + " 镜像"; c.Url = cp + url; c.Source = cp;
                    first = c;
                    prefixCands.RemoveAll(delegate(Candidate x) { return x.Source == cp; });
                }
            }
            // node == "auto" / "direct": direct is already the first fallback entry

            List<Candidate> all = new List<Candidate>();
            if (first != null) all.Add(first);
            if (!DirectBlocked() && (first == null || !first.Direct)) all.Add(direct);
            if (gl != null && first != gl) all.Add(gl);
            all.AddRange(prefixCands);
            all.AddRange(cdnCands);
            if (all.Count == 0) all.Add(direct);

            // last good mirror preference: never jumps ahead of the selected node,
            // direct or GitLab: inserted right after them.
            if (!string.IsNullOrEmpty(_lastGood))
            {
                int keep = 0;
                while (keep < all.Count && (all[keep].Direct || all[keep].GitLab)) keep++;
                if (first != null && !first.Direct && !first.GitLab) keep++;
                while (keep < all.Count && (all[keep].Direct || all[keep].GitLab)) keep++;
                for (int i = keep; i < all.Count; i++)
                {
                    if (!all[i].Direct && !all[i].GitLab && all[i].Source == _lastGood)
                    {
                        Candidate c = all[i];
                        all.RemoveAt(i);
                        int at = Math.Min(keep, all.Count);
                        all.Insert(at, c);
                        break;
                    }
                }
            }
            return all;
        }

        public static void MarkGood(Candidate c)
        {
            if (c != null && !c.Direct && c.Source.Length > 0) _lastGood = c.Source;
        }

        public static bool IsMirrorBase(string baseStr)
        {
            if (string.IsNullOrEmpty(baseStr) || PresetClient.IsLocal(baseStr)) return false;
            try
            {
                string h = new Uri(baseStr).Host.ToLowerInvariant();
                return !(h == "raw.githubusercontent.com" || h == "github.com");
            }
            catch { return false; }
        }

        public static string ShortErr(string msg, int max)
        {
            msg = (msg ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (msg.Length > max) msg = msg.Substring(0, max) + "…";
            return msg;
        }

        // One-line summary for the settings dialog / logs.
        public static string Describe()
        {
            return DescribeNode(Node());
        }
    }

    static class PresetClient
    {
        public static string UserAgent() { return "SteamLAN-Manager/" + Core.Version + " (+https://github.com/fdvecbtwdh/SteamLAN)"; }

        public static bool IsLocal(string baseStr)
        {
            if (string.IsNullOrEmpty(baseStr)) return false;
            return baseStr.IndexOf("://", StringComparison.Ordinal) < 0;
        }

        public static void ApplyProxy(HttpWebRequest req)
        {
            string p = Environment.GetEnvironmentVariable("STEAMLAN_PROXY");
            if (!string.IsNullOrEmpty(p)) req.Proxy = new WebProxy(p.Trim());
        }

        public static string HttpGetText(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent();
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            // v2.2: the refresh button must always get fresh presets/tools/latest.json
            try { req.CachePolicy = new System.Net.Cache.HttpRequestCachePolicy(System.Net.Cache.HttpRequestCacheLevel.NoCacheNoStore); } catch { }
            ApplyProxy(req);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static string _lastGoodBase = "";

        // v1.6: repo base URLs in try order: env override -> GitHubMirror.Expand
        // (direct -> last good -> prefix mirrors -> raw CDNs) -> last good first.
        public static List<string> RepoBases()
        {
            List<string> bases = new List<string>();
            string env = Environment.GetEnvironmentVariable("STEAMLAN_PRESETS_BASE");
            if (!string.IsNullOrEmpty(env))
            {
                bases.Add(env.Trim());
                return bases;
            }
            foreach (GitHubMirror.Candidate c in GitHubMirror.Expand(GitHubMirror.RepoRootUrl))
                if (!bases.Contains(c.Url)) bases.Add(c.Url);
            if (!GitHubMirror.DirectBlocked())
            {
                string gh = "https://github.com/fdvecbtwdh/SteamLAN/raw/main";
                if (!bases.Contains(gh)) bases.Add(gh);
            }
            return bases;
        }

        public static void SetLastGoodBase(string b)
        {
            if (!string.IsNullOrEmpty(b) && !IsLocal(b)) _lastGoodBase = b;
        }

        // Short label for the source shown in logs / UI header.
        public static string SourceLabel(string baseStr)
        {
            if (string.IsNullOrEmpty(baseStr)) return "";
            if (IsLocal(baseStr)) return "本地/自定义";
            try
            {
                string h = new Uri(baseStr).Host.ToLowerInvariant();
                if (h == "raw.githubusercontent.com" || h == "github.com") return "GitHub 直连";
                if (h == "gitlab.com" || h.EndsWith(".gitlab.com", StringComparison.Ordinal)) return "GitLab 直连";
                if (h.EndsWith(".jsdelivr.net", StringComparison.Ordinal) || h == "jsdelivr.net")
                    return GitHubMirror.CdnLabel(baseStr) + " 镜像";
                if (baseStr.IndexOf("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    baseStr.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) >= 0)
                    return h + " 镜像";
                return h;
            }
            catch { return baseStr; }
        }

        public static string FetchText(string baseStr, string rel)
        {
            // baseStr may point at the repo root (…/SteamLAN/main) or directly at its
            // presets folder (…/presets): try "<base>/presets/x" then "<base>/x".
            string rel2 = rel.StartsWith("presets/", StringComparison.OrdinalIgnoreCase) ? rel.Substring(8) : null;
            if (IsLocal(baseStr))
            {
                string p = Path.Combine(baseStr, rel.Replace('/', '\\'));
                if (File.Exists(p)) return File.ReadAllText(p, Encoding.UTF8);
                if (rel2 != null)
                {
                    string p2 = Path.Combine(baseStr, rel2.Replace('/', '\\'));
                    if (File.Exists(p2)) return File.ReadAllText(p2, Encoding.UTF8);
                }
                throw new Exception("本地找不到文件：" + p);
            }
            int tmo = GitHubMirror.IsMirrorBase(baseStr) ? 6000 : 12000;
            try
            {
                return HttpGetText(baseStr.TrimEnd('/') + "/" + rel, tmo);
            }
            catch (Exception ex)
            {
                if (rel2 == null) throw;
                try { return HttpGetText(baseStr.TrimEnd('/') + "/" + rel2, tmo); }
                catch { throw ex; }
            }
        }

        struct Entry { public string Id; public string File; }

        static List<Entry> ParseIndex(string json)
        {
            List<Entry> r = new List<Entry>();
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> d = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (d == null) throw new Exception("presets/index.json 格式错误");
            foreach (object o in JsonHelp.ListAt(d, "presets"))
            {
                Dictionary<string, object> od = o as Dictionary<string, object>;
                Entry e = new Entry();
                if (od != null)
                {
                    e.Id = JsonHelp.Str(od, "id") ?? "";
                    e.File = JsonHelp.Str(od, "file") ?? (e.Id.Length > 0 ? e.Id + ".json" : "");
                }
                else if (o != null)
                {
                    e.Id = o.ToString();
                    e.File = e.Id + ".json";
                }
                if (!string.IsNullOrEmpty(e.Id) && !string.IsNullOrEmpty(e.File)) r.Add(e);
            }
            return r;
        }

        static List<Preset> LoadFromBase(string baseStr)
        {
            List<Preset> list = new List<Preset>();
            string indexText = FetchText(baseStr, "presets/index.json");
            List<Entry> entries = ParseIndex(indexText);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            foreach (Entry e in entries)
            {
                string txt = FetchText(baseStr, "presets/" + e.File);
                Dictionary<string, object> d = ser.DeserializeObject(txt) as Dictionary<string, object>;
                if (d == null) throw new Exception("preset 文件格式错误：presets/" + e.File);
                Preset p = ParsePreset(d);
                if (string.IsNullOrEmpty(p.Id)) p.Id = e.Id;
                list.Add(p);
            }
            List<Preset> sorted = new List<Preset>();
            foreach (Preset p in list) if (p.IsSupported) sorted.Add(p);
            foreach (Preset p in list) if (!p.IsSupported) sorted.Add(p);
            return sorted;
        }

        // Returns the presets (supported first). On failure returns an empty list and sets error.
        public static List<Preset> Load(out string sourceUsed, out string error)
        {
            sourceUsed = null;
            error = null;
            List<string> bases = RepoBases();
            // same-session preference: try the base that worked last time first
            if (!string.IsNullOrEmpty(_lastGoodBase))
            {
                int k = bases.FindIndex(delegate(string x) { return string.Equals(x, _lastGoodBase, StringComparison.OrdinalIgnoreCase); });
                if (k > 0) { string t = bases[k]; bases.RemoveAt(k); bases.Insert(0, t); }
            }

            List<string> tried = new List<string>();
            foreach (string b in bases)
            {
                try
                {
                    List<Preset> list = LoadFromBase(b);
                    TryFlow.MergeDrafts(list);   // v1.9: local preset drafts (%APPDATA%\SteamLAN\presets)
                    sourceUsed = b;
                    SetLastGoodBase(b);
                    return list;
                }
                catch (Exception ex)
                {
                    tried.Add(SourceLabel(b) + "：" + GitHubMirror.ShortErr(ex.Message, 60));
                }
            }
            error = tried.Count == 0 ? "没有可用的兼容列表来源"
                : "没有可用的兼容列表来源（" + string.Join("；", tried.ToArray()) + "）";
            if (error.Length > 260) error = error.Substring(0, 260) + "…";
            return new List<Preset>();
        }

        public static Preset ParsePresetPublic(Dictionary<string, object> d) { return ParsePreset(d); }

        static Preset ParsePreset(Dictionary<string, object> d)
        {
            Preset p = new Preset();
            p.Id = JsonHelp.Str(d, "id") ?? "";
            p.Name = JsonHelp.Str(d, "name") ?? p.Id;
            p.AppId = JsonHelp.Str(d, "appid") ?? "";
            p.Status = JsonHelp.Str(d, "status") ?? "supported";
            p.GameExe = JsonHelp.Str(d, "game_exe") ?? "";
            p.Version = JsonHelp.Str(d, "version") ?? "";
            p.Summary = JsonHelp.Str(d, "summary") ?? "";
            p.GameFiles = JsonHelp.StrListAt(d, "game_files");
            p.Dlc = JsonHelp.StrListAt(d, "dlc");
            object dlcAll;
            if (d != null && d.TryGetValue("dlc_unlock_all", out dlcAll) && dlcAll != null)
            {
                if (dlcAll is bool) { p.DlcUnlockAll = (bool)dlcAll; p.DlcUnlockAllSet = true; }
                else
                {
                    string sv = dlcAll.ToString().Trim().ToLowerInvariant();
                    if (sv == "1" || sv == "true") { p.DlcUnlockAll = true; p.DlcUnlockAllSet = true; }
                    else if (sv == "0" || sv == "false") { p.DlcUnlockAll = false; p.DlcUnlockAllSet = true; }
                }
            }
            foreach (object co in JsonHelp.ListAt(d, "components"))
            {
                Dictionary<string, object> cd = co as Dictionary<string, object>;
                if (cd == null) continue;
                ComponentDef c = new ComponentDef();
                c.Id = JsonHelp.Str(cd, "id") ?? "";
                c.Name = JsonHelp.Str(cd, "name") ?? c.Id;
                c.Description = JsonHelp.Str(cd, "description") ?? "";
                c.Version = JsonHelp.Str(cd, "version") ?? "";
                c.Url = JsonHelp.Str(cd, "url") ?? "";
                c.Sha256 = JsonHelp.Str(cd, "sha256") ?? "";
                c.Size = JsonHelp.Long(cd, "size");
                c.InstalledIf = JsonHelp.StrListAt(cd, "installed_if");
                c.Author = JsonHelp.Str(cd, "author") ?? "";
                c.Page = JsonHelp.Str(cd, "page") ?? "";
                c.Details = JsonHelp.Str(cd, "details") ?? "";
                c.Kind = JsonHelp.Str(cd, "kind") ?? "";
                c.Requires = JsonHelp.StrListAt(cd, "requires");
                c.TargetDir = (JsonHelp.Str(cd, "target_dir") ?? "").Replace('\\', '/').Trim('/');
                Dictionary<string, object> nx = JsonHelp.DictAt(cd, "nexus");
                if (nx != null)
                {
                    NexusConfig nc = new NexusConfig();
                    nc.Game = (JsonHelp.Str(nx, "game") ?? "").Trim();
                    nc.ModId = (int)JsonHelp.Long(nx, "mod_id");
                    nc.FileId = (int)JsonHelp.Long(nx, "file_id");
                    nc.Expect = JsonHelp.StrListAt(nx, "expect");
                    foreach (object o in JsonHelp.ListAt(nx, "remap"))
                    {
                        Dictionary<string, object> r = o as Dictionary<string, object>;
                        if (r == null) continue;
                        FileMap fm = new FileMap();
                        fm.From = JsonHelp.Str(r, "from") ?? "";
                        fm.To = JsonHelp.Str(r, "to") ?? "";
                        if (fm.From.Length > 0 && fm.To.Length > 0) nc.Remap.Add(fm);
                    }
                    foreach (object o in JsonHelp.ListAt(nx, "backup"))
                    {
                        Dictionary<string, object> b = o as Dictionary<string, object>;
                        if (b == null) continue;
                        BackupRule br = new BackupRule();
                        br.File = JsonHelp.Str(b, "file") ?? "";
                        br.To = JsonHelp.Str(b, "to") ?? "";
                        if (br.File.Length > 0 && br.To.Length > 0) nc.Backup.Add(br);
                    }
                    Dictionary<string, object> nu = JsonHelp.DictAt(nx, "uninstall");
                    if (nu != null)
                    {
                        foreach (object o in JsonHelp.ListAt(nu, "restore"))
                        {
                            Dictionary<string, object> r = o as Dictionary<string, object>;
                            if (r == null) continue;
                            RestoreRule rr = new RestoreRule();
                            rr.From = JsonHelp.Str(r, "from") ?? "";
                            rr.To = JsonHelp.Str(r, "to") ?? "";
                            if (rr.From.Length > 0 && rr.To.Length > 0) nc.Restore.Add(rr);
                        }
                        nc.Remove = JsonHelp.StrListAt(nu, "remove");
                    }
                    if (nc.Game.Length > 0 && nc.ModId > 0) c.Nexus = nc;
                }
                Dictionary<string, object> up = JsonHelp.DictAt(cd, "upstream");
                if (up != null)
                {
                    UpstreamConfig uc = new UpstreamConfig();
                    uc.Type = (JsonHelp.Str(up, "type") ?? "github-release").Trim();
                    uc.Repo = (JsonHelp.Str(up, "repo") ?? "").Trim().Trim('/');
                    uc.Asset = (JsonHelp.Str(up, "asset") ?? "").Trim();
                    if (up.ContainsKey("sums")) uc.Sums = (JsonHelp.Str(up, "sums") ?? "").Trim();
                    uc.Expect = JsonHelp.StrListAt(up, "expect");
                    foreach (object o in JsonHelp.ListAt(up, "remap"))
                    {
                        Dictionary<string, object> r = o as Dictionary<string, object>;
                        if (r == null) continue;
                        FileMap fm = new FileMap();
                        fm.From = JsonHelp.Str(r, "from") ?? "";
                        fm.To = JsonHelp.Str(r, "to") ?? "";
                        if (fm.From.Length > 0 && fm.To.Length > 0) uc.Remap.Add(fm);
                    }
                    foreach (object o in JsonHelp.ListAt(up, "backup"))
                    {
                        Dictionary<string, object> b = o as Dictionary<string, object>;
                        if (b == null) continue;
                        BackupRule br = new BackupRule();
                        br.File = JsonHelp.Str(b, "file") ?? "";
                        br.To = JsonHelp.Str(b, "to") ?? "";
                        if (br.File.Length > 0 && br.To.Length > 0) uc.Backup.Add(br);
                    }
                    Dictionary<string, object> uu = JsonHelp.DictAt(up, "uninstall");
                    if (uu != null)
                    {
                        foreach (object o in JsonHelp.ListAt(uu, "restore"))
                        {
                            Dictionary<string, object> r = o as Dictionary<string, object>;
                            if (r == null) continue;
                            RestoreRule rr = new RestoreRule();
                            rr.From = JsonHelp.Str(r, "from") ?? "";
                            rr.To = JsonHelp.Str(r, "to") ?? "";
                            if (rr.From.Length > 0 && rr.To.Length > 0) uc.Restore.Add(rr);
                        }
                        uc.Remove = JsonHelp.StrListAt(uu, "remove");
                    }
                    if (string.Equals(uc.Type, "github-release", StringComparison.OrdinalIgnoreCase) &&
                        uc.Repo.IndexOf('/') > 0 && uc.Asset.Length > 0)
                        c.Upstream = uc;
                }
                if (c.Id.Length > 0) p.Components.Add(c);
            }
            return p;
        }

        // component asset url, possibly overridden by STEAMLAN_ASSETS_BASE
        public static string ResolveAssetUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            string ab = Environment.GetEnvironmentVariable("STEAMLAN_ASSETS_BASE");
            if (string.IsNullOrEmpty(ab)) return url;
            ab = ab.Trim();
            string name = AssetFileName(url);
            if (IsLocal(ab)) return Path.Combine(ab, name);
            return ab.TrimEnd('/') + "/" + name;
        }

        public static string AssetFileName(string url)
        {
            string u = url;
            int q = u.IndexOf('?');
            if (q >= 0) u = u.Substring(0, q);
            u = u.TrimEnd('/');
            int i = u.LastIndexOf('/');
            if (i >= 0) u = u.Substring(i + 1);
            try { u = Uri.UnescapeDataString(u); } catch { }
            return u;
        }

        public static string LastDownloadSource = "";

        static void DownloadOne(string url, string destPath, long expectedSize, int timeoutMs, Action<long, long> progress)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent();
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = 60000;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.None;
            try { req.CachePolicy = new System.Net.Cache.HttpRequestCachePolicy(System.Net.Cache.HttpRequestCacheLevel.NoCacheNoStore); } catch { }
            ApplyProxy(req);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                long total = resp.ContentLength;
                if (total <= 0) total = expectedSize;
                using (Stream s = resp.GetResponseStream())
                using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    long done = 0;
                    int lastPct = -1;
                    while (true)
                    {
                        int n = s.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        fs.Write(buf, 0, n);
                        done += n;
                        if (progress != null)
                        {
                            int pct = total > 0 ? (int)(done * 100 / total) : 0;
                            if (pct != lastPct) { lastPct = pct; progress(done, total); }
                        }
                    }
                    if (progress != null) progress(done, total > 0 ? total : done);
                }
            }
        }

        // download to file with progress callback (done, total; total may be 0 if unknown).
        // v1.6: GitHub URLs go through GitHubMirror (direct -> mirrors); size (and the
        // optional sha256) are verified per candidate so a bad/error-page mirror response
        // falls through to the next source.
        public static void DownloadToFile(string url, string destPath, long expectedSize, Action<long, long> progress)
        {
            DownloadToFile(url, destPath, expectedSize, null, progress);
        }

        public static void DownloadToFile(string url, string destPath, long expectedSize, string expectedSha256, Action<long, long> progress)
        {
            if (IsLocal(url))
            {
                if (!File.Exists(url)) throw new Exception("本地找不到组件文件：" + url);
                long len = new FileInfo(url).Length;
                File.Copy(url, destPath, true);
                LastDownloadSource = "本地";
                if (progress != null) progress(len, len);
                return;
            }
            List<GitHubMirror.Candidate> cands = GitHubMirror.Expand(url);
            List<string> tried = new List<string>();
            for (int i = 0; i < cands.Count; i++)
            {
                GitHubMirror.Candidate c = cands[i];
                try
                {
                    DownloadOne(c.Url, destPath, expectedSize, c.Direct ? 30000 : 8000, progress);
                    if (expectedSize > 0)
                    {
                        long actual = new FileInfo(destPath).Length;
                        if (actual != expectedSize)
                            throw new Exception("大小不符（期望 " + expectedSize + "，实际 " + actual + "）");
                    }
                    if (!string.IsNullOrEmpty(expectedSha256))
                    {
                        string sha = Core.Sha256Hex(destPath);
                        if (!string.Equals(sha, expectedSha256, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("sha256 不一致");
                    }
                    GitHubMirror.MarkGood(c);
                    LastDownloadSource = c.Label;
                    return;
                }
                catch (Exception ex)
                {
                    tried.Add(c.Label + "：" + GitHubMirror.ShortErr(ex.Message, 50));
                    try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
                }
            }
            if (tried.Count == 0) tried.Add("直连：无可用下载源");
            throw new Exception("下载失败（" + string.Join("；", tried.ToArray()) + "）");
        }
    }

    // ------------------------------------------------ component manifest
    class FileMap
    {
        public string From;
        public string To;
    }

    class GenFile
    {
        public string To;
        public string Template;
    }

    class BackupRule
    {
        public string File;
        public string To;
    }

    class RestoreRule
    {
        public string From;
        public string To;
    }

    class ComponentManifest
    {
        public string Id = "";
        public string Name = "";
        public string Version = "";
        public string Game = "";
        public string Source = "";        // v1.4: "github" (our zip + manifest) or "nexus" (upstream zip)
        public List<string> Requires = new List<string>();
        public List<FileMap> Files = new List<FileMap>();
        public List<GenFile> Generate = new List<GenFile>();
        public List<BackupRule> Backup = new List<BackupRule>();
        public List<RestoreRule> Restore = new List<RestoreRule>();
        public List<string> Remove = new List<string>();
        public Dictionary<string, string> InstalledFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // v1.7: runtime-only sub-directory prefix (preset component target_dir); not serialized itself.
        public string Prefix = "";

        public static ComponentManifest FromJson(string json)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> d = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (d == null) throw new Exception("manifest.json 格式错误");
            ComponentManifest m = new ComponentManifest();
            m.Id = JsonHelp.Str(d, "id") ?? "";
            m.Name = JsonHelp.Str(d, "name") ?? m.Id;
            m.Version = JsonHelp.Str(d, "version") ?? "";
            m.Game = JsonHelp.Str(d, "game") ?? "";
            m.Source = JsonHelp.Str(d, "source") ?? "";
            m.Requires = JsonHelp.StrListAt(d, "requires");
            foreach (object o in JsonHelp.ListAt(d, "files"))
            {
                Dictionary<string, object> f = o as Dictionary<string, object>;
                if (f == null) continue;
                FileMap fm = new FileMap();
                fm.From = JsonHelp.Str(f, "from") ?? "";
                fm.To = JsonHelp.Str(f, "to") ?? "";
                if (fm.From.Length > 0 && fm.To.Length > 0) m.Files.Add(fm);
            }
            foreach (object o in JsonHelp.ListAt(d, "generate"))
            {
                Dictionary<string, object> g = o as Dictionary<string, object>;
                if (g == null) continue;
                GenFile gm = new GenFile();
                gm.To = JsonHelp.Str(g, "to") ?? "";
                gm.Template = JsonHelp.Str(g, "template") ?? "";
                if (gm.To.Length > 0) m.Generate.Add(gm);
            }
            foreach (object o in JsonHelp.ListAt(d, "backup"))
            {
                Dictionary<string, object> b = o as Dictionary<string, object>;
                if (b == null) continue;
                BackupRule br = new BackupRule();
                br.File = JsonHelp.Str(b, "file") ?? "";
                br.To = JsonHelp.Str(b, "to") ?? "";
                if (br.File.Length > 0 && br.To.Length > 0) m.Backup.Add(br);
            }
            Dictionary<string, object> ud = JsonHelp.DictAt(d, "uninstall");
            if (ud != null)
            {
                foreach (object o in JsonHelp.ListAt(ud, "restore"))
                {
                    Dictionary<string, object> r = o as Dictionary<string, object>;
                    if (r == null) continue;
                    RestoreRule rr = new RestoreRule();
                    rr.From = JsonHelp.Str(r, "from") ?? "";
                    rr.To = JsonHelp.Str(r, "to") ?? "";
                    if (rr.From.Length > 0 && rr.To.Length > 0) m.Restore.Add(rr);
                }
                m.Remove = JsonHelp.StrListAt(ud, "remove");
            }
            Dictionary<string, object> inst = JsonHelp.DictAt(d, "installed_files");
            if (inst != null)
                foreach (KeyValuePair<string, object> kv in inst)
                    m.InstalledFiles[kv.Key] = kv.Value == null ? "" : kv.Value.ToString();
            return m;
        }

        public string ToJson()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["schema"] = 1;
            d["id"] = Id;
            d["name"] = Name;
            d["version"] = Version;
            d["game"] = Game;
            if (!string.IsNullOrEmpty(Source)) d["source"] = Source;
            d["requires"] = Requires.ToArray();
            List<object> files = new List<object>();
            foreach (FileMap f in Files)
            {
                Dictionary<string, string> x = new Dictionary<string, string>();
                x["from"] = f.From; x["to"] = f.To; files.Add(x);
            }
            d["files"] = files;
            List<object> gen = new List<object>();
            foreach (GenFile g in Generate)
            {
                Dictionary<string, string> x = new Dictionary<string, string>();
                x["to"] = g.To; x["template"] = g.Template; gen.Add(x);
            }
            d["generate"] = gen;
            List<object> bak = new List<object>();
            foreach (BackupRule b in Backup)
            {
                Dictionary<string, string> x = new Dictionary<string, string>();
                x["file"] = b.File; x["to"] = b.To; bak.Add(x);
            }
            d["backup"] = bak;
            Dictionary<string, object> un = new Dictionary<string, object>();
            List<object> rst = new List<object>();
            foreach (RestoreRule r in Restore)
            {
                Dictionary<string, string> x = new Dictionary<string, string>();
                x["from"] = r.From; x["to"] = r.To; rst.Add(x);
            }
            un["restore"] = rst;
            un["remove"] = Remove.ToArray();
            d["uninstall"] = un;
            Dictionary<string, string> inf = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in InstalledFiles) inf[kv.Key] = kv.Value;
            d["installed_files"] = inf;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(d);
        }
    }

    // ---------------------------------------------------------------- core
    class GameItem
    {
        public string AppId = "";
        public string Name = "";
        public string Dir = "";
        public Preset Preset;
        public bool Custom;
        public bool Planned;
    }

    class RadminInfo
    {
        public bool Installed;
        public string ProductName = "";
        public string Version = "";      // e.g. 2.1.2 (from "Radmin VPN 2.1.2")
        public string Build = "";        // e.g. 2.1.4952.2 (DisplayVersion / file version)
        public string InstallDir = "";
        public string ExePath = "";       // Radmin VPN main exe (RvRvpnGui.exe) when found
        public bool Running;              // Radmin VPN GUI process running (RvRvpnGui / Radmin VPN)
        public bool FromRegistry;
        public bool DirOk;
        public bool Service;
        public bool Adapter;
        public string Evidence = "";

        public string VersionText()
        {
            if (!string.IsNullOrEmpty(Version) && !string.IsNullOrEmpty(Build) &&
                !string.Equals(Version, Build, StringComparison.OrdinalIgnoreCase))
                return Version + "（" + Build + "）";
            if (!string.IsNullOrEmpty(Version)) return Version;
            return Build;
        }
    }

    class RadminOutcome
    {
        public string InstallerPath = "";
        public string UsedUrl = "";
        public bool UsedMirror;
        public int ExitCode;
        public string LogPath = "";
        public RadminInfo After;
    }

    static class Core
    {
        public const string Version = "2.7";
        public const string InfoName = "SteamLAN_安装信息.txt";
        public const string RadminServiceName = "RvControlSvc";

        public static string ExePath()
        {
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        // v1.4 auto-update: the old exe is renamed to "<exe>.old" while the new
        // one takes its place; the new process deletes the leftover on startup.
        // A named mutex serialises cleanup vs. another instance's self-update so a
        // freshly started instance can never delete the ".old" it needs to roll back.
        public static Mutex SelfUpdateMutex()
        {
            try { return new Mutex(false, "SteamLAN_Manager_SelfUpdate"); }
            catch { return null; }
        }

        public static void CleanupOldExe()
        {
            Mutex mx = SelfUpdateMutex();
            bool owned = false;
            try
            {
                if (mx != null)
                {
                    try { owned = mx.WaitOne(3000); }
                    catch (AbandonedMutexException) { owned = true; }
                    if (!owned) return; // another instance is updating right now; leave its files alone
                }
                string p = ExePath();
                string old = p + ".old";
                if (!File.Exists(p))
                {
                    // interrupted swap: the leftover .old is the only working exe
                    if (File.Exists(old)) { try { File.Move(old, p); } catch { } }
                    return;
                }
                if (File.Exists(old)) File.Delete(old);
                string fresh = p + ".new";
                if (File.Exists(fresh)) File.Delete(fresh);
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir))
                {
                    foreach (string f in Directory.GetFiles(dir, Path.GetFileName(p) + ".old-*"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (owned) { try { mx.ReleaseMutex(); } catch { } }
                if (mx != null) { try { mx.Dispose(); } catch { } }
            }
        }

        // Extract a zip while refusing entries that would land outside destDir
        // (zip-slip: "..", absolute paths, drive letters).
        public static void ExtractZipSafe(string zipPath, string destDir)
        {
            string root = Path.GetFullPath(destDir);
            Directory.CreateDirectory(root);
            using (ZipArchive za = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    string name = e.FullName ?? "";
                    if (name.Length == 0) continue;
                    string full = SafePath(root, name);
                    if (name.EndsWith("/") || name.EndsWith("\\") || e.Name.Length == 0)
                    {
                        Directory.CreateDirectory(full);
                        continue;
                    }
                    string dd = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dd)) Directory.CreateDirectory(dd);
                    e.ExtractToFile(full, true);
                }
            }
        }

        public static string DefaultNick()
        {
            string n = Environment.GetEnvironmentVariable("STEAMLAN_NICK");
            if (!string.IsNullOrEmpty(n)) n = n.Trim();
            if (string.IsNullOrEmpty(n)) n = Environment.UserName;
            if (string.IsNullOrEmpty(n)) n = "Player";
            n = string.Join(" ", n.Split(new char[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
            if (n.Length == 0) n = "Player";
            return n;
        }

        // ------------------------------------------------------ Radmin VPN
        // Detection is deliberately redundant: uninstall registry entry (HKLM 64/32
        // + HKCU), install directory with the app exe, service RvControlSvc and the
        // "Famatech Radmin VPN Ethernet Adapter" network class entry.  Installed =
        // registry entry OR app exe present; the rest is shown as extra evidence.
        public static string DefaultRadminDir()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (string.IsNullOrEmpty(pf)) pf = @"C:\Program Files";
            return Path.Combine(pf, "Radmin VPN");
        }

        // Main Radmin VPN GUI executable (FileDescription "Radmin VPN", process RvRvpnGui).
        // Radmin.exe is the separate Radmin Viewer 3, so it is only a last resort.
        public static string FindRadminExe(string installDir)
        {
            List<string> dirs = new List<string>();
            AddRoot(dirs, installDir);
            AddRoot(dirs, DefaultRadminDir());
            try { AddRoot(dirs, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Radmin VPN")); } catch { }
            string[] names = new string[] { "RvRvpnGui.exe", "Radmin VPN.exe", "RadminVPN.exe", "RvGuiStarter.exe" };
            foreach (string d in dirs)
            {
                foreach (string n in names)
                {
                    try
                    {
                        string p = Path.Combine(d, n);
                        if (File.Exists(p)) return p;
                    }
                    catch { }
                }
            }
            return "";
        }

        static bool IsRadminProcessRunning()
        {
            string[] names = new string[] { "RvRvpnGui", "Radmin VPN", "RadminVPN" };
            foreach (string n in names)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(n);
                    if (ps != null && ps.Length > 0) return true;
                }
                catch { }
            }
            return false;
        }

        static bool RadminDirHasExe(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                if (!Directory.Exists(dir)) return false;
                if (File.Exists(Path.Combine(dir, "RvRvpnGui.exe"))) return true;
                if (File.Exists(Path.Combine(dir, "Radmin.exe"))) return true;
                if (File.Exists(Path.Combine(dir, "RvControlSvc.exe"))) return true;
                return false;
            }
            catch { return false; }
        }

        public static RadminInfo DetectRadmin() { return DetectRadminInternal(true); }
        public static RadminInfo DetectRadminRaw() { return DetectRadminInternal(false); }

        static RadminInfo DetectRadminInternal(bool useEnv)
        {
            RadminInfo info = new RadminInfo();
            string force = useEnv ? Environment.GetEnvironmentVariable("STEAMLAN_RADMIN_STATE") : null;
            if (!string.IsNullOrEmpty(force) && force.Trim().ToLowerInvariant() == "notinstalled")
            {
                info.Installed = false;
                info.Evidence = "forced by STEAMLAN_RADMIN_STATE=notinstalled";
                return info;
            }

            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + RadminServiceName))
                    info.Service = k != null;
            }
            catch { }
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                    {
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey sk = cls.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    object dd = sk.GetValue("DriverDesc");
                                    if (dd != null && dd.ToString().IndexOf("Radmin VPN", StringComparison.OrdinalIgnoreCase) >= 0)
                                    { info.Adapter = true; break; }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            List<KeyValuePair<RegistryKey, string>> roots = new List<KeyValuePair<RegistryKey, string>>();
            roots.Add(new KeyValuePair<RegistryKey, string>(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"));
            roots.Add(new KeyValuePair<RegistryKey, string>(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"));
            roots.Add(new KeyValuePair<RegistryKey, string>(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"));
            string bestName = null, bestVer = null, bestBuild = null, bestDir = null;
            int bestScore = -1;
            foreach (KeyValuePair<RegistryKey, string> root in roots)
            {
                try
                {
                    using (RegistryKey k = root.Key.OpenSubKey(root.Value))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey sk = k.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    object dno = sk.GetValue("DisplayName");
                                    string name = dno == null ? "" : dno.ToString().Trim();
                                    if (!Regex.IsMatch(name, @"^Radmin VPN(\s|$)", RegexOptions.IgnoreCase)) continue;
                                    object dvo = sk.GetValue("DisplayVersion");
                                    string ver = dvo == null ? "" : dvo.ToString().Trim();
                                    object lco = sk.GetValue("InstallLocation");
                                    string loc = lco == null ? "" : lco.ToString().Trim().Trim('"');
                                    string shortVer = Regex.Replace(name, @"^Radmin VPN\s*", "", RegexOptions.IgnoreCase).Trim();
                                    int score = 1;
                                    if (!string.IsNullOrEmpty(loc)) score += 2;
                                    if (!string.IsNullOrEmpty(ver)) score += 1;
                                    if (root.Key == Registry.LocalMachine) score += 2;
                                    if (score > bestScore)
                                    {
                                        bestScore = score; bestName = name; bestVer = shortVer; bestBuild = ver; bestDir = loc;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            List<string> candidates = new List<string>();
            AddRoot(candidates, bestDir);
            AddRoot(candidates, DefaultRadminDir());
            try { AddRoot(candidates, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Radmin VPN")); } catch { }
            try { AddRoot(candidates, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Radmin VPN")); } catch { }
            string foundDir = null;
            foreach (string c in candidates)
                if (RadminDirHasExe(c)) { foundDir = c; break; }

            info.FromRegistry = bestScore >= 0;
            info.DirOk = foundDir != null;
            info.Installed = info.FromRegistry || info.DirOk;
            info.ProductName = bestName ?? "";
            info.Version = bestVer ?? "";
            info.Build = bestBuild ?? "";
            info.InstallDir = foundDir ?? (bestDir ?? "");
            if (info.Installed && string.IsNullOrEmpty(info.Version) && info.DirOk)
            {
                try
                {
                    string exe = Path.Combine(foundDir, "RvRvpnGui.exe");
                    if (File.Exists(exe))
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exe);
                        info.Version = (fvi.ProductVersion ?? "").Trim();
                        info.Build = (fvi.FileVersion ?? "").Trim();
                    }
                }
                catch { }
            }
            info.ExePath = FindRadminExe(info.InstallDir);
            info.Running = IsRadminProcessRunning();
            return info;
        }

        public static string RadminStatusLine(RadminInfo r)
        {
            if (r == null) r = new RadminInfo();
            return "[radmin] installed=" + (r.Installed ? "1" : "0") +
                   " running=" + (r.Running ? "1" : "0") +
                   " version=" + (r.Version ?? "") +
                   " build=" + (r.Build ?? "") +
                   " dir=" + (r.InstallDir ?? "") +
                   " exe=" + (r.ExePath ?? "") +
                   " from_registry=" + (r.FromRegistry ? "1" : "0") +
                   " dir_ok=" + (r.DirOk ? "1" : "0") +
                   " service=" + (r.Service ? "1" : "0") +
                   " adapter=" + (r.Adapter ? "1" : "0") +
                   (string.IsNullOrEmpty(r.Evidence) ? "" : " note=" + r.Evidence);
        }

        // Quote one argument for a Windows command line (Win32 backslash/quote rules:
        // backslashes before a quote (or before the closing quote) are doubled).
        static string QuoteWinArg(string s)
        {
            s = s ?? "";
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int bs = 0;
            foreach (char c in s)
            {
                if (c == '\\') { bs++; }
                else if (c == '"')
                {
                    sb.Append('\\', bs * 2 + 1);
                    sb.Append('"');
                    bs = 0;
                }
                else
                {
                    if (bs > 0) { sb.Append('\\', bs); bs = 0; }
                    sb.Append(c);
                }
            }
            if (bs > 0) sb.Append('\\', bs * 2);
            sb.Append('"');
            return sb.ToString();
        }

        // Download the installer (official URL first, then the GitHub Release mirror),
        // verifying size + sha256 before returning.  Throws with a Chinese message.
        public static void DownloadRadminInstaller(ToolDef tool, string destPath, Action<int, string> report, out string usedUrl, out bool usedMirror)
        {
            usedUrl = null;
            usedMirror = false;
            if (tool == null) throw new Exception("缺少 Radmin VPN 工具数据（presets/tools.json）。");
            string official = ToolClient.UrlOf(tool, false);
            string mirror = ToolClient.UrlOf(tool, true);
            List<string> urls = new List<string>();
            if (!string.IsNullOrEmpty(official)) urls.Add(official);
            if (!string.IsNullOrEmpty(mirror) && !ListHas(urls, mirror)) urls.Add(mirror);
            if (urls.Count == 0) throw new Exception("presets/tools.json 里 radmin-vpn 缺少下载地址（url / mirror_url）。");
            string lastErr = null;
            for (int i = 0; i < urls.Count; i++)
            {
                string url = urls[i];
                bool isMirror = i > 0 || (urls.Count == 1 && string.Equals(url, mirror, StringComparison.OrdinalIgnoreCase) &&
                                          !string.Equals(url, official, StringComparison.OrdinalIgnoreCase));
                string label = isMirror ? "GitHub 镜像" : "官网";
                try
                {
                    int p0 = isMirror ? 34 : 2;
                    int p1 = isMirror ? 70 : 34;
                    if (i > 0) Report(report, 32, "官网下载失败，改用 GitHub 镜像重试…");
                    string from = "从" + (isMirror ? " " : "") + label;
                    Report(report, p0, "正在" + from + "下载 Radmin VPN" + (tool.Size > 0 ? "（" + SizeText(tool.Size) + "）" : "") + "…");
                    int lastP = -1;
                    PresetClient.DownloadToFile(url, destPath, tool.Size, tool.Sha256, delegate(long done, long total)
                    {
                        if (total <= 0) total = tool.Size;
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        int pp = p0 + (int)(pct * (p1 - p0) / 100.0);
                        if (pp != lastP) { lastP = pp; Report(report, pp, "正在" + from + "下载 Radmin VPN " + pct + "%"); }
                    });
                    Report(report, 72, "校验安装包大小与 sha256…");
                    long actualSize = 0;
                    try { actualSize = new FileInfo(destPath).Length; } catch { }
                    if (tool.Size > 0 && actualSize != tool.Size)
                        throw new Exception("大小不符（期望 " + tool.Size + "，实际 " + actualSize + "）");
                    if (!string.IsNullOrEmpty(tool.Sha256))
                    {
                        string sha = Sha256Hex(destPath);
                        if (!string.Equals(sha, tool.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("sha256 不一致（期望 " + tool.Sha256 + "，实际 " + sha + "）");
                    }
                    usedUrl = url;
                    usedMirror = isMirror;
                    Report(report, 74, "安装包校验通过（来源：" + label + "）");
                    return;
                }
                catch (Exception ex)
                {
                    lastErr = label + "：" + ex.Message;
                    try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
                }
            }
            throw new Exception("下载 Radmin VPN 安装包失败（官网与镜像都失败）：" + lastErr);
        }

        // Start the Inno Setup installer.  silent=true → /VERYSILENT /SUPPRESSMSGBOXES
        // /NORESTART /SP- /DIR="<dir>" /LOG="<log>"; silent=false → interactive wizard
        // with only /LOG=.  runas raises the UAC prompt (Program Files + service/driver).
        public static int RunRadminInstaller(string exePath, string dir, bool silent, string logPath)
        {
            string args = "";
            if (silent) args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-";
            if (!string.IsNullOrEmpty(dir)) args += (args.Length > 0 ? " " : "") + "/DIR=" + QuoteWinArg(dir);
            if (!string.IsNullOrEmpty(logPath))
            {
                try { string ld = Path.GetDirectoryName(logPath); if (!string.IsNullOrEmpty(ld)) Directory.CreateDirectory(ld); } catch { }
                args += (args.Length > 0 ? " " : "") + "/LOG=" + QuoteWinArg(logPath);
            }
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exePath;
            psi.Arguments = args;
            psi.UseShellExecute = true;
            string ne = Environment.GetEnvironmentVariable("STEAMLAN_RADMIN_NO_ELEVATE");
            if (string.IsNullOrEmpty(ne) || ne.Trim() != "1") psi.Verb = "runas";
            try
            {
                using (Process p = Process.Start(psi))
                {
                    if (p == null) throw new Exception("无法启动安装器：" + exePath);
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                    throw new Exception("已取消管理员授权（UAC），未安装 Radmin VPN。");
                throw new Exception("启动安装器失败：" + ex.Message);
            }
        }

        static string RadminExitMessage(int rc, string logPath)
        {
            string why;
            switch (rc)
            {
                case 1: why = "安装器初始化失败"; break;
                case 2: case 5: why = "安装被取消"; break;
                case 3: why = "准备安装时出现致命错误"; break;
                case 4: why = "安装过程中出现致命错误"; break;
                case 6: why = "安装器被强制终止"; break;
                case 7: why = "安装无法继续（准备阶段检查未通过）"; break;
                case 8: why = "安装无法继续（需要重启系统后再装）"; break;
                case 1602: why = "安装被取消"; break;
                case 1603: why = "安装失败（MSI 1603：可能版本冲突或权限不足）"; break;
                default: why = "安装失败"; break;
            }
            string s = "Radmin VPN " + why + "（退出码 " + rc + "）";
            if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath)) s += "；安装日志：" + logPath;
            return s;
        }

        // Download + verify + silent install.  Throws on any failure; returns the
        // re-detected status on success.  Temp exe is removed on success; on failure
        // the temp dir (exe + log) is kept so the log path in the error stays valid.
        public static RadminOutcome InstallRadmin(ToolDef tool, string targetDir, bool silent, Action<int, string> report)
        {
            if (tool == null) throw new Exception("缺少 Radmin VPN 工具数据（presets/tools.json）。");
            if (string.IsNullOrEmpty(targetDir) || targetDir.Trim().Length == 0) throw new Exception("没有选择 Radmin VPN 的安装目录。");
            string raw = targetDir.Trim().Trim('"');
            string full;
            try { full = Path.GetFullPath(raw); } catch { throw new Exception("安装目录不是有效的路径：" + targetDir); }
            full = full.TrimEnd('\\');
            if (full.Length == 0) throw new Exception("安装目录无效：" + targetDir);
            string root = null;
            try { root = Path.GetPathRoot(full); } catch { }
            if (!string.IsNullOrEmpty(root) && string.Equals(full, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new Exception("不能安装到磁盘根目录，请选择一个子目录：" + full);

            string tmp = Path.Combine(Path.GetTempPath(), "SteamLAN_radmin_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            string exeName = ToolClient.AssetName(tool.Url);
            if (string.IsNullOrEmpty(exeName)) exeName = "Radmin_VPN_Setup.exe";
            string exePath = Path.Combine(tmp, exeName);
            string logPath = Path.Combine(tmp, "radmin-install.log");
            RadminOutcome res = new RadminOutcome();
            res.InstallerPath = exePath;
            res.LogPath = logPath;
            bool ok = false;
            try
            {
                Report(report, 1, "准备下载 Radmin VPN…");
                DownloadRadminInstaller(tool, exePath, report, out res.UsedUrl, out res.UsedMirror);
                if (silent)
                {
                    Report(report, 76, "下载并校验完成，正在静默安装到 " + full + "（如弹出 UAC 确认请点「是」）…");
                    res.ExitCode = RunRadminInstaller(exePath, full, true, logPath);
                    if (res.ExitCode != 0) throw new Exception(RadminExitMessage(res.ExitCode, logPath));
                    Report(report, 92, "安装器完成，正在重新检测 Radmin VPN…");
                }
                RadminInfo after = DetectRadminRaw();
                res.After = after;
                if (!after.Installed)
                    throw new Exception("安装器已结束（退出码 " + res.ExitCode + "），但没有检测到 Radmin VPN" +
                                        (File.Exists(logPath) ? "；安装日志：" + logPath : "。"));
                Report(report, 100, "Radmin VPN 已安装：" + after.VersionText() +
                                    (string.IsNullOrEmpty(after.InstallDir) ? "" : "（" + after.InstallDir + "）"));
                ok = true;
                return res;
            }
            finally
            {
                if (ok) DeleteDirRetry(tmp);
            }
        }

        // Manual path: download + verify, then open the interactive Inno wizard
        // (runas) and wait for it.  Download failures throw (caller opens the
        // official download page); installer exit codes are returned in res.ExitCode.
        public static RadminOutcome ManualInstallRadmin(ToolDef tool, Action<int, string> report)
        {
            if (tool == null) throw new Exception("缺少 Radmin VPN 工具数据（presets/tools.json）。");
            string tmp = Path.Combine(Path.GetTempPath(), "SteamLAN_radmin_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            string exeName = ToolClient.AssetName(tool.Url);
            if (string.IsNullOrEmpty(exeName)) exeName = "Radmin_VPN_Setup.exe";
            string exePath = Path.Combine(tmp, exeName);
            string logPath = Path.Combine(tmp, "radmin-install.log");
            RadminOutcome res = new RadminOutcome();
            res.InstallerPath = exePath;
            res.LogPath = logPath;
            try
            {
                Report(report, 1, "准备下载 Radmin VPN…");
                DownloadRadminInstaller(tool, exePath, delegate(int p, string msg) { Report(report, p * 74 / 100, msg); }, out res.UsedUrl, out res.UsedMirror);
                Report(report, 76, "下载完成，正在打开 Radmin VPN 安装向导（如弹出 UAC 请点「是」，在向导里完成安装）…");
                res.ExitCode = RunRadminInstaller(exePath, null, false, logPath);
                Report(report, 92, "安装向导已关闭，正在重新检测 Radmin VPN…");
                res.After = DetectRadminRaw();
                if (res.After.Installed)
                {
                    Report(report, 100, "Radmin VPN 已安装：" + res.After.VersionText());
                    DeleteDirRetry(tmp);
                }
                else if (res.ExitCode == 2 || res.ExitCode == 5)
                {
                    DeleteDirRetry(tmp); // user cancelled the wizard: drop the 52.8 MB temp copy
                }
                else
                {
                    // failed: keep the log for diagnosis, drop the 52.8 MB installer copy
                    try { if (File.Exists(exePath)) File.Delete(exePath); } catch { }
                }
                return res;
            }
            catch
            {
                try { if (File.Exists(exePath)) File.Delete(exePath); } catch { }
                if (!File.Exists(logPath)) DeleteDirRetry(tmp);
                throw;
            }
        }

        static string ReadReg(RegistryKey hive, string sub, string name)
        {
            try
            {
                using (RegistryKey k = hive.OpenSubKey(sub))
                {
                    if (k == null) return null;
                    object v = k.GetValue(name);
                    return v == null ? null : v.ToString();
                }
            }
            catch { return null; }
        }

        static bool ListHas(List<string> list, string s)
        {
            foreach (string x in list) if (string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void AddRoot(List<string> roots, string r)
        {
            if (string.IsNullOrEmpty(r)) return;
            r = r.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            if (r.Length > 0 && !ListHas(roots, r)) roots.Add(r);
        }

        public static List<string> FindSteamLibs()
        {
            List<string> roots = new List<string>();
            AddRoot(roots, ReadReg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
            AddRoot(roots, ReadReg(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"));
            AddRoot(roots, ReadReg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"));

            List<string> libs = new List<string>();
            foreach (string r in roots)
            {
                if (!ListHas(libs, r)) libs.Add(r);
                string vdf = Path.Combine(r, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    try
                    {
                        string txt = File.ReadAllText(vdf);
                        foreach (Match m in Regex.Matches(txt, @"(?mi)^\s*""path""\s+""((?:[^""\\]|\\.)+)"""))
                        {
                            string p = m.Groups[1].Value.Replace(@"\\", @"\").TrimEnd('\\');
                            if (p.Length > 0 && !ListHas(libs, p)) libs.Add(p);
                        }
                        foreach (Match m in Regex.Matches(txt, @"(?mi)^\s*""\d+""\s+""((?:[^""\\]|\\.)+)"""))
                        {
                            string p = m.Groups[1].Value.Replace(@"\\", @"\").TrimEnd('\\');
                            if (p.Length > 0 && !ListHas(libs, p)) libs.Add(p);
                        }
                    }
                    catch { }
                }
            }
            return libs;
        }

        public static bool IsGameDir(string dir, Preset preset)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                if (!Directory.Exists(dir)) return false;
                if (preset != null && !string.IsNullOrEmpty(preset.GameExe))
                {
                    if (!File.Exists(Path.Combine(dir, preset.GameExe))) return false;
                    foreach (string f in preset.GameFiles)
                        if (!File.Exists(Path.Combine(dir, f.Replace('/', '\\')))) return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static bool MatchesPresetFiles(Preset p, string dir)
        {
            if (p == null || string.IsNullOrEmpty(p.GameExe) || string.IsNullOrEmpty(dir)) return false;
            try
            {
                if (!Directory.Exists(dir)) return false;
                if (!File.Exists(Path.Combine(dir, p.GameExe))) return false;
                foreach (string f in p.GameFiles)
                    if (!File.Exists(Path.Combine(dir, f.Replace('/', '\\')))) return false;
                return true;
            }
            catch { return false; }
        }

        public static Preset MatchPreset(List<Preset> presets, string appid, string dir)
        {
            if (!string.IsNullOrEmpty(appid))
                foreach (Preset p in presets)
                    if (p.AppId == appid && (p.IsSupported || p.IsPlanned)) return p;
            foreach (Preset p in presets)
                if (p.IsSupported && MatchesPresetFiles(p, dir)) return p;
            return null;
        }

        public static string SupportTag(GameItem it)
        {
            if (it.Preset == null) return "unsupported";
            if (it.Planned) return "planned:" + it.Preset.Id;
            return "supported:" + it.Preset.Id;
        }

        static void AddItem(List<GameItem> items, string appid, string name, string dir, bool custom)
        {
            if (string.IsNullOrEmpty(dir)) return;
            string full;
            try { full = Path.GetFullPath(dir.Trim().Trim('"')); } catch { return; }
            if (!Directory.Exists(full)) return;
            foreach (GameItem x in items) if (string.Equals(x.Dir, full, StringComparison.OrdinalIgnoreCase)) return;
            GameItem it = new GameItem();
            it.AppId = appid ?? "";
            it.Name = string.IsNullOrEmpty(name) ? Path.GetFileName(full.TrimEnd('\\')) : name;
            it.Dir = full;
            it.Custom = custom;
            items.Add(it);
        }

        public static List<GameItem> ScanGames(List<Preset> presets)
        {
            List<GameItem> items = new List<GameItem>();
            List<string> libs = FindSteamLibs();
            foreach (string lib in libs)
            {
                string ss = Path.Combine(lib, @"steamapps");
                if (!Directory.Exists(ss)) continue;
                string[] acfs;
                try { acfs = Directory.GetFiles(ss, "appmanifest_*.acf"); } catch { continue; }
                foreach (string acf in acfs)
                {
                    try
                    {
                        string at = File.ReadAllText(acf);
                        Match am = Regex.Match(at, @"(?mi)^\s*""appid""\s+""([^""]+)""");
                        string appid = am.Success ? am.Groups[1].Value : "";
                        if (appid.Length == 0)
                        {
                            Match fm = Regex.Match(Path.GetFileNameWithoutExtension(acf), @"appmanifest_(\d+)");
                            if (fm.Success) appid = fm.Groups[1].Value;
                        }
                        Match nm = Regex.Match(at, @"(?mi)^\s*""name""\s+""([^""]*)""");
                        string name = nm.Success ? nm.Groups[1].Value : "";
                        Match im = Regex.Match(at, @"(?mi)^\s*""installdir""\s+""([^""]+)""");
                        if (!im.Success) continue;
                        string dir = Path.Combine(lib, @"steamapps\common\" + im.Groups[1].Value);
                        AddItem(items, appid, name, dir, false);
                    }
                    catch { }
                }
            }
            string envDir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
            if (!string.IsNullOrEmpty(envDir)) AddItem(items, "", Path.GetFileName(envDir.TrimEnd('\\')), envDir, true);

            foreach (GameItem it in items)
            {
                it.Preset = MatchPreset(presets, it.AppId, it.Dir);
                it.Planned = it.Preset != null && it.Preset.IsPlanned;
            }

            List<GameItem> ordered = new List<GameItem>();
            foreach (GameItem it in items) if (it.Custom) ordered.Add(it);
            ordered.Sort(delegate(GameItem a, GameItem b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            List<GameItem> rest = new List<GameItem>();
            foreach (GameItem it in items) if (!it.Custom) rest.Add(it);
            rest.Sort(delegate(GameItem a, GameItem b)
            {
                int ra = a.Preset != null && !a.Planned ? 0 : (a.Planned ? 1 : 2);
                int rb = b.Preset != null && !b.Planned ? 0 : (b.Planned ? 1 : 2);
                if (ra != rb) return ra - rb;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            ordered.AddRange(rest);
            return ordered;
        }

        public static Preset ResolvePreset(List<Preset> presets, string gameId, string dir)
        {
            if (!string.IsNullOrEmpty(gameId))
            {
                foreach (Preset p in presets) if (string.Equals(p.Id, gameId, StringComparison.OrdinalIgnoreCase)) return p;
                return null;
            }
            if (!string.IsNullOrEmpty(dir))
            {
                foreach (Preset p in presets)
                    if (p.IsSupported && MatchesPresetFiles(p, dir)) return p;
                return null;
            }
            return null;
        }

        public static string AutoDetectDir(List<Preset> presets)
        {
            string envDir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
            if (!string.IsNullOrEmpty(envDir) && Directory.Exists(envDir)) return envDir;
            foreach (GameItem it in ScanGames(presets))
                if (it.Preset != null && it.Preset.IsSupported) return it.Dir;
            return null;
        }

        public static List<string> ParseComponentList(string csv)
        {
            List<string> ids = new List<string>();
            if (string.IsNullOrEmpty(csv)) return ids;
            foreach (string raw in csv.Split(','))
            {
                string id = raw.Trim();
                if (id.Length > 0) ids.Add(id);
            }
            return ids;
        }

        public static List<ComponentDef> SelectComponents(Preset preset, string csv)
        {
            List<ComponentDef> list = new List<ComponentDef>();
            if (preset == null) return list;
            List<string> ids = ParseComponentList(csv);
            if (ids.Count > 0)
            {
                foreach (string id in ids)
                {
                    bool found = false;
                    foreach (ComponentDef c in preset.Components)
                        if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) { list.Add(c); found = true; }
                    if (!found) throw new Exception("预设 " + preset.Id + " 没有组件：" + id);
                }
                return list;
            }
            foreach (ComponentDef c in preset.Components) list.Add(c);
            return list;
        }

        public static string GetMachineSteamId()
        {
            string s = (Environment.MachineName + "|steamlan").ToLowerInvariant();
            uint h = 2166136261u;
            foreach (char ch in s)
            {
                h ^= (uint)ch;
                h = unchecked(h * 16777619u);
            }
            uint x = h % 2147483648u;
            if (x < 16777216u) x += 16777216u;
            ulong id = 76561197960265728UL + (ulong)x;
            return id.ToString();
        }

        public static string Sha256Hex(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        public static bool IsInstalled(string dir, ComponentDef c)
        {
            if (c == null || c.InstalledIf.Count == 0) return false;
            try
            {
                foreach (string rel in c.InstalledIf)
                {
                    string p = Path.Combine(dir, rel.Replace('/', '\\'));
                    if (!File.Exists(p) && !Directory.Exists(p)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        // ---- v2.1: component update detection ------------------------------
        // Installed version = `version` in the game dir's SteamLAN_<id>.json
        // (written at install time); preset version = ComponentDef.Version.
        // Missing manifest / empty version => unknown, never report an update.
        public static string NormalizeVer(string v)
        {
            string s = (v ?? "").Trim();
            if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V')) s = s.Substring(1).Trim();
            return s;
        }

        // v2.2: the version a component would install right now. Components with
        // an `upstream` block use the resolved upstream release version when we
        // have one (upstream-first); otherwise (no upstream / offline / error)
        // fall back to the preset `version` (our repository zip).
        public static string TargetVersion(ComponentDef c)
        {
            if (c == null) return "";
            if (c.Upstream != null && !string.IsNullOrEmpty(c.UpstreamVersion))
                return NormalizeVer(c.UpstreamVersion);
            return NormalizeVer(c.Version);
        }

        // Numeric dot-segment comparison (0.5.10 > 0.5.9); strips a leading v;
        // if any segment is not numeric, falls back to "strings differ".
        public static bool IsNewerVersion(string candidate, string current)
        {
            string a = NormalizeVer(candidate), b = NormalizeVer(current);
            if (a.Length == 0 || b.Length == 0) return false;
            string[] pa = a.Split('.'), pb = b.Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            bool allNum = true;
            for (int i = 0; i < n; i++)
            {
                string sa = i < pa.Length ? pa[i].Trim() : "0";
                string sb = i < pb.Length ? pb[i].Trim() : "0";
                long va, vb;
                if (!long.TryParse(sa, out va) || !long.TryParse(sb, out vb)) { allNum = false; break; }
                if (va > vb) return true;
                if (va < vb) return false;
            }
            if (allNum) return false; // numerically equal
            return !string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static string InstalledVersion(string dir, string compId)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(compId)) return "";
                string cf = Path.Combine(dir, ComponentFile(compId));
                if (!File.Exists(cf)) return "";
                ComponentManifest m = ComponentManifest.FromJson(File.ReadAllText(cf, Encoding.UTF8));
                return m != null ? (m.Version ?? "").Trim() : "";
            }
            catch { return ""; }
        }

        // True when the component is installed, its recorded version is known,
        // and the preset / resolved upstream offers a newer version.
        public static bool HasUpdate(string dir, ComponentDef c)
        {
            if (c == null) return false;
            if (!IsInstalled(dir, c)) return false;
            string cur = InstalledVersion(dir, c.Id);
            return IsNewerVersion(TargetVersion(c), cur);
        }

        public static string SizeText(long size)
        {
            if (size <= 0) return "";
            if (size >= 1024L * 1024L) return string.Format("{0:0.0} MB", size / (1024.0 * 1024.0));
            if (size >= 1024) return string.Format("{0:0} KB", size / 1024.0);
            return size + " B";
        }

        public static string NormalizeRel(string rel)
        {
            return (rel ?? "").Replace('/', '\\').TrimStart('\\');
        }

        // Resolve a manifest / preset relative path under baseDir and refuse anything
        // that would escape it (absolute path, drive letter, ".." segments).
        public static string SafePath(string baseDir, string rel)
        {
            string root = Path.GetFullPath(baseDir);
            string full = Path.GetFullPath(Path.Combine(root, NormalizeRel(rel)));
            string rootSlash = root.TrimEnd('\\') + "\\";
            if (!full.StartsWith(rootSlash, StringComparison.OrdinalIgnoreCase))
                throw new Exception("组件路径越界（拒绝访问）：" + rel);
            return full;
        }

        public static string ComponentFile(string id)
        {
            return "SteamLAN_" + id + ".json";
        }

        public static List<string> SavedCompIds(string gameDir)
        {
            List<string> ids = new List<string>();
            try
            {
                if (!Directory.Exists(gameDir)) return ids;
                foreach (string f in Directory.GetFiles(gameDir, "SteamLAN_*.json"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (n.Length > 9 && n.StartsWith("SteamLAN_", StringComparison.OrdinalIgnoreCase))
                        ids.Add(n.Substring(9));
                }
            }
            catch { }
            return ids;
        }

        public static Dictionary<string, string> ReadInfo(string dir)
        {
            string p = Path.Combine(dir, InfoName);
            if (!File.Exists(p)) return null;
            try
            {
                Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                return d;
            }
            catch { return null; }
        }

        static void WriteInfo(string dir, string gameId, string gameExe, string nick, string sid, List<string> compIds)
        {
            string p = Path.Combine(dir, InfoName);
            if (compIds == null || compIds.Count == 0)
            {
                if (File.Exists(p)) File.Delete(p);
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("[SteamLAN]\r\n");
            sb.Append("version=" + Version + "\r\n");
            sb.Append("installed=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n");
            sb.Append("game=" + (gameId ?? "") + "\r\n");
            sb.Append("game_exe=" + (gameExe ?? "") + "\r\n");
            sb.Append("nick=" + (nick ?? "") + "\r\n");
            sb.Append("account_steamid=" + (sid ?? "") + "\r\n");
            sb.Append("components=" + string.Join(",", compIds.ToArray()) + "\r\n");
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
        }

        static void DeleteDirRetry(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    if (!Directory.Exists(dir)) return;
                }
                catch { }
                Thread.Sleep(150);
            }
        }

        public static int ProcessCount(string exeName)
        {
            string pn = Path.GetFileNameWithoutExtension(exeName ?? "");
            if (pn.Length == 0) return 0;
            try { return Process.GetProcessesByName(pn).Length; } catch { return 0; }
        }

        static void Report(Action<int, string> report, int p, string msg)
        {
            if (report != null) report(p, msg);
        }

        // v1.7: resolve a manifest path under the component's target_dir prefix.
        static string PrefixRel(string prefix, string rel)
        {
            string r = NormalizeRel(rel);
            if (string.IsNullOrEmpty(prefix)) return r;
            return NormalizeRel(prefix).TrimEnd('\\') + "\\" + r;
        }

        // ---- apply one component manifest (install) ----
        public static List<string> ApplyInstall(string gameDir, string extractDir, ComponentManifest m, string nick, string sid, string appId, string dlcText, string dlcUnlockAll)
        {
            List<string> done = new List<string>();
            string prefix = (m.Prefix ?? "").Replace('/', '\\').Trim('\\');
            if (prefix.Length > 0) SafePath(gameDir, prefix);
            // Validate every path / payload file before touching the game dir, so a bad
            // manifest (e.g. ".." in a remap target) cannot leave a half-installed mess
            // behind when the caller falls back to the other source.
            foreach (BackupRule b in m.Backup) { SafePath(gameDir, PrefixRel(prefix, b.File)); SafePath(gameDir, PrefixRel(prefix, b.To)); SafePath(extractDir, b.File); }
            foreach (FileMap f in m.Files)
            {
                SafePath(gameDir, PrefixRel(prefix, f.To));
                if (!File.Exists(SafePath(extractDir, f.From))) throw new Exception("组件包缺少文件：" + f.From);
            }
            foreach (GenFile g in m.Generate) SafePath(gameDir, PrefixRel(prefix, g.To));
            foreach (RestoreRule r in m.Restore) { SafePath(gameDir, PrefixRel(prefix, r.From)); SafePath(gameDir, PrefixRel(prefix, r.To)); }
            foreach (string s in m.Remove) SafePath(gameDir, PrefixRel(prefix, s));
            foreach (BackupRule b in m.Backup)
            {
                string target = SafePath(gameDir, PrefixRel(prefix, b.File));
                string bak = SafePath(gameDir, PrefixRel(prefix, b.To));
                string payloadFile = SafePath(extractDir, b.File);
                if (!File.Exists(bak) && File.Exists(target) && File.Exists(payloadFile))
                {
                    if (!string.Equals(Sha256Hex(target), Sha256Hex(payloadFile), StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(target, bak, true);
                        done.Add("已备份原版 " + PrefixRel(prefix, b.File) + " → " + PrefixRel(prefix, b.To));
                    }
                }
            }
            // from here on the manifest is rewritten with prefixed paths so the saved
            // SteamLAN_<id>.json uninstalls correctly without knowing target_dir.
            foreach (BackupRule b in m.Backup) { b.File = PrefixRel(prefix, b.File); b.To = PrefixRel(prefix, b.To); }
            foreach (RestoreRule r in m.Restore) { r.From = PrefixRel(prefix, r.From); r.To = PrefixRel(prefix, r.To); }
            for (int i = 0; i < m.Remove.Count; i++) m.Remove[i] = PrefixRel(prefix, m.Remove[i]);
            m.InstalledFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileMap f in m.Files)
            {
                string src = SafePath(extractDir, f.From);
                string relTo = PrefixRel(prefix, f.To);
                string dst = SafePath(gameDir, relTo);
                if (!File.Exists(src)) throw new Exception("组件包缺少文件：" + f.From);
                string dd = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dd)) Directory.CreateDirectory(dd);
                File.Copy(src, dst, true);
                f.To = relTo;
                m.InstalledFiles[relTo] = Sha256Hex(dst);
            }
            foreach (GenFile g in m.Generate)
            {
                string txt = (g.Template ?? "").Replace("${NICK}", nick).Replace("${STEAMID}", sid).Replace("${ACCOUNT_NAME}", nick)
                    .Replace("${APPID}", appId ?? "").Replace("${DLC_UNLOCK_ALL}", dlcUnlockAll ?? "1").Replace("${DLC}", dlcText ?? "");
                string relTo = PrefixRel(prefix, g.To);
                string dst = SafePath(gameDir, relTo);
                string dd = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dd)) Directory.CreateDirectory(dd);
                File.WriteAllText(dst, txt, new UTF8Encoding(false));
                g.To = relTo;
                m.InstalledFiles[relTo] = Sha256Hex(dst);
            }
            File.WriteAllText(Path.Combine(gameDir, ComponentFile(m.Id)), m.ToJson(), new UTF8Encoding(false));
            return done;
        }

        public static List<string> ApplyUninstall(string gameDir, ComponentManifest m)
        {
            List<string> done = new List<string>();
            foreach (RestoreRule r in m.Restore)
            {
                string target = SafePath(gameDir, r.To);
                string bak = SafePath(gameDir, r.From);
                if (File.Exists(bak))
                {
                    File.Copy(bak, target, true);
                    File.Delete(bak);
                    done.Add("已还原原版 " + r.To + "（来自 " + r.From + "）");
                }
                else if (File.Exists(target))
                {
                    string was;
                    bool ours = false;
                    if (m.InstalledFiles.TryGetValue(NormalizeRel(r.To), out was) && !string.IsNullOrEmpty(was))
                    {
                        try { if (string.Equals(Sha256Hex(target), was, StringComparison.OrdinalIgnoreCase)) ours = true; } catch { }
                    }
                    if (ours)
                    {
                        File.Delete(target);
                        done.Add("未找到原版备份，已删除 SteamLAN 版 " + r.To + "（请在 Steam 里「验证游戏文件完整性」还原原版）");
                    }
                    else done.Add("未找到原版备份，" + r.To + " 保持不动。");
                }
            }
            foreach (string rel in m.Remove)
            {
                string p = SafePath(gameDir, rel);
                if (File.Exists(p)) { File.Delete(p); done.Add("已删除 " + rel); DeleteEmptyParents(gameDir, p); }
                else if (Directory.Exists(p)) { Directory.Delete(p, true); done.Add("已删除 " + rel + "\\"); DeleteEmptyParents(gameDir, p); }
            }
            string cf = Path.Combine(gameDir, ComponentFile(m.Id));
            if (File.Exists(cf)) File.Delete(cf);
            return done;
        }

        // Remove now-empty parent folders left behind by removed component files
        // (e.g. docs/, mods/) but never walk above gameDir.
        static void DeleteEmptyParents(string gameDir, string path)
        {
            try
            {
                string stop = Path.GetFullPath(gameDir).TrimEnd('\\');
                string cur = Path.GetDirectoryName(Path.GetFullPath(path));
                while (!string.IsNullOrEmpty(cur) && cur.Length > stop.Length &&
                       cur.StartsWith(stop, StringComparison.OrdinalIgnoreCase))
                {
                    if (!Directory.Exists(cur)) { cur = Path.GetDirectoryName(cur); continue; }
                    if (Directory.GetFileSystemEntries(cur).Length > 0) break;
                    Directory.Delete(cur);
                    cur = Path.GetDirectoryName(cur);
                }
            }
            catch { }
        }

        // ------------------------------------------------- dependency (v1.3)
        public static ComponentDef FindComponent(Preset preset, string id)
        {
            if (preset == null || string.IsNullOrEmpty(id)) return null;
            foreach (ComponentDef c in preset.Components)
                if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        public static string ComponentDisplay(Preset preset, string id)
        {
            ComponentDef c = FindComponent(preset, id);
            return c != null && !string.IsNullOrEmpty(c.Name) ? c.Name : id;
        }

        // Short display name for meta lines / hints: text before "—" or "（" / "(".
        public static string ComponentShortName(Preset preset, string id)
        {
            ComponentDef c = FindComponent(preset, id);
            string n = c != null && !string.IsNullOrEmpty(c.Name) ? c.Name : id;
            int cut = n.Length;
            foreach (string sep in new string[] { "—", "（", "(" })
            {
                int k = n.IndexOf(sep, StringComparison.Ordinal);
                if (k > 0 && k < cut) cut = k;
            }
            n = n.Substring(0, cut).Trim();
            return n.Length > 0 ? n : id;
        }

        static bool RequiresContains(List<string> list, string id)
        {
            if (list == null) return false;
            foreach (string s in list) if (string.Equals(s, id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void VisitInstallOrder(ComponentDef c, Preset preset, string gameDir, Dictionary<string, int> state,
                                      List<ComponentDef> order, List<string> notes, List<string> stack)
        {
            int st;
            if (state.TryGetValue(c.Id, out st))
            {
                if (st == 2) return;
                if (st == 1)
                {
                    StringBuilder cyc = new StringBuilder();
                    foreach (string s in stack) cyc.Append(ComponentDisplay(preset, s)).Append(" → ");
                    cyc.Append(c.Name);
                    throw new Exception("组件依赖出现循环：" + cyc.ToString());
                }
            }
            state[c.Id] = 1;
            stack.Add(c.Id);
            foreach (string req in c.Requires)
            {
                ComponentDef r = FindComponent(preset, req);
                if (r == null)
                    throw new Exception("组件「" + c.Name + "」需要前置「" + req + "」，但预设里没有这个组件。");
                if (IsInstalled(gameDir, r)) continue;
                int rst;
                bool done = state.TryGetValue(r.Id, out rst) && rst == 2;
                if (!done)
                {
                    if (!state.ContainsKey(r.Id) && notes != null)
                        notes.Add("组件「" + c.Name + "」需要前置「" + r.Name + "」，已自动加入安装。");
                    VisitInstallOrder(r, preset, gameDir, state, order, null, stack);
                }
            }
            stack.RemoveAt(stack.Count - 1);
            state[c.Id] = 2;
            order.Add(c);
        }

        // Topologically order selected components (prerequisites first). Missing
        // prerequisites are auto-added unless already installed in gameDir.
        public static List<ComponentDef> ResolveInstallOrder(Preset preset, string gameDir, List<ComponentDef> selected, List<string> notes)
        {
            List<ComponentDef> order = new List<ComponentDef>();
            if (preset == null || selected == null) return order;
            Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> stack = new List<string>();
            foreach (ComponentDef c in selected)
            {
                if (c == null) continue;
                VisitInstallOrder(c, preset, gameDir, state, order, notes, stack);
            }
            return order;
        }

        // ---- v1.4 Nexus raw zip (upstream archive without our manifest.json) ----
        static bool ExpectPresent(string root, List<string> expect)
        {
            if (expect == null) return true;
            foreach (string e in expect)
            {
                try
                {
                    string p = SafePath(root, e);
                    if (!File.Exists(p) && !Directory.Exists(p)) return false;
                }
                catch { return false; }
            }
            return true;
        }

        // v2.2: shared by Nexus and upstream raw (no manifest.json) zips.
        static string ResolveExpectRoot(string xdir, List<string> expect, string label)
        {
            if (ExpectPresent(xdir, expect) && Directory.GetFiles(xdir, "*", SearchOption.AllDirectories).Length > 0)
                return xdir;
            // tolerate a single wrapper folder inside the upstream zip
            string[] dirs = Directory.GetDirectories(xdir);
            string[] files = Directory.GetFiles(xdir);
            if (dirs.Length == 1 && files.Length == 0 && ExpectPresent(dirs[0], expect) &&
                Directory.GetFiles(dirs[0], "*", SearchOption.AllDirectories).Length > 0)
                return dirs[0];
            string miss = "";
            if (expect != null)
            {
                foreach (string e in expect)
                {
                    bool present = false;
                    try { present = File.Exists(SafePath(xdir, e)) || Directory.Exists(SafePath(xdir, e)); } catch { }
                    if (!present) { miss = e; break; }
                }
            }
            throw new Exception(label + "缺少预期文件（校验不过）" + (miss.Length > 0 ? "：" + miss : "（空压缩包？）"));
        }

        static string ResolveNexusRoot(string xdir, NexusConfig nx)
        {
            return ResolveExpectRoot(xdir, nx.Expect, "Nexus 包");
        }

        static ComponentManifest BuildRawManifest(Preset preset, ComponentDef c, string rootDir, string source, string version,
            List<FileMap> remapList, List<BackupRule> backupList, List<RestoreRule> restoreList, List<string> removeList)
        {
            ComponentManifest m = new ComponentManifest();
            m.Id = c.Id;
            m.Name = c.Name;
            m.Version = !string.IsNullOrEmpty(version) ? version : c.Version;
            m.Game = preset != null ? preset.Id : "";
            m.Source = source;
            m.Requires = new List<string>(c.Requires);
            if (backupList != null) foreach (BackupRule b in backupList) { BackupRule x = new BackupRule(); x.File = b.File; x.To = b.To; m.Backup.Add(x); }
            if (restoreList != null) foreach (RestoreRule r in restoreList) { RestoreRule x = new RestoreRule(); x.From = r.From; x.To = r.To; m.Restore.Add(x); }
            if (removeList != null) foreach (string s in removeList) m.Remove.Add(s);
            Dictionary<string, string> remap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (remapList != null)
            {
                foreach (FileMap rm in remapList)
                {
                    string f = (rm.From ?? "").Replace('\\', '/').TrimStart('/');
                    string t = (rm.To ?? "").Replace('\\', '/').TrimStart('/');
                    if (f.Length > 0 && t.Length > 0) remap[f] = t;
                }
            }
            string rootFull = Path.GetFullPath(rootDir).TrimEnd('\\');
            foreach (string f in Directory.GetFiles(rootFull, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(rootFull.Length).TrimStart('\\').Replace('\\', '/');
                if (string.Equals(rel, "manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                string to = rel;
                string mapped;
                if (remap.TryGetValue(rel, out mapped)) to = mapped;
                FileMap fm = new FileMap();
                fm.From = rel;
                fm.To = to;
                m.Files.Add(fm);
            }
            if (m.Files.Count == 0) throw new Exception(EmptyPackLabel(source) + "是空的（校验不过）");
            return m;
        }

        static string EmptyPackLabel(string source)
        {
            if (string.Equals(source, "nexus", StringComparison.OrdinalIgnoreCase)) return "Nexus 包";
            if (string.Equals(source, "upstream", StringComparison.OrdinalIgnoreCase)) return "上游包";
            return "组件包";
        }

        static ComponentManifest BuildNexusManifest(Preset preset, ComponentDef c, string rootDir, NexusResult nr)
        {
            NexusConfig nx = c.Nexus;
            return BuildRawManifest(preset, c, rootDir, "nexus", nr != null ? nr.Version : "", nx.Remap, nx.Backup, nx.Restore, nx.Remove);
        }

        static ComponentManifest BuildUpstreamManifest(Preset preset, ComponentDef c, string rootDir, string tag)
        {
            UpstreamConfig up = c.Upstream;
            string ver = UpstreamClient.VersionOfTag(tag);
            return BuildRawManifest(preset, c, rootDir, "upstream", ver, up.Remap, up.Backup, up.Restore, up.Remove);
        }

        // v2.1: before installing a component that is already present (update or
        // reinstall), run the old manifest's uninstall/restore first so removed
        // files are cleaned up and backup-based components (lan/defiladese) get
        // their original files back before the new payload is applied.
        static void PrepareUpdate(string gameDir, ComponentDef c, Action<int, string> report, int p)
        {
            try
            {
                string cf = Path.Combine(gameDir, ComponentFile(c.Id));
                if (!File.Exists(cf)) return;
                ComponentManifest old = ComponentManifest.FromJson(File.ReadAllText(cf, Encoding.UTF8));
                if (string.IsNullOrEmpty(old.Id)) old.Id = c.Id;
                string ov = (old.Version ?? "").Trim();
                Report(report, p, "更新：" + c.Name + "（已装 v" + (ov.Length > 0 ? ov : "?") + " → 新版 v" + TargetVersion(c) + "），先卸载旧版本并还原…");
                ApplyUninstall(gameDir, old);
            }
            catch (Exception ex)
            {
                Report(report, p, "旧版本卸载失败（" + ex.Message + "）→ 继续覆盖安装");
            }
        }

        // ---- install components (download per preset, apply manifest) ----
        public static void InstallComponents(string gameDir, Preset preset, List<ComponentDef> comps, string nick, Action<int, string> report)
        {
            if (preset == null || !preset.IsSupported) throw new Exception("这个游戏还没有可用的 SteamLAN 预设（或预设未启用）。");
            if (comps == null || comps.Count == 0) throw new Exception("没有要安装的组件。");
            if (!IsGameDir(gameDir, preset))
                throw new Exception("不是有效的 " + preset.Name + " 游戏目录（需要包含 " + preset.GameExe + "）：" + (gameDir == null ? "" : gameDir));
            gameDir = Path.GetFullPath(gameDir);
            if (string.IsNullOrEmpty(nick)) nick = DefaultNick();
            nick = nick.Trim();
            if (nick.Length == 0) nick = DefaultNick();
            if (ProcessCount(preset.GameExe) > 0)
                throw new Exception(preset.Name + " 正在运行，请先关闭游戏再安装。");

            // dependencies (v1.3): prerequisites first, auto-add missing ones unless installed
            List<string> depNotes = new List<string>();
            comps = ResolveInstallOrder(preset, gameDir, comps, depNotes);
            if (comps == null || comps.Count == 0) throw new Exception("没有要安装的组件。");

            string tmp = Path.Combine(Path.GetTempPath(), "SteamLAN_" + Guid.NewGuid().ToString("N").Substring(0, 10));
            try
            {
                Report(report, 2, "准备安装组件…");
                foreach (string note in depNotes) Report(report, 2, note);
                Directory.CreateDirectory(tmp);
                string sid = GetMachineSteamId();
                int n = comps.Count;
                int span = Math.Max(10, 94 / n);
                for (int ci = 0; ci < n; ci++)
                {
                    ComponentDef c = comps[ci];
                    int p0 = 4 + ci * span;
                    string zip = Path.Combine(tmp, c.Id + ".zip");
                    bool installedFromUpstream = false;
                    bool installedFromNexus = false;

                    // ---- v2.2: upstream first (GitHub release asset, preset `upstream` rules) ----
                    if (c.Upstream != null)
                    {
                        try
                        {
                            string qsrc;
                            string tag = UpstreamClient.LatestTag(c.Upstream, false, out qsrc);
                            if (string.IsNullOrEmpty(tag)) throw new Exception("没有解析到上游 tag");
                            string uver = UpstreamClient.VersionOfTag(tag);
                            if (Core.IsNewerVersion(c.Version, uver))
                                throw new Exception("仓库版本 v" + c.Version + " 新于上游 " + tag + "，改用仓库组件");
                            c.UpstreamTag = tag;
                            c.UpstreamVersion = uver;
                            c.UpstreamError = "";
                            c.UpstreamChecked = true;
                            Report(report, p0, "下载：" + c.Name + "（上游优先：" + c.Upstream.Repo + " " + tag + "…）");
                            string uzip = Path.Combine(tmp, c.Id + "_upstream.zip");
                            string usrc = "";
                            int lastUP = -1;
                            string asset = UpstreamClient.DownloadAsset(c.Upstream, tag, uzip, delegate(long done, long total)
                            {
                                int pct = total > 0 ? (int)(done * 100 / total) : 0;
                                int pp = p0 + 1 + (int)(pct * (span * 0.42) / 100.0);
                                if (pp != lastUP) { lastUP = pp; Report(report, pp, "上游下载：" + c.Name + " " + pct + "%"); }
                            }, out usrc);
                            string sumsNote = UpstreamClient.VerifySumsIfAvailable(c.Upstream, tag, asset, uzip, tmp);
                            Report(report, p0 + (int)(span * 0.48), "校验（上游 " + tag + "）：" + sumsNote);
                            Report(report, p0 + (int)(span * 0.54), "解压（上游 " + tag + "）：" + c.Name + "…");
                            string udir = Path.Combine(tmp, "up_" + c.Id);
                            Directory.CreateDirectory(udir);
                            ExtractZipSafe(uzip, udir);
                            string uroot = ResolveExpectRoot(udir, c.Upstream.Expect, "上游包");
                            ComponentManifest um = BuildUpstreamManifest(preset, c, uroot, tag);
                            um.Prefix = c.TargetDir;
                            PrepareUpdate(gameDir, c, report, p0 + (int)(span * 0.68));
                            Report(report, p0 + (int)(span * 0.74), "写入文件：" + c.Name + "（来源：上游 " + c.Upstream.Repo + " " + tag + " · " + usrc + "）…");
                            ApplyInstall(gameDir, uroot, um, nick, sid, preset.AppId, preset.DlcLines(), preset.DlcUnlockAllText());
                            Report(report, p0 + span - 1, "来源：上游 " + c.Upstream.Repo + " " + tag + "（" + usrc + "） · 已安装：" + c.Name);
                            installedFromUpstream = true;
                        }
                        catch (Exception uex)
                        {
                            c.UpstreamTag = "";
                            c.UpstreamVersion = "";
                            c.UpstreamError = uex.Message;
                            Report(report, p0, "上游不可用（" + GitHubMirror.ShortErr(uex.Message, 90) + "）→ 回退仓库组件…");
                        }
                    }
                    if (installedFromUpstream) continue;

                    // ---- v1.4: Nexus first (upstream zip, preset `nexus` install rules) ----
                    if (c.Nexus != null)
                    {
                        string nkey = NexusClient.GetApiKey();
                        if (string.IsNullOrEmpty(nkey))
                        {
                            Report(report, p0, "Nexus 未配置 API Key → 使用 GitHub 仓库：" + c.Name);
                        }
                        else
                        {
                            try
                            {
                                int ntmo = NexusClient.TimeoutMs();
                                Report(report, p0, "下载：" + c.Name + "（Nexus 优先：mod " + c.Nexus.ModId + "…）");
                                NexusResult nr = NexusClient.ResolveDownload(c, ntmo);
                                string nver = !string.IsNullOrEmpty(nr.Version) ? " v" + nr.Version : "";
                                string nfn = !string.IsNullOrEmpty(nr.FileName) ? " · " + nr.FileName : "";
                                Report(report, p0 + 1, "Nexus：mod " + c.Nexus.ModId + " · file " + nr.FileId + nver + nfn);
                                string nzip = Path.Combine(tmp, c.Id + "_nexus.zip");
                                int lastNP = -1;
                                NexusClient.DownloadZip(nr.DownloadUrl, nzip, ntmo, delegate(long done, long total)
                                {
                                    int pct = total > 0 ? (int)(done * 100 / total) : 0;
                                    int pp = p0 + 2 + (int)(pct * (span * 0.5) / 100.0);
                                    if (pp != lastNP) { lastNP = pp; Report(report, pp, "Nexus 下载：" + c.Name + " " + pct + "%"); }
                                });
                                Report(report, p0 + (int)(span * 0.62), "解压（Nexus）：" + c.Name + "…");
                                string nxdir = Path.Combine(tmp, "nx_" + c.Id);
                                Directory.CreateDirectory(nxdir);
                                ExtractZipSafe(nzip, nxdir);
                                string nxroot = ResolveNexusRoot(nxdir, c.Nexus);
                                ComponentManifest nm = BuildNexusManifest(preset, c, nxroot, nr);
                                nm.Prefix = c.TargetDir;
                                PrepareUpdate(gameDir, c, report, p0 + (int)(span * 0.68));
                                Report(report, p0 + (int)(span * 0.74), "写入文件：" + c.Name + "（来源：Nexus）…");
                                ApplyInstall(gameDir, nxroot, nm, nick, sid, preset.AppId, preset.DlcLines(), preset.DlcUnlockAllText());
                                Report(report, p0 + span - 1, "已安装：" + c.Name + "（来源：Nexus mod " + c.Nexus.ModId + "，file " + nr.FileId + "）");
                                installedFromNexus = true;
                            }
                            catch (Exception nex)
                            {
                                Report(report, p0, "Nexus 失败（" + nex.Message + "）→ 回退 GitHub 仓库…");
                            }
                        }
                    }
                    if (installedFromNexus) continue;

                    // ---- GitHub repo zip (our manifest.json + sha256) ----
                    string url = PresetClient.ResolveAssetUrl(c.Url);
                    if (string.IsNullOrEmpty(url)) throw new Exception("preset 缺少组件下载地址：" + c.Id);
                    Report(report, p0, "下载：" + c.Name + (c.Size > 0 ? "（" + SizeText(c.Size) + "）" : "") + "…");
                    int lastP = -1;
                    PresetClient.DownloadToFile(url, zip, c.Size, c.Sha256, delegate(long done, long total)
                    {
                        if (total <= 0) total = c.Size;
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        int pp = p0 + (int)(pct * (span * 0.55) / 100.0);
                        if (pp != lastP) { lastP = pp; Report(report, pp, "下载：" + c.Name + " " + pct + "%"); }
                    });
                    string dlSrc = PresetClient.LastDownloadSource;
                    if (!string.IsNullOrEmpty(dlSrc) && dlSrc != "直连" && dlSrc != "本地")
                        Report(report, p0, "来源：" + dlSrc + "（下载：" + c.Name + "）");
                    if (c.Size > 0)
                    {
                        long actualSize = new FileInfo(zip).Length;
                        if (actualSize != c.Size)
                            throw new Exception("组件大小不符：" + c.Name + "（期望 " + c.Size + "，实际 " + actualSize + "）");
                    }
                    if (!string.IsNullOrEmpty(c.Sha256))
                    {
                        string actual = Sha256Hex(zip);
                        if (!string.Equals(actual, c.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("组件校验失败（sha256 不一致）：" + c.Name);
                    }
                    Report(report, p0 + (int)(span * 0.62), "解压：" + c.Name + "…");
                    string xdir = Path.Combine(tmp, "x_" + c.Id);
                    Directory.CreateDirectory(xdir);
                    ExtractZipSafe(zip, xdir);
                    string mpath = Path.Combine(xdir, "manifest.json");
                    if (!File.Exists(mpath)) throw new Exception("组件包缺少 manifest.json：" + c.Name);
                    ComponentManifest m = ComponentManifest.FromJson(File.ReadAllText(mpath, Encoding.UTF8));
                    if (!string.IsNullOrEmpty(m.Id) && !string.Equals(m.Id, c.Id, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("组件包 manifest.id（" + m.Id + "）与预设组件（" + c.Id + "）不一致");
                    m.Id = c.Id;
                    m.Source = "github";
                    // the preset is authoritative for dependencies; record them in the
                    // saved manifest so uninstall can enforce them without the preset
                    m.Requires = new List<string>(c.Requires);
                    m.Prefix = c.TargetDir;
                    PrepareUpdate(gameDir, c, report, p0 + (int)(span * 0.68));
                    Report(report, p0 + (int)(span * 0.74), "写入文件：" + c.Name + "…");
                    ApplyInstall(gameDir, xdir, m, nick, sid, preset.AppId, preset.DlcLines(), preset.DlcUnlockAllText());
                    Report(report, p0 + span - 1, "已安装：" + c.Name + "（来源：GitHub 仓库）");
                }
                List<string> instIds = new List<string>();
                foreach (ComponentDef c in preset.Components) if (IsInstalled(gameDir, c)) instIds.Add(c.Id);
                WriteInfo(gameDir, preset.Id, preset.GameExe, nick, sid, instIds);
                Report(report, 100, "安装完成");
            }
            finally
            {
                DeleteDirRetry(tmp);
            }
        }

        // ---- uninstall components (uses the manifest saved at install time) ----
        public static List<string> UninstallComponents(string gameDir, List<string> compIds, Action<int, string> report)
        {
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) throw new Exception("目录不存在：" + (gameDir == null ? "" : gameDir));
            gameDir = Path.GetFullPath(gameDir);
            if (compIds == null || compIds.Count == 0) throw new Exception("没有要卸载的组件。");
            Dictionary<string, string> info = ReadInfo(gameDir);
            if (info != null)
            {
                string exe = null;
                info.TryGetValue("game_exe", out exe);
                if (!string.IsNullOrEmpty(exe) && ProcessCount(exe) > 0)
                    throw new Exception("游戏正在运行，请先关闭游戏再卸载。");
            }
            // dependencies (v1.3): use the `requires` recorded in each saved
            // SteamLAN_<id>.json at install time; block removing a prerequisite while a
            // dependent is still installed, and uninstall dependents first.
            Dictionary<string, ComponentManifest> saved = new Dictionary<string, ComponentManifest>(StringComparer.OrdinalIgnoreCase);
            foreach (string sid in SavedCompIds(gameDir))
            {
                string cf0 = Path.Combine(gameDir, ComponentFile(sid));
                try
                {
                    if (!File.Exists(cf0)) continue;
                    ComponentManifest m0 = ComponentManifest.FromJson(File.ReadAllText(cf0, Encoding.UTF8));
                    if (string.IsNullOrEmpty(m0.Id)) m0.Id = sid;
                    saved[sid] = m0;
                }
                catch { }
            }
            List<string> reqIds = new List<string>();
            foreach (string id in compIds) if (!ListHas(reqIds, id)) reqIds.Add(id);
            foreach (KeyValuePair<string, ComponentManifest> kv in saved)
            {
                if (ListHas(reqIds, kv.Key)) continue;
                foreach (string req in kv.Value.Requires)
                {
                    if (ListHas(reqIds, req))
                    {
                        string reqName = saved.ContainsKey(req) && !string.IsNullOrEmpty(saved[req].Name) ? saved[req].Name : req;
                        string depName = !string.IsNullOrEmpty(kv.Value.Name) ? kv.Value.Name : kv.Key;
                        throw new Exception("不能卸载「" + reqName + "」：「" + depName + "」还依赖它，请先卸载依赖它的组件。");
                    }
                }
            }
            List<string> orderedIds = new List<string>();
            List<string> pending = new List<string>(reqIds);
            while (pending.Count > 0)
            {
                int pick = -1;
                for (int i = 0; i < pending.Count; i++)
                {
                    string id = pending[i];
                    bool neededByPending = false;
                    foreach (string other in pending)
                    {
                        if (string.Equals(other, id, StringComparison.OrdinalIgnoreCase)) continue;
                        ComponentManifest om;
                        if (saved.TryGetValue(other, out om) && RequiresContains(om.Requires, id)) { neededByPending = true; break; }
                    }
                    if (!neededByPending) { pick = i; break; }
                }
                if (pick < 0) pick = 0;
                orderedIds.Add(pending[pick]);
                pending.RemoveAt(pick);
            }
            compIds = orderedIds;

            List<string> done = new List<string>();
            int n = compIds.Count;
            int pstep = 6;
            int step = Math.Max(10, 88 / n);
            foreach (string id in compIds)
            {
                string cf = Path.Combine(gameDir, ComponentFile(id));
                if (!File.Exists(cf)) throw new Exception("组件 " + id + " 没有安装（找不到 " + ComponentFile(id) + "）");
                Report(report, pstep, "卸载：" + id + "…");
                ComponentManifest m = ComponentManifest.FromJson(File.ReadAllText(cf, Encoding.UTF8));
                if (string.IsNullOrEmpty(m.Id)) m.Id = id;
                done.AddRange(ApplyUninstall(gameDir, m));
                pstep += step;
            }
            List<string> remain = SavedCompIds(gameDir);
            if (remain.Count == 0)
            {
                string ip = Path.Combine(gameDir, InfoName);
                if (File.Exists(ip)) File.Delete(ip);
            }
            else if (info != null)
            {
                string g = null, exe = null, nick = null, sid = null;
                info.TryGetValue("game", out g);
                info.TryGetValue("game_exe", out exe);
                info.TryGetValue("nick", out nick);
                info.TryGetValue("account_steamid", out sid);
                WriteInfo(gameDir, g, exe, nick, sid, remain);
            }
            Report(report, 100, "卸载完成");
            return done;
        }
    }

    // --------------------------------------------------------------- palette
    static class P
    {
        public static readonly Color Card = Color.FromArgb(25, 25, 31);
        public static readonly Color Panel = Color.FromArgb(18, 18, 23);
        public static readonly Color PanelBorder = Color.FromArgb(45, 45, 57);
        public static readonly Color Border = Color.FromArgb(56, 56, 68);
        public static readonly Color Field = Color.FromArgb(36, 36, 44);
        public static readonly Color FieldBorder = Color.FromArgb(62, 62, 76);
        public static readonly Color Text = Color.FromArgb(240, 240, 244);
        public static readonly Color Sub = Color.FromArgb(168, 168, 180);
        public static readonly Color Faint = Color.FromArgb(120, 120, 132);
        public static readonly Color Accent = Color.FromArgb(232, 179, 58);
        public static readonly Color AccentHover = Color.FromArgb(244, 196, 90);
        public static readonly Color AccentDown = Color.FromArgb(210, 158, 44);
        public static readonly Color AccentText = Color.FromArgb(26, 26, 30);
        public static readonly Color Good = Color.FromArgb(126, 208, 155);
        public static readonly Color Err = Color.FromArgb(240, 113, 113);
        public static readonly Color Warn = Color.FromArgb(240, 186, 96);
        public static readonly Color Danger = Color.FromArgb(216, 78, 82);
        public static readonly Color DangerHover = Color.FromArgb(232, 98, 102);
        public static readonly Color PlannedBlue = Color.FromArgb(138, 166, 226);
        public static readonly Color CardBg = Color.FromArgb(30, 30, 38);
        public static readonly Color CardCheckedBg = Color.FromArgb(40, 37, 29);
        public static readonly Color RowSel = Color.FromArgb(38, 38, 48);
        public static readonly Color RowHover = Color.FromArgb(30, 30, 38);

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            if (rad <= 0.1f) { p.AddRectangle(r); return p; }
            float d = rad * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // --------------------------------------------------------------- button
    class FlatButton : Control
    {
        string _cap = "";
        bool _accent;
        bool _danger;
        bool _hover;
        bool _down;
        float _radius = 9f;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = P.Card;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public string Caption { get { return _cap; } set { _cap = value == null ? "" : value; Invalidate(); } }
        public bool Accent { get { return _accent; } set { _accent = value; Invalidate(); } }
        public bool Danger { get { return _danger; } set { _danger = value; Invalidate(); } }
        public float Radius { get { return _radius; } set { _radius = value; Invalidate(); } }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color bg, fg, bd = Color.Empty;
            if (_accent)
            {
                if (!Enabled) { bg = Color.FromArgb(66, 62, 50); fg = Color.FromArgb(146, 136, 108); }
                else if (_danger) { bg = _down ? Color.FromArgb(186, 62, 66) : (_hover ? P.DangerHover : P.Danger); fg = Color.White; }
                else { bg = _down ? P.AccentDown : (_hover ? P.AccentHover : P.Accent); fg = P.AccentText; }
            }
            else
            {
                if (!Enabled)
                {
                    bg = BackColor; fg = Color.FromArgb(92, 92, 104); bd = Color.FromArgb(44, 44, 54);
                }
                else
                {
                    bg = _down ? Color.FromArgb(46, 46, 56) : (_hover ? Color.FromArgb(40, 40, 50) : BackColor);
                    fg = _hover ? P.Text : Color.FromArgb(212, 212, 222);
                    bd = _hover ? Color.FromArgb(92, 92, 108) : Color.FromArgb(56, 56, 68);
                }
            }
            using (GraphicsPath path = P.RoundRect(r, _radius))
            {
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, path);
                if (!bd.IsEmpty) { using (Pen pen = new Pen(bd, 1f)) g.DrawPath(pen, path); }
            }
            TextRenderer.DrawText(g, _cap, Font, new Rectangle(0, 0, Width, Height), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    // ------------------------------------------------------------- game list
    class GameList : Control
    {
        public List<GameItem> Items = new List<GameItem>();
        public int Sel = -1;
        public float S = 1f;
        public Func<GameItem, bool> HasInstalled;
        public event EventHandler SelChanged;

        int _scroll;
        int _hover = -1;
        bool _drag;
        int _dragY, _dragScroll;
        public float FontFactor = 1f;

        public GameList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = P.Panel;
            TabStop = true;
        }

        int Sx(float v) { return (int)Math.Round(v * S); }
        int RowH { get { return Sx(44f); } }
        int ContentH { get { return Items.Count * RowH; } }
        int MaxScroll { get { int m = ContentH - Height; return m < 0 ? 0 : m; } }
        int ThumbW { get { return Sx(5f); } }
        int ThumbH { get { int h = Height * Height / Math.Max(1, ContentH); int min = Sx(22f); return h < min ? min : h; } }

        void Clamp() { if (_scroll > MaxScroll) _scroll = MaxScroll; if (_scroll < 0) _scroll = 0; }

        public void SetItems(List<GameItem> items, int sel)
        {
            Items = items;
            Sel = sel;
            _hover = -1;
            _drag = false;
            _scroll = 0;
            if (Sel >= 0) EnsureVisible(Sel);
            Invalidate();
        }

        public void SetSel(int i)
        {
            Sel = i;
            EnsureVisible(i);
            Invalidate();
        }

        public void EnsureVisible(int idx)
        {
            if (idx < 0) return;
            if (Height <= 0) { _scroll = 0; return; }
            int top = idx * RowH, bot = top + RowH;
            if (top < _scroll) _scroll = top;
            if (bot > _scroll + Height) _scroll = bot - Height;
            Clamp();
        }

        int HitRow(int y)
        {
            if (y < 0 || y >= Height) return -1;
            int i = (y + _scroll) / RowH;
            if (i < 0 || i >= Items.Count) return -1;
            return i;
        }

        bool InScrollbar(int x) { return MaxScroll > 0 && x >= Width - Sx(12f); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag)
            {
                int track = Height - ThumbH;
                if (track < 1) track = 1;
                _scroll = _dragScroll + (int)((double)(e.Y - _dragY) * MaxScroll / track);
                Clamp();
                Invalidate();
                return;
            }
            int h = InScrollbar(e.X) ? -1 : HitRow(e.Y);
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (InScrollbar(e.X))
            {
                _drag = true; _dragY = e.Y; _dragScroll = _scroll;
                return;
            }
            int r = HitRow(e.Y);
            if (r >= 0 && r != Sel)
            {
                Sel = r;
                Invalidate();
                if (SelChanged != null) SelChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _drag = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= (e.Delta * 2 / 120) * RowH;
            Clamp();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int n = Items.Count;
                if (n == 0) return;
                int s = Sel;
                if (s < 0) s = 0;
                else s = e.KeyCode == Keys.Down ? Math.Min(n - 1, s + 1) : Math.Max(0, s - 1);
                if (s != Sel)
                {
                    Sel = s;
                    EnsureVisible(s);
                    Invalidate();
                    if (SelChanged != null) SelChanged(this, EventArgs.Empty);
                }
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bb = new SolidBrush(P.Panel)) g.FillRectangle(bb, 0, 0, Width, Height);
            int rowH = RowH;
            int rightLimit = MaxScroll > 0 ? Width - Sx(12f) : Width;
            Font fName = new Font("Microsoft YaHei UI", 10f * FontFactor);
            Font fNameBold = new Font("Microsoft YaHei UI", 10f * FontFactor, FontStyle.Bold);
            Font fSub = new Font("Microsoft YaHei UI", 8f * FontFactor);
            Font fBadge = new Font("Microsoft YaHei UI", 8.5f * FontFactor);
            try
            {
                int first = Math.Max(0, _scroll / rowH);
                for (int i = first; i < Items.Count; i++)
                {
                    int y = i * rowH - _scroll;
                    if (y >= Height) break;
                    if (y + rowH <= 0) continue;
                    GameItem it = Items[i];
                    bool sel = (i == Sel);
                    bool hov = (i == _hover);
                    Rectangle rr = new Rectangle(Sx(2f), y + Sx(2f), rightLimit - Sx(2f), rowH - Sx(4f));
                    if (sel || hov)
                    {
                        using (GraphicsPath path = P.RoundRect(rr, Sx(8f)))
                        using (SolidBrush b = new SolidBrush(sel ? P.RowSel : P.RowHover)) g.FillPath(b, path);
                    }
                    if (sel)
                    {
                        RectangleF bar = new RectangleF(Sx(2f), y + Sx(9f), Sx(3f), rowH - Sx(18f));
                        using (GraphicsPath bp = P.RoundRect(bar, Sx(1.5f)))
                        using (SolidBrush b = new SolidBrush(P.Accent)) g.FillPath(b, bp);
                    }
                    int textX = Sx(12f);
                    bool inst = false;
                    if (HasInstalled != null) { try { inst = HasInstalled(it); } catch { } }
                    if (inst)
                    {
                        using (SolidBrush b = new SolidBrush(P.Good))
                            g.FillEllipse(b, Sx(11f), y + rowH / 2 - Sx(4f), Sx(7f), Sx(7f));
                        textX = Sx(23f);
                    }
                    string badge;
                    Color badgeCol;
                    if (it.Preset != null && !it.Planned) { badge = "已支持"; badgeCol = P.Accent; }
                    else if (it.Planned) { badge = "即将支持"; badgeCol = P.PlannedBlue; }
                    else { badge = "未支持"; badgeCol = P.Faint; }
                    Size bs = TextRenderer.MeasureText(g, badge, fBadge);
                    int bw = bs.Width;
                    Rectangle br = new Rectangle(rightLimit - Sx(8f) - bw, y + Sx(12f), bw + 2, rowH - Sx(16f));
                    TextRenderer.DrawText(g, badge, fBadge, br, badgeCol,
                        TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int nameW = rightLimit - Sx(8f) - bw - Sx(8f) - textX;
                    if (nameW < 10) nameW = 10;
                    Color nameCol = (it.Preset != null && !it.Planned) ? P.Text : Color.FromArgb(150, 150, 162);
                    TextRenderer.DrawText(g, it.Name, sel ? fNameBold : fName, new Rectangle(textX, y + Sx(5f), nameW, Sx(20f)),
                        nameCol, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    string sub = string.IsNullOrEmpty(it.AppId) ? (it.Custom ? "自定义目录" : "") : ("AppID " + it.AppId);
                    if (it.Planned) sub = "AppID " + it.AppId + " · 即将支持";
                    TextRenderer.DrawText(g, sub, fSub, new Rectangle(textX, y + Sx(24f), nameW, Sx(16f)),
                        P.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                }
                if (MaxScroll > 0)
                {
                    int trackX = Width - ThumbW - Sx(3f);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(34, 34, 44)))
                    using (GraphicsPath tp = P.RoundRect(new RectangleF(trackX, 0, ThumbW, Height), ThumbW / 2f))
                        g.FillPath(tb, tp);
                    int th = ThumbH;
                    int ty = (int)((double)_scroll / MaxScroll * (Height - th));
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(76, 76, 92)))
                    using (GraphicsPath sp = P.RoundRect(new RectangleF(trackX, ty, ThumbW, th), ThumbW / 2f))
                        g.FillPath(sb, sp);
                }
            }
            finally
            {
                fName.Dispose(); fNameBold.Dispose(); fSub.Dispose(); fBadge.Dispose();
            }
        }
    }

    // v2.3: mouse wheel over the right panel scrolls the component/mod list even
    // when keyboard focus is still on the left GameList (or any other child).
    class WheelMessageFilter : IMessageFilter
    {
        public MainForm Form;
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || Form == null) return false;   // WM_MOUSEWHEEL
            try
            {
                if (!Form.Enabled || !Form.Visible || Form.IsDisposed) return false;
                long lp = m.LParam.ToInt64();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                return Form.HandleRightWheelScreen(new Point(sx, sy), delta);
            }
            catch { return false; }
        }
    }

    // -------------------------------------------------------------- main form
    class MainForm : Form
    {
        const int LOGIC_W = 800;
        const int LOGIC_H = 690;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        float _s = 1f;
        List<Preset> _presets = new List<Preset>();
        bool _presetsLoading;
        bool _presetsLoaded;
        string _presetsError = "";
        string _presetsSource = "";
        // v2.2 refresh-all state (refresh button / F5) + user-unchecked memory
        bool _refreshActive;
        int _refreshPending;
        List<string> _refreshErrors = new List<string>();
        string _refreshPresetErr = "";
        HashSet<string> _explicitUnchecked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<GameItem> _items = new List<GameItem>();
        int _sel = -1;
        bool[] _checked = new bool[0];
        bool _busy;
        string _busyText = "正在处理…";
        int _progress = -1;
        string _status = "";
        Color _statusColor = P.Sub;
        bool _confirmAll;
        int _hoverCard = -1;          // preset component index
        bool _modsExpanded = true;    // collapsible MOD section in the right panel
        bool _hoverModHeader;
        // v2.3: right panel (core components + MOD header + MOD cards) scrolls as
        // one clipped content area. _rRightView is the visible viewport; layout is
        // computed in content coordinates starting at 0 and shifted by -_rScroll.
        Rectangle _rRightView;
        int _rScroll;
        bool _rScrollDrag;
        int _rScrollDragY, _rScrollDragScroll;
        WheelMessageFilter _wheelFilter;

        // Radmin VPN strip state
        List<ToolDef> _toolsList = new List<ToolDef>();
        bool _toolsLoading;
        bool _toolsLoaded;
        string _toolsError = "";
        string _toolsSource = "";
        ToolDef _radminTool;
        RadminInfo _radmin;
        bool _radminChecking;
        bool _radminBusy;
        int _radminProgress = -1;
        string _radminMsg = "";
        Color _radminMsgColor = P.Sub;

        // v1.4 auto-update state
        UpdateInfo _update;
        bool _updateBusy;
        string _updateError = "";
        string _updateBusyCaption = "";

        GameList _list;
        FlatButton _btnScan, _btnClose, _btnPick, _btnInstall, _btnUnAll, _btnCloseBottom;
        FlatButton _btnSettings, _btnUpdate, _btnAnalyse;
        bool _analyseBusy;
        // v1.5 window controls: minimize (taskbar) + maximize/restore (zoomed = scaled up
        // to the largest size that fits the working area, keeping the 800:690 aspect)
        FlatButton _btnMin, _btnMax;
        bool _zoomed;
        float _baseS = 1f;
        Rectangle _zoomRestoreBounds;
        FlatButton _btnRadminRefresh, _btnRadminInstall, _btnRadminRun;
        // v2.3: enough slots for the card 详情/卸载 buttons on long presets (Defilade has 8 components now)
        FlatButton[] _btnCardUn = new FlatButton[16];
        FlatButton[] _btnCardDetail = new FlatButton[16];

        Font _fTitle, _fSub, _fCaption, _fBody, _fSmall, _fButton, _fLogo, _fClose, _fListName, _fCardName, _fTiny, _fCheck, _fGameTitle, _fMiniButton;

        RectangleF _rLeftPanel, _rRightPanel, _rRadminStrip;

        public MainForm()
        {
            Text = "SteamLAN 管理器";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;
            _baseS = _s;

            _fTitle = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold);
            _fSub = new Font("Microsoft YaHei UI", 9f);
            _fCaption = new Font("Microsoft YaHei UI", 9f);
            _fBody = new Font("Microsoft YaHei UI", 9.5f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fButton = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _fLogo = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            _fClose = new Font("Microsoft YaHei UI", 12f);
            _fListName = new Font("Microsoft YaHei UI", 10f);
            _fCardName = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _fTiny = new Font("Microsoft YaHei UI", 8f);
            _fCheck = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _fGameTitle = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            _fMiniButton = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);

            _list = new GameList();
            _list.SelChanged += delegate(object s, EventArgs e) { OnSelectionChanged(); };
            _list.HasInstalled = delegate(GameItem it) { return AnyInstalled(it); };
            Controls.Add(_list);
            _wheelFilter = new WheelMessageFilter();
            _wheelFilter.Form = this;
            Application.AddMessageFilter(_wheelFilter);

            _btnScan = MakeButton("↻ 刷新", _fButton, true);
            _btnClose = MakeButton("×", _fClose, false);
            _btnMax = MakeButton("□", _fClose, false);
            _btnMin = MakeButton("—", _fClose, false);
            _btnPick = MakeButton("选择目录…", _fButton, false);
            _btnInstall = MakeButton("安装所选", _fButton, true);
            _btnUnAll = MakeButton("全部卸载", _fButton, false);
            _btnCloseBottom = MakeButton("关闭", _fButton, false);
            _btnRadminRefresh = MakeButton("刷新", _fMiniButton, false);
            _btnRadminInstall = MakeButton("安装 Radmin VPN…", _fMiniButton, true);
            _btnRadminRun = MakeButton("运行", _fMiniButton, true);
            _btnSettings = MakeButton("设置", _fMiniButton, false);
            _btnUpdate = MakeButton("发现新版本", _fMiniButton, true);
            _btnUpdate.Visible = false;
            _btnAnalyse = MakeButton("分析这个游戏", _fButton, false);
            Controls.Add(_btnAnalyse);
            Controls.Add(_btnScan);
            Controls.Add(_btnClose);
            Controls.Add(_btnMax);
            Controls.Add(_btnMin);
            Controls.Add(_btnPick);
            Controls.Add(_btnInstall);
            Controls.Add(_btnUnAll);
            Controls.Add(_btnCloseBottom);
            Controls.Add(_btnRadminRefresh);
            Controls.Add(_btnRadminInstall);
            Controls.Add(_btnRadminRun);
            Controls.Add(_btnSettings);
            Controls.Add(_btnUpdate);
            for (int i = 0; i < _btnCardUn.Length; i++)
            {
                _btnCardUn[i] = MakeMiniUninstall(i);
                _btnCardDetail[i] = MakeMiniDetail(i);
                // wheel over the card action buttons should still scroll the right panel
                _btnCardUn[i].MouseWheel += delegate(object s, MouseEventArgs e) { ScrollRightByWheel(e.Delta); };
                _btnCardDetail[i].MouseWheel += delegate(object s, MouseEventArgs e) { ScrollRightByWheel(e.Delta); };
            }
            _rRightView = RightViewRect();

            _btnScan.Click += delegate(object s, EventArgs e) { OnRefresh(); };
            _btnClose.Click += delegate(object s, EventArgs e) { if (!_busy && !_radminBusy && !_updateBusy) Close(); };
            _btnMin.Click += delegate(object s, EventArgs e) { WindowState = FormWindowState.Minimized; };
            _btnMax.Click += delegate(object s, EventArgs e) { ToggleZoom(); };
            _btnCloseBottom.Click += delegate(object s, EventArgs e) { if (!_busy && !_radminBusy && !_updateBusy) Close(); };
            _btnPick.Click += delegate(object s, EventArgs e) { OnPickDir(); };
            _btnInstall.Click += delegate(object s, EventArgs e) { OnPrimary(); };
            _btnUnAll.Click += delegate(object s, EventArgs e) { OnUninstallAll(); };
            _btnRadminRefresh.Click += delegate(object s, EventArgs e) { if (!_busy && !_radminBusy && !_updateBusy && !_radminChecking) StartRadminCheck(); };
            _btnRadminInstall.Click += delegate(object s, EventArgs e) { OnRadminInstallClick(); };
            _btnRadminRun.Click += delegate(object s, EventArgs e) { OnRadminRunClick(); };
            _btnSettings.Click += delegate(object s, EventArgs e) { OnSettings(); };
            _btnUpdate.Click += delegate(object s, EventArgs e) { OnUpdateClick(); };
            _btnAnalyse.Click += delegate(object s, EventArgs e) { OnAnalyseClick(); };

            _btnAnalyse.Radius = 11f;
            _btnScan.Radius = 8f;
            _btnClose.Radius = 8f;
            _btnMax.Radius = 8f;
            _btnMin.Radius = 8f;
            _btnPick.Radius = 8f;
            _btnInstall.Radius = 11f;
            _btnUnAll.Radius = 11f;
            _btnCloseBottom.Radius = 11f;
            _btnRadminRefresh.Radius = 8f;
            _btnRadminInstall.Radius = 8f;
            _btnRadminRun.Radius = 8f;
            _btnSettings.Radius = 8f;
            _btnUpdate.Radius = 8f;
            _btnInstall.Accent = true;
            _btnRadminInstall.Accent = true;
            _btnRadminRun.Accent = true;
            _btnUpdate.Accent = true;

            RefreshLocal(true);
            StartPresetFetch(true);

            this.Shown += delegate(object s, EventArgs e)
            {
                try { _list.Focus(); } catch { }
                StartToolsFetch();
                StartRadminCheck();
                StartUpdateCheck();
            };
        }

        FlatButton MakeButton(string caption, Font font, bool accent)
        {
            FlatButton b = new FlatButton();
            b.Caption = caption;
            b.Font = font;
            b.Accent = accent;
            return b;
        }

        FlatButton MakeMiniUninstall(int idx)
        {
            FlatButton b = new FlatButton();
            b.Caption = "卸载";
            b.Font = new Font("Microsoft YaHei UI", 8.5f);
            b.BackColor = P.CardBg;
            b.Radius = 7f;
            b.Visible = false;
            b.Click += delegate(object s, EventArgs e) { OnUninstallComponent(idx); };
            Controls.Add(b);
            return b;
        }

        FlatButton MakeMiniDetail(int idx)
        {
            FlatButton b = new FlatButton();
            b.Caption = "详情";
            b.Font = new Font("Microsoft YaHei UI", 8.5f);
            b.BackColor = P.CardBg;
            b.Radius = 7f;
            b.Visible = false;
            b.Click += delegate(object s, EventArgs e) { OnShowComponentDetail(idx); };
            Controls.Add(b);
            return b;
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        // v1.5: rebuild fonts when the layout scale changes (zoomed / restored)
        void RebuildFonts()
        {
            float f = _s / _baseS;
            if (f < 0.1f) f = 1f;
            _fTitle = new Font("Microsoft YaHei UI", 18f * f, FontStyle.Bold);
            _fSub = new Font("Microsoft YaHei UI", 9f * f);
            _fCaption = new Font("Microsoft YaHei UI", 9f * f);
            _fBody = new Font("Microsoft YaHei UI", 9.5f * f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f * f);
            _fButton = new Font("Microsoft YaHei UI", 10f * f, FontStyle.Bold);
            _fLogo = new Font("Microsoft YaHei UI", 11.5f * f, FontStyle.Bold);
            _fClose = new Font("Microsoft YaHei UI", 12f * f);
            _fListName = new Font("Microsoft YaHei UI", 10f * f);
            _fCardName = new Font("Microsoft YaHei UI", 10f * f, FontStyle.Bold);
            _fTiny = new Font("Microsoft YaHei UI", 8f * f);
            _fCheck = new Font("Microsoft YaHei UI", 10f * f, FontStyle.Bold);
            _fGameTitle = new Font("Microsoft YaHei UI", 13f * f, FontStyle.Bold);
            _fMiniButton = new Font("Microsoft YaHei UI", 9f * f, FontStyle.Bold);
            _btnScan.Font = _fButton;
            _btnClose.Font = _fClose;
            _btnMax.Font = _fClose;
            _btnMin.Font = _fClose;
            _btnPick.Font = _fButton;
            _btnInstall.Font = _fButton;
            _btnUnAll.Font = _fButton;
            _btnCloseBottom.Font = _fButton;
            _btnRadminRefresh.Font = _fMiniButton;
            _btnRadminInstall.Font = _fMiniButton;
            _btnRadminRun.Font = _fMiniButton;
            _btnSettings.Font = _fMiniButton;
            _btnUpdate.Font = _fMiniButton;
            _btnAnalyse.Font = _fButton;
            Font fMini = new Font("Microsoft YaHei UI", 8.5f * f);
            for (int i = 0; i < _btnCardUn.Length; i++)
            {
                _btnCardUn[i].Font = fMini;
                _btnCardDetail[i].Font = fMini;
            }
            if (_list != null) { _list.FontFactor = f; _list.Invalidate(); }
        }

        // -------------------------------------------------------- scan/fetch
        // v2.2: the prominent 刷新 button / F5 re-runs every startup flow
        // (presets + tools + manager update + upstream versions + Radmin + local
        // scan) without restarting; checked components are preserved.
        void OnRescan() { OnRefresh(); }

        void OnRefresh()
        {
            if (_busy || _radminBusy || _updateBusy || _refreshActive || _presetsLoading) return;
            _refreshActive = true;
            _refreshPending = 0;
            _refreshErrors.Clear();
            _refreshPresetErr = "";
            Dictionary<string, bool> keep = CaptureChecked();
            RefreshLocal(false, keep);
            SetStatus("正在刷新…（presets / 游戏列表 / 管理器更新 / 上游版本 / Radmin VPN）", P.Sub);
            UpdateUi();
            StartPresetFetch(false, true);
            StartToolsFetch(true);
            if (!_radminChecking) StartRadminCheck(true);
            StartUpdateCheck(true, true);
        }

        Dictionary<string, bool> CaptureChecked()
        {
            Dictionary<string, bool> d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            GameItem it = Selected;
            if (it == null || it.Preset == null) return d;
            for (int i = 0; i < it.Preset.Components.Count && i < _checked.Length; i++)
                d[it.Preset.Components[i].Id] = _checked[i];
            return d;
        }

        void RefreshStepDone(string label, string err)
        {
            if (!_refreshActive) return;
            if (!string.IsNullOrEmpty(err)) _refreshErrors.Add(label + "：" + GitHubMirror.ShortErr(err, 70));
            _refreshPending--;
            if (_refreshPending > 0) return;
            _refreshPending = 0;
            _refreshActive = false;
            string time = DateTime.Now.ToString("HH:mm");
            if (!string.IsNullOrEmpty(_refreshPresetErr))
                SetStatus("✗ 刷新失败：presets 加载失败（" + GitHubMirror.ShortErr(_refreshPresetErr, 120) + "），已保留旧数据", P.Err);
            else if (_refreshErrors.Count > 0)
                SetStatus("已刷新（部分失败：" + string.Join("；", _refreshErrors.ToArray()) + "）· presets 更新于 " + time + " · 来源：" + SourceShort(), P.Warn);
            else
                SetStatus("✓ 已刷新 · presets 更新于 " + time + " · 来源：" + SourceShort(), P.Good);
            UpdateUi();
        }

        // -------------------------------------------------------- Radmin VPN
        void StartToolsFetch(bool forRefresh = false)
        {
            if (forRefresh) _refreshPending++;
            _toolsLoading = true;
            _toolsError = "";
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                string src, err;
                List<ToolDef> list = ToolClient.Load(out src, out err);
                UiInvoke(delegate { ToolsFetchFinished(list, src, err, forRefresh); });
            });
        }

        void ToolsFetchFinished(List<ToolDef> list, string src, string err, bool forRefresh = false)
        {
            if (IsDisposed) return;
            _toolsLoading = false;
            if (err != null)
            {
                _toolsLoaded = false;
                _toolsError = err;
                _toolsSource = "";
                _toolsList = new List<ToolDef>();
                _radminTool = null;
            }
            else
            {
                _toolsLoaded = true;
                _toolsError = "";
                _toolsSource = src;
                _toolsList = list;
                _radminTool = ToolClient.Find(list, "radmin-vpn");
                if (_radminTool == null) _toolsError = "工具列表里没有 radmin-vpn";
            }
            UpdateUi();
            if (forRefresh) RefreshStepDone("工具列表", err);
        }

        void StartRadminCheck(bool forRefresh = false)
        {
            if (_radminBusy) return;
            if (forRefresh) _refreshPending++;
            _radminChecking = true;
            _radminMsg = "正在检测 Radmin VPN…";
            _radminMsgColor = P.Sub;
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                RadminInfo info = null;
                Exception err = null;
                try { info = Core.DetectRadmin(); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { RadminCheckFinished(info, err, forRefresh); });
            });
        }

        void RadminCheckFinished(RadminInfo info, Exception err, bool forRefresh = false)
        {
            if (IsDisposed) return;
            _radminChecking = false;
            _radminMsg = "";
            if (err != null)
            {
                _radmin = new RadminInfo();
                _radminMsg = "检测失败：" + err.Message;
                _radminMsgColor = P.Err;
            }
            else
            {
                _radmin = info;
            }
            UpdateUi();
            if (forRefresh) RefreshStepDone("Radmin VPN", err != null ? err.Message : null);
        }

        void RadminProgress(int p, string msg)
        {
            UiInvoke(delegate
            {
                if (IsDisposed) return;
                _radminProgress = p;
                _radminMsg = msg;
                _radminMsgColor = P.Sub;
                UpdateUi();
            });
        }

        void OnRadminInstallClick()
        {
            if (_busy || _radminBusy || _updateBusy || _radminChecking) return;
            if (_radmin != null && _radmin.Installed) return;
            if (!_toolsLoaded || _radminTool == null)
            {
                _radminMsg = "没有可用的 Radmin VPN 工具数据（" + (_toolsError ?? "presets/tools.json 未加载") + "）。点「刷新」重试。";
                _radminMsgColor = P.Err;
                UpdateUi();
                return;
            }
            using (RadminInstallDialog dlg = new RadminInstallDialog(_radminTool))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.Choice == 2) StartRadminManual();
                else if (dlg.Choice == 1) StartRadminSilent(dlg.ChosenDir);
            }
        }

        // Installed but not running: start the Radmin VPN GUI (RvRvpnGui.exe found in
        // the install dir) and re-check until the process shows up.
        void OnRadminRunClick()
        {
            if (_busy || _radminBusy || _updateBusy || _radminChecking) return;
            if (_radmin == null || !_radmin.Installed || _radmin.Running) return;
            string exe = _radmin.ExePath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
                exe = Core.FindRadminExe(_radmin.InstallDir);
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                _radminMsg = "✗ 启动失败：找不到 Radmin VPN 主程序（RvRvpnGui.exe）。安装位置：" + (_radmin.InstallDir ?? "(未知)");
                _radminMsgColor = P.Err;
                UpdateUi();
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                string wd = "";
                try { wd = Path.GetDirectoryName(exe); } catch { }
                if (!string.IsNullOrEmpty(wd)) psi.WorkingDirectory = wd;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                _radminMsg = "✗ 启动失败：" + ex.Message;
                _radminMsgColor = P.Err;
                UpdateUi();
                return;
            }
            _radminMsg = "正在启动 Radmin VPN…";
            _radminMsgColor = P.Sub;
            _radminBusy = true;
            _radminProgress = -1;
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                RadminInfo info = null;
                try
                {
                    for (int i = 0; i < 16; i++)
                    {
                        Thread.Sleep(400);
                        info = Core.DetectRadminRaw();
                        if (info.Running) break;
                    }
                }
                catch { }
                UiInvoke(delegate { FinishRadminRun(info); });
            });
        }

        void FinishRadminRun(RadminInfo info)
        {
            if (IsDisposed) return;
            _radminBusy = false;
            if (info != null) _radmin = info;
            if (_radmin != null && _radmin.Installed && _radmin.Running)
            {
                _radminMsg = "✓ Radmin VPN 已启动（运行中）";
                _radminMsgColor = P.Good;
            }
            else
            {
                _radminMsg = "✗ 启动失败：已尝试运行 Radmin VPN，但没有检测到它的进程（RvRvpnGui）；请稍后点「刷新」。";
                _radminMsgColor = P.Err;
            }
            UpdateUi();
        }

        // ------------------------------------------------- static analysis (v1.7)
        void OnAnalyseClick()
        {
            if (_busy || _radminBusy || _updateBusy || _analyseBusy) return;
            GameItem it = Selected;
            if (it == null || string.IsNullOrEmpty(it.Dir) || !Directory.Exists(it.Dir))
            {
                SetStatus("请先在左侧选择一个游戏（或点「选择目录…」）。", P.Warn);
                return;
            }
            _analyseBusy = true;
            SetStatus("正在分析 " + it.Name + "…（只读，不启动游戏）", P.Sub);
            UpdateUi();
            string adir = it.Dir;
            string aappid = it.AppId ?? "";
            string aname = it.Name ?? "";
            bool unknown = it.Preset == null || !it.Preset.IsSupported;
            string knownExe = it.Preset != null ? (it.Preset.GameExe ?? "") : "";
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                GameAnalysis res = null;
                Exception err = null;
                try { res = GameAnalyzer.Analyse(adir, aappid, true); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { AnalyseFinished(res, err, adir, aname, aappid, unknown, knownExe); });
            });
        }

        void AnalyseFinished(GameAnalysis res, Exception err, string dir, string name, string appId, bool unknown, string knownExe)
        {
            if (IsDisposed) return;
            _analyseBusy = false;
            if (err != null)
            {
                SetStatus("✗ 分析失败：" + err.Message, P.Err);
                UpdateUi();
                return;
            }
            SetStatus("✓ 分析完成：" + res.Method + "（" + res.Confidence + "%）" +
                      (unknown ? " · 推荐：" + TryFlow.MethodLabel(res.Recommend) : "") + " —— 见弹窗", P.Good);
            UpdateUi();
            bool changed = false, draft = false;
            using (AnalyseDialog dlg = new AnalyseDialog(res, dir, name, appId, unknown, knownExe))
            {
                dlg.ShowDialog(this);
                changed = dlg.Changed;
                draft = dlg.DraftSaved;
            }
            if (draft) { OnRescan(); }
            else if (changed) { UpdateUi(); }
        }

        // ------------------------------------------------- settings / update (v1.4)
        void OnSettings()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            using (SettingsDialog dlg = new SettingsDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!string.IsNullOrEmpty(dlg.Message)) SetStatus(dlg.Message, dlg.MessageIsError ? P.Err : P.Good);
                UpdateUi();
            }
        }

        void StartUpdateCheck(bool force = false, bool forRefresh = false)
        {
            string dis = Environment.GetEnvironmentVariable("STEAMLAN_UPDATE_DISABLE");
            if (!string.IsNullOrEmpty(dis) && dis.Trim() == "1") return;
            if (forRefresh) _refreshPending++;
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                string src, err;
                UpdateInfo info = UpdateClient.Load(out src, out err);
                UiInvoke(delegate { UpdateCheckFinished(info, src, err, force, forRefresh); });
            });
        }

        void UpdateCheckFinished(UpdateInfo info, string src, string err, bool force = false, bool forRefresh = false)
        {
            if (IsDisposed) return;
            if (err != null || info == null)
            {
                // silent on startup: do not bother the user if the check fails
                if (forRefresh) RefreshStepDone("管理器更新", err ?? "检查失败");
                return;
            }
            bool newer = UpdateClient.IsNewer(info.Version, Core.Version);
            if (newer)
            {
                _update = info;
                _updateError = "";
            }
            else if (force || forRefresh)
            {
                _update = null;
                _updateError = "";
            }
            UpdateUi();
            if (forRefresh) RefreshStepDone("管理器更新", null);
        }

        void OnUpdateClick()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            if (_update == null || !UpdateClient.IsNewer(_update.Version, Core.Version)) return;
            UpdateInfo info = _update;
            _updateBusy = true;
            _updateError = "";
            _updateBusyCaption = "正在下载更新 v" + info.Version + "…";
            SetStatus("正在下载更新 v" + info.Version + "…", P.Sub);
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                string tmpdir = Path.Combine(Path.GetTempPath(), "SteamLAN_update_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                string staged = Path.Combine(tmpdir, "SteamLAN-Manager-v" + info.Version + ".exe");
                Exception err = null;
                try
                {
                    Directory.CreateDirectory(tmpdir);
                    string usedUrl; bool usedMirror;
                    UpdateClient.DownloadVerified(info, staged, delegate(long done, long total)
                    {
                        if (total <= 0) total = info.Size;
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        UiInvoke(delegate
                        {
                            if (IsDisposed) return;
                            _updateBusyCaption = "正在下载更新 v" + info.Version + " " + pct + "%";
                            UpdateUi();
                        });
                    }, out usedUrl, out usedMirror);
                    UiInvoke(delegate
                    {
                        if (IsDisposed) return;
                        _updateBusyCaption = "正在替换并重启…";
                        UpdateUi();
                    });
                    ApplySelfUpdate(staged);
                }
                catch (Exception ex) { err = ex; }
                finally
                {
                    try { if (Directory.Exists(tmpdir)) Directory.Delete(tmpdir, true); } catch { }
                }
                if (err != null)
                {
                    string msg = err.Message;
                    UiInvoke(delegate
                    {
                        if (IsDisposed) return;
                        _updateBusy = false;
                        _updateError = msg;
                        SetStatus("✗ 更新失败：" + msg + "（当前版本不受影响）", P.Err);
                        UpdateUi();
                    });
                }
            });
        }

        // Rename the running exe -> "<exe>.old", put the staged exe in place, start
        // it, then exit this process.  On failure the old exe is left/restored intact.
        static void ApplySelfUpdate(string stagedPath)
        {
            Mutex mx = Core.SelfUpdateMutex();
            bool owned = false;
            try
            {
                if (mx != null)
                {
                    try { owned = mx.WaitOne(5000); }
                    catch (AbandonedMutexException) { owned = true; }
                    if (!owned) throw new Exception("另一个管理器实例正在更新，请稍后重试");
                }
                ApplySelfUpdateLocked(stagedPath);
            }
            finally
            {
                if (owned) { try { mx.ReleaseMutex(); } catch { } }
                if (mx != null) { try { mx.Dispose(); } catch { } }
            }
        }

        static void ApplySelfUpdateLocked(string stagedPath)
        {
            string cur = Core.ExePath();
            string old = cur + ".old";
            try
            {
                if (File.Exists(old)) File.Delete(old);
            }
            catch
            {
                old = cur + ".old-" + Process.GetCurrentProcess().Id;
                try { if (File.Exists(old)) File.Delete(old); } catch { }
            }
            bool movedOld = false;
            string incoming = cur + ".new";
            try
            {
                // Copy next to the current exe first: %TEMP% may be on another volume
                // and File.Move cannot cross volumes.
                try
                {
                    if (File.Exists(incoming)) File.Delete(incoming);
                    File.Copy(stagedPath, incoming, true);
                }
                catch (Exception ex0)
                {
                    throw new Exception("写入新版本失败（可能没有目录写入权限）：" + ex0.Message);
                }
                File.Move(cur, old);
                movedOld = true;
                try
                {
                    File.Move(incoming, cur);
                }
                catch (Exception ex2)
                {
                    try { File.Move(old, cur); movedOld = false; } catch { }
                    try { if (File.Exists(incoming)) File.Delete(incoming); } catch { }
                    throw new Exception("写入新版本失败（可能没有目录写入权限）：" + ex2.Message);
                }
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = cur;
                    string wd = "";
                    try { wd = Path.GetDirectoryName(cur); } catch { }
                    if (!string.IsNullOrEmpty(wd)) psi.WorkingDirectory = wd;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch (Exception ex3)
                {
                    // the new exe could not be started: put the old one back so the
                    // caller's "failed, current version intact" message stays true.
                    try
                    {
                        if (File.Exists(cur)) File.Delete(cur);
                        File.Move(old, cur);
                        movedOld = false;
                    }
                    catch { }
                    throw new Exception("启动新版本失败（已尝试还原当前版本）：" + ex3.Message);
                }
                Environment.Exit(0);
            }
            catch (Exception)
            {
                if (movedOld && !File.Exists(cur))
                {
                    try { File.Move(old, cur); } catch { }
                }
                throw;
            }
        }

        void StartRadminSilent(string installDir)
        {
            ToolDef tool = _radminTool;
            _radminBusy = true;
            _radminProgress = 1;
            _radminMsg = "准备下载 Radmin VPN…";
            _radminMsgColor = P.Sub;
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                RadminOutcome res = null;
                try { res = Core.InstallRadmin(tool, installDir, true, RadminProgress); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { FinishRadminInstall(res, err, installDir, false); });
            });
        }

        void StartRadminManual()
        {
            ToolDef tool = _radminTool;
            _radminBusy = true;
            _radminProgress = 1;
            _radminMsg = "准备下载 Radmin VPN…";
            _radminMsgColor = P.Sub;
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                RadminOutcome res = null;
                try { res = Core.ManualInstallRadmin(tool, RadminProgress); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { FinishRadminInstall(res, err, null, true); });
            });
        }

        void FinishRadminInstall(RadminOutcome res, Exception err, string dir, bool manual)
        {
            if (IsDisposed) return;
            _radminBusy = false;
            _radminProgress = -1;
            if (err != null)
            {
                if (manual)
                {
                    // download failed before the wizard could start: open the official page
                    string page = _radminTool != null ? (_radminTool.DownloadPage ?? _radminTool.Homepage) : null;
                    bool opened = false;
                    if (!string.IsNullOrEmpty(page))
                    {
                        try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); opened = true; } catch { }
                    }
                    _radminMsg = (opened ? "下载失败（" : "下载失败：") + err.Message + (opened ? "）；已打开官方下载页，装好后点「刷新」。" : "");
                    _radminMsgColor = P.Err;
                }
                else
                {
                    _radminMsg = "✗ 安装失败：" + err.Message;
                    _radminMsgColor = P.Err;
                }
                UpdateUi();
                return;
            }
            RadminInfo after = res != null ? res.After : null;
            _radmin = after ?? new RadminInfo();
            if (after != null && after.Installed)
            {
                string where = string.IsNullOrEmpty(after.InstallDir) ? (dir ?? "") : after.InstallDir;
                _radminMsg = "✓ Radmin VPN 已安装" + (string.IsNullOrEmpty(after.VersionText()) ? "" : " " + after.VersionText()) +
                             (where.Length > 0 ? "（" + where + "）" : "");
                _radminMsgColor = P.Good;
            }
            else if (manual)
            {
                int rc = res != null ? res.ExitCode : -1;
                if (rc == 2 || rc == 5) { _radminMsg = "已取消手动安装。"; _radminMsgColor = P.Warn; }
                else { _radminMsg = "手动安装未完成（退出码 " + rc + "）；装好后点「刷新」。"; _radminMsgColor = P.Warn; }
            }
            else
            {
                _radminMsg = "安装器已结束，但没有检测到 Radmin VPN；请查看日志：" + (res != null ? res.LogPath : "");
                _radminMsgColor = P.Err;
            }
            UpdateUi();
        }

        void PaintRadminStrip(Graphics g)
        {
            using (GraphicsPath sp = P.RoundRect(_rRadminStrip, SF(12f)))
            {
                using (SolidBrush b = new SolidBrush(P.Panel)) g.FillPath(b, sp);
                using (Pen pen = new Pen(P.PanelBorder, Math.Max(1f, _s))) g.DrawPath(pen, sp);
            }
            int x = (int)_rRadminStrip.X + S(16);
            int y = (int)_rRadminStrip.Y;
            bool installed = _radmin != null && _radmin.Installed;
            string state = "";
            Color stateCol = P.Sub;
            if (_radminChecking) { state = "正在检测…"; stateCol = P.Sub; }
            else if (_radmin != null)
            {
                if (installed)
                {
                    state = "已安装 · " + (_radmin.Running ? "运行中" : "未运行") +
                            (string.IsNullOrEmpty(_radmin.VersionText()) ? "" : " · " + _radmin.VersionText());
                    stateCol = _radmin.Running ? P.Good : P.Sub;
                }
                else { state = "未安装"; stateCol = P.Warn; }
            }
            Size ts = TextRenderer.MeasureText(g, "Radmin VPN", _fCardName);
            DrawOne(g, "Radmin VPN", _fCardName, new Rectangle(x, y + S(7), ts.Width + S(4), S(20)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (state.Length > 0)
                DrawOne(g, state, _fSmall, new Rectangle(x + ts.Width + S(10), y + S(8), S(340), S(18)), stateCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            string detail = "";
            Color dc = P.Faint;
            if (_radminBusy)
            {
                detail = _radminMsg;
                dc = P.Sub;
            }
            else if (!string.IsNullOrEmpty(_radminMsg))
            {
                detail = _radminMsg;
                dc = _radminMsgColor;
            }
            else if (_radminChecking)
            {
                detail = "";
            }
            else if (!_toolsLoaded)
            {
                if (_toolsLoading) { detail = "正在读取工具列表（presets/tools.json）…"; dc = P.Sub; }
                else if (!string.IsNullOrEmpty(_toolsError)) { detail = "✗ 读取工具列表失败：" + _toolsError; dc = P.Err; }
            }
            else if (installed)
            {
                RadminInfo r = _radmin;
                StringBuilder sb = new StringBuilder();
                if (!string.IsNullOrEmpty(r.InstallDir)) sb.Append("位置：" + r.InstallDir);
                if (r.Service) sb.Append(sb.Length > 0 ? " · " : "").Append("服务 " + Core.RadminServiceName + " 已注册");
                if (r.Adapter) sb.Append(sb.Length > 0 ? " · " : "").Append("虚拟网卡已存在");
                detail = sb.ToString();
                dc = P.Faint;
            }
            else if (_radminTool != null)
            {
                string ver = _radminTool.Version;
                if (!string.IsNullOrEmpty(_radminTool.Build) && !string.Equals(_radminTool.Build, _radminTool.Version, StringComparison.OrdinalIgnoreCase))
                    ver += "（" + _radminTool.Build + "）";
                detail = "异地好友组虚拟局域网 · 版本 " + ver +
                         (_radminTool.Size > 0 ? " · " + Core.SizeText(_radminTool.Size) : "") +
                         " · 官网下载（失败回退 GitHub 镜像）";
                dc = P.Faint;
            }
            else if (!_toolsLoading)
            {
                detail = "没有可用的 Radmin VPN 工具数据";
                dc = P.Warn;
            }
            if (detail.Length > 0)
            {
                int reserve = installed ? S(112) : S(232);
                int maxW = (int)_rRadminStrip.Width - S(16) - S(16) - reserve;
                DrawOne(g, detail, _fTiny, new Rectangle(x, y + S(28), maxW, S(16)), dc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            if (_radminBusy && _radminProgress >= 0)
            {
                RectangleF bar = new RectangleF(_rRadminStrip.X + SF(16f), _rRadminStrip.Y + _rRadminStrip.Height - SF(9f), _rRadminStrip.Width - SF(32f), SF(3f));
                using (GraphicsPath bp = P.RoundRect(bar, SF(1.5f)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 44, 54))) g.FillPath(b, bp);
                int p = _radminProgress; if (p > 100) p = 100;
                if (p > 0)
                {
                    float fw = bar.Width * p / 100f;
                    if (fw < SF(3f)) fw = SF(3f);
                    using (GraphicsPath fp = P.RoundRect(new RectangleF(bar.X, bar.Y, fw, bar.Height), SF(1.5f)))
                    using (SolidBrush b = new SolidBrush(P.Accent)) g.FillPath(b, fp);
                }
            }
        }

        void RefreshLocal(bool initial, Dictionary<string, bool> keepChecked = null)
        {
            string prevDir = (_sel >= 0 && _sel < _items.Count) ? _items[_sel].Dir : null;
            _items = Core.ScanGames(_presets);
            _list.S = _s;
            _list.SetItems(_items, -1);
            int sel = -1;
            string envDir = Environment.GetEnvironmentVariable("STEAMLAN_GAME_DIR");
            if (!string.IsNullOrEmpty(envDir))
            {
                try
                {
                    string full = Path.GetFullPath(envDir);
                    for (int i = 0; i < _items.Count; i++)
                        if (string.Equals(_items[i].Dir, full, StringComparison.OrdinalIgnoreCase)) { sel = i; break; }
                }
                catch { }
            }
            if (sel < 0 && !initial && !string.IsNullOrEmpty(prevDir))
            {
                for (int i = 0; i < _items.Count; i++)
                    if (string.Equals(_items[i].Dir, prevDir, StringComparison.OrdinalIgnoreCase)) { sel = i; break; }
            }
            if (sel < 0)
            {
                for (int i = 0; i < _items.Count; i++)
                    if (_items[i].Preset != null && !_items[i].Planned) { sel = i; break; }
            }
            if (sel < 0 && !initial && !string.IsNullOrEmpty(prevDir))
            {
                for (int i = 0; i < _items.Count; i++)
                    if (string.Equals(_items[i].Dir, prevDir, StringComparison.OrdinalIgnoreCase)) { sel = i; break; }
            }
            if (sel < 0 && _items.Count > 0) sel = 0;
            _sel = sel;
            _list.SetSel(sel);
            _confirmAll = false;
            _rScrollDrag = false;
            ClampRightScroll(Selected != null ? Selected.Preset : null);
            ResetChecked(keepChecked);
            if (_presetsLoaded) SetDefaultStatus();
            UpdateUi();
        }

        void StartPresetFetch(bool initial, bool forRefresh = false)
        {
            if (_busy) return;
            if (forRefresh) _refreshPending++;
            _presetsLoading = true;
            if (!forRefresh) _presetsLoaded = false;
            _presetsError = "";
            string env = Environment.GetEnvironmentVariable("STEAMLAN_PRESETS_BASE");
            SetStatus(string.IsNullOrEmpty(env) ? "正在从 GitHub 读取兼容列表…" : ("正在读取兼容列表（" + env + "）…"), P.Sub);
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                string src, err;
                List<Preset> list = PresetClient.Load(out src, out err);
                UiInvoke(delegate { PresetFetchFinished(list, src, err, initial, forRefresh); });
            });
        }

        void PresetFetchFinished(List<Preset> list, string src, string err, bool initial, bool forRefresh = false)
        {
            if (IsDisposed) return;
            _presetsLoading = false;
            if (err != null)
            {
                bool keepOld = !initial && _presetsLoaded && _presets != null && _presets.Count > 0;
                if (keepOld)
                {
                    _presetsError = err;
                    SetStatus("✗ 刷新失败：presets 加载失败（" + GitHubMirror.ShortErr(err, 120) + "），已保留旧数据", P.Err);
                    UpdateUi();
                }
                else
                {
                    _presetsError = err;
                    _presetsLoaded = false;
                    _presets = new List<Preset>();
                    _presetsSource = "";
                    RefreshLocal(initial);
                    SetStatus("✗ 读取兼容列表失败（详见右栏提示）。", P.Err);
                    UpdateUi();
                }
                if (forRefresh) { _refreshPresetErr = err; RefreshStepDone("presets", err); }
                return;
            }
            Dictionary<string, bool> keep = CaptureChecked();
            _presets = list;
            _presetsSource = src;
            _presetsError = "";
            _presetsLoaded = true;
            RefreshLocal(initial, keep);
            SetDefaultStatus();
            UpdateUi();
            if (HasAnyUpstream()) StartUpstreamCheck(forRefresh, forRefresh);
            if (forRefresh) RefreshStepDone("presets", null);
        }

        // v2.2: upstream latest-version lookup (GitHub releases.atom -> api fallback,
        // direct -> mirrors, 10-min cache; force=true on the 刷新 button).
        bool HasAnyUpstream()
        {
            foreach (Preset p in _presets)
                foreach (ComponentDef c in p.Components)
                    if (c.Upstream != null) return true;
            return false;
        }

        void StartUpstreamCheck(bool force, bool forRefresh)
        {
            List<UpstreamConfig> ups = new List<UpstreamConfig>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Preset p in _presets)
                foreach (ComponentDef c in p.Components)
                    if (c.Upstream != null && seen.Add(c.Upstream.Repo.ToLowerInvariant())) ups.Add(c.Upstream);
            if (ups.Count == 0) return;
            if (forRefresh) _refreshPending++;
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Dictionary<string, string> tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> errs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (UpstreamConfig u in ups)
                {
                    string key = u.Repo.ToLowerInvariant();
                    try
                    {
                        string qsrc;
                        string tag = UpstreamClient.LatestTag(u, force, out qsrc);
                        if (string.IsNullOrEmpty(tag)) throw new Exception("没有解析到上游 tag");
                        tags[key] = tag;
                    }
                    catch (Exception ex) { errs[key] = ex.Message; }
                }
                UiInvoke(delegate { UpstreamCheckFinished(tags, errs, forRefresh); });
            });
        }

        void UpstreamCheckFinished(Dictionary<string, string> tags, Dictionary<string, string> errs, bool forRefresh)
        {
            if (IsDisposed) return;
            foreach (Preset p in _presets)
            {
                foreach (ComponentDef c in p.Components)
                {
                    if (c.Upstream == null) continue;
                    string key = c.Upstream.Repo.ToLowerInvariant();
                    string tag, err;
                    c.UpstreamChecked = true;
                    if (tags.TryGetValue(key, out tag) && !string.IsNullOrEmpty(tag))
                    {
                        string upver = UpstreamClient.VersionOfTag(tag);
                        if (Core.IsNewerVersion(c.Version, upver))
                        {
                            // repository fallback version is ahead of upstream (rare) -> keep repo version
                            c.UpstreamTag = "";
                            c.UpstreamVersion = "";
                            c.UpstreamError = "上游 " + tag + " 旧于仓库 v" + c.Version;
                        }
                        else
                        {
                            c.UpstreamTag = tag;
                            c.UpstreamVersion = upver;
                            c.UpstreamError = "";
                        }
                    }
                    else
                    {
                        c.UpstreamTag = "";
                        c.UpstreamVersion = "";
                        c.UpstreamError = errs.TryGetValue(key, out err) ? err : "上游查询失败";
                    }
                }
            }
            Dictionary<string, bool> keep = CaptureChecked();
            ResetChecked(keep);
            if (!_busy && !_radminBusy && !_updateBusy) SetDefaultStatus();
            UpdateUi();
            if (forRefresh) RefreshStepDone("上游版本", null);
        }

        string SourceShort()
        {
            string s = _presetsSource ?? "";
            if (s.Length == 0) return "";
            string lbl = PresetClient.SourceLabel(s);
            if (lbl == "GitHub 直连") return "GitHub";
            return lbl;
        }

        GameItem Selected { get { return (_sel >= 0 && _sel < _items.Count) ? _items[_sel] : null; } }

        void OnSelectionChanged()
        {
            _sel = _list.Sel;
            _confirmAll = false;
            _rScroll = 0;
            _rScrollDrag = false;
            _hoverCard = -1;
            _hoverModHeader = false;
            _explicitUnchecked.Clear();
            ResetChecked();
            SetDefaultStatus();
            UpdateUi();
        }

        // Default = not installed or update available. `keep` preserves the
        // previously checked components across upstream/refresh updates; a
        // component the user explicitly unchecked stays unchecked.
        void ResetChecked(Dictionary<string, bool> keep = null)
        {
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported)
            {
                _checked = new bool[0];
                return;
            }
            int n = it.Preset.Components.Count;
            bool[] c = new bool[n];
            for (int i = 0; i < n; i++)
            {
                ComponentDef comp = it.Preset.Components[i];
                bool v = !Core.IsInstalled(it.Dir, comp) || Core.HasUpdate(it.Dir, comp);
                bool prev;
                if (keep != null && keep.TryGetValue(comp.Id, out prev) && prev) v = true;
                if (_explicitUnchecked.Contains(comp.Id)) v = false;
                c[i] = v;
            }
            _checked = c;
        }

        bool AnyInstalled(GameItem it)
        {
            if (it == null || it.Preset == null) return false;
            foreach (ComponentDef c in it.Preset.Components)
                if (Core.IsInstalled(it.Dir, c)) return true;
            return false;
        }

        bool SelectedAnyInstalled()
        {
            GameItem it = Selected;
            if (it == null || it.Preset == null) return false;
            return AnyInstalled(it);
        }

        int CheckedCount()
        {
            int n = 0;
            for (int i = 0; i < _checked.Length; i++) if (_checked[i]) n++;
            return n;
        }

        void SetStatus(string text, Color color)
        {
            _status = text ?? "";
            _statusColor = color;
            Invalidate();
        }

        void SetDefaultStatus()
        {
            if (_presetsLoading)
            {
                SetStatus("正在从 GitHub 读取兼容列表…", P.Sub);
                return;
            }
            if (!_presetsLoaded)
            {
                SetStatus("✗ 读取兼容列表失败（详见右栏提示）。", P.Err);
                return;
            }
            GameItem it = Selected;
            if (_items.Count == 0)
            {
                SetStatus("没有找到 Steam 游戏。可点「选择目录…」手动选择游戏目录。", P.Warn);
                return;
            }
            if (it == null) { SetStatus("", P.Sub); return; }
            if (it.Preset == null) { SetStatus("", P.Sub); return; }
            if (it.Planned) { SetStatus("", P.Sub); return; }
            int total = it.Preset.Components.Count;
            int inst = 0, upd = 0;
            string upNote = "";
            foreach (ComponentDef c in it.Preset.Components)
            {
                if (Core.IsInstalled(it.Dir, c)) inst++;
                if (Core.HasUpdate(it.Dir, c))
                {
                    upd++;
                    if (upNote.Length == 0 && c.Upstream != null && !string.IsNullOrEmpty(c.UpstreamVersion))
                        upNote = "（" + Core.ComponentShortName(it.Preset, c.Id) + " → 上游 v" + c.UpstreamVersion + "，已自动勾选）";
                }
            }
            if (total == 0) SetStatus("这个预设没有可安装的组件。", P.Sub);
            else if (upd > 0) SetStatus("有 " + upd + " 个组件可更新" + (upNote.Length > 0 ? upNote : "（已自动勾选）") + "：点「更新所选」一键更新（先还原旧版再装新版）。", P.Accent);
            else if (inst == 0) SetStatus("勾选要安装的组件，点「安装所选」开始。", P.Sub);
            else if (inst >= total) SetStatus("已全部安装。Steam 切离线模式 → 启动游戏 → 多人游戏。", P.Sub);
            else SetStatus("已安装 " + inst + " / " + total + " 个组件，可继续勾选其余组件安装。", P.Sub);
        }

        void UpdateUi()
        {
            GameItem it = Selected;
            bool busy = _busy;
            bool rbusy = _radminBusy;
            bool ubusy = _updateBusy || _analyseBusy;
            bool locked = busy || rbusy || ubusy;
            bool supported = it != null && it.Preset != null && it.Preset.IsSupported;
            int n = supported ? it.Preset.Components.Count : 0;
            int cn = CheckedCount();

            _btnScan.Enabled = !locked;
            _btnClose.Enabled = !locked;
            _btnPick.Enabled = !locked;
            _btnCloseBottom.Enabled = !locked;
            _btnSettings.Enabled = !locked;
            _list.Enabled = !locked;

            // v1.4 auto-update pill (header, second row right)
            bool hasUpdate = _update != null && UpdateClient.IsNewer(_update.Version, Core.Version);
            _btnUpdate.Visible = hasUpdate;
            _btnUpdate.Enabled = hasUpdate && !locked;
            if (hasUpdate)
            {
                if (ubusy) _btnUpdate.Caption = _updateBusyCaption;
                else if (!string.IsNullOrEmpty(_updateError)) _btnUpdate.Caption = "重试更新 v" + _update.Version;
                else _btnUpdate.Caption = "发现新版本 v" + _update.Version + " · 立即更新";
            }
            int updChecked = 0;
            if (supported && it != null)
                for (int i = 0; i < it.Preset.Components.Count && i < _checked.Length; i++)
                    if (_checked[i] && Core.HasUpdate(it.Dir, it.Preset.Components[i])) updChecked++;
            _btnInstall.Enabled = !locked && cn > 0;
            _btnInstall.Accent = true;
            _btnInstall.Danger = false;
            _btnInstall.Caption = busy ? _busyText : (cn > 0 ? ((updChecked > 0 ? "更新所选（" : "安装所选（") + cn + "）") : "安装所选");
            _btnAnalyse.Enabled = !locked && it != null && !string.IsNullOrEmpty(it.Dir) && Directory.Exists(it.Dir);
            _btnAnalyse.Caption = _analyseBusy ? "正在分析…" : "分析这个游戏";

            bool anyInst = SelectedAnyInstalled();
            _btnUnAll.Visible = anyInst;
            _btnUnAll.Enabled = anyInst && !locked;
            _btnUnAll.Accent = _confirmAll;
            _btnUnAll.Danger = _confirmAll;
            _btnUnAll.Caption = _confirmAll ? "确认全部卸载" : "全部卸载";

            bool rInstalled = _radmin != null && _radmin.Installed;
            bool rRunning = _radmin != null && _radmin.Running;
            _btnRadminRefresh.Enabled = !locked && !_radminChecking;
            _btnRadminInstall.Visible = !rInstalled;
            _btnRadminInstall.Enabled = !locked && !_radminChecking && _toolsLoaded && _radminTool != null && !rInstalled;
            _btnRadminInstall.Accent = true;
            _btnRadminRun.Visible = rInstalled && !rRunning;
            _btnRadminRun.Enabled = !locked && !_radminChecking && rInstalled && !rRunning;
            _btnRadminRun.Accent = true;

            if (supported && it != null && it.Preset != null) ClampRightScroll(it.Preset);
            else { _rScroll = 0; _rScrollDrag = false; }

            int compCount = supported ? it.Preset.Components.Count : 0;
            for (int i = 0; i < _btnCardUn.Length; i++)
            {
                Rectangle r = (supported && i < compCount) ? GetCompRect(it.Preset, i) : Rectangle.Empty;
                bool has = supported && i < compCount && !r.IsEmpty && !locked;
                bool inst = has && Core.IsInstalled(it.Dir, it.Preset.Components[i]);
                Rectangle db = Rectangle.Empty, ub = Rectangle.Empty;
                if (has)
                {
                    int bw = S(44);
                    int bh = S(23);
                    int bx = r.Right - S(10) - bw;
                    if (inst)
                    {
                        db = new Rectangle(bx, r.Y + r.Height / 2 - bh - S(1), bw, bh);
                        ub = new Rectangle(bx, r.Y + r.Height / 2 + S(2), bw, bh);
                    }
                    else
                    {
                        db = new Rectangle(bx, r.Y + (r.Height - bh) / 2, bw, bh);
                    }
                    _btnCardDetail[i].Bounds = db;
                    _btnCardUn[i].Bounds = ub;
                    Color cb0 = (_checked.Length > i && _checked[i]) ? P.CardCheckedBg : P.CardBg;
                    _btnCardUn[i].BackColor = cb0;
                    _btnCardDetail[i].BackColor = cb0;
                }
                // child controls are not clipped by GDI: only show them when the
                // whole button lies inside the scroll viewport
                _btnCardDetail[i].Visible = has && _rRightView.Contains(db);
                _btnCardUn[i].Visible = has && inst && _rRightView.Contains(ub);
            }
            Invalidate();
        }

        // -------------------------------------------------------- operations
        void OnPickDir()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择游戏目录（含游戏 exe 的文件夹）";
                dlg.ShowNewFolderButton = false;
                GameItem cur = Selected;
                if (cur != null && Directory.Exists(cur.Dir)) dlg.SelectedPath = cur.Dir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ApplyManualDir(dlg.SelectedPath);
            }
        }

        void ApplyManualDir(string dir)
        {
            string full;
            try { full = Path.GetFullPath(dir); } catch { return; }
            bool exists = false;
            foreach (GameItem it in _items) if (string.Equals(it.Dir, full, StringComparison.OrdinalIgnoreCase)) exists = true;
            if (!exists)
            {
                GameItem it = new GameItem();
                it.AppId = "";
                it.Name = Path.GetFileName(full.TrimEnd('\\'));
                it.Dir = full;
                it.Custom = true;
                it.Preset = Core.MatchPreset(_presets, "", full);
                it.Planned = it.Preset != null && it.Preset.IsPlanned;
                int idx = 0;
                while (idx < _items.Count && _items[idx].Custom) idx++;
                _items.Insert(idx, it);
                _list.S = _s;
                _list.SetItems(_items, -1);
            }
            for (int i = 0; i < _items.Count; i++)
                if (string.Equals(_items[i].Dir, full, StringComparison.OrdinalIgnoreCase))
                {
                    _sel = i;
                    _list.SetSel(i);
                    break;
                }
            _confirmAll = false;
            _rScroll = 0;
            _rScrollDrag = false;
            _explicitUnchecked.Clear();
            ResetChecked();
            SetDefaultStatus();
            UpdateUi();
        }

        int IndexOfComponent(Preset p, string id)
        {
            if (p == null || string.IsNullOrEmpty(id)) return -1;
            for (int k = 0; k < p.Components.Count; k++)
                if (string.Equals(p.Components[k].Id, id, StringComparison.OrdinalIgnoreCase)) return k;
            return -1;
        }

        // When checking a component, auto-check its missing prerequisites (unless
        // already installed). Returns an error message when a prerequisite is missing.
        string CheckRequires(Preset p, string gameDir, ComponentDef c, bool[] chk, List<string> added, List<string> path)
        {
            if (path == null) path = new List<string>();
            if (Core.FindComponent(p, c.Id) != null && path.IndexOf(c.Id) >= 0)
                return "组件依赖出现循环：" + c.Name;
            path.Add(c.Id);
            foreach (string req in c.Requires)
            {
                ComponentDef r = Core.FindComponent(p, req);
                if (r == null) { path.RemoveAt(path.Count - 1); return "预设里没有前置「" + req + "」"; }
                if (Core.IsInstalled(gameDir, r)) continue;
                int idx = IndexOfComponent(p, req);
                if (idx < 0 || idx >= chk.Length) { path.RemoveAt(path.Count - 1); return "找不到前置「" + req + "」"; }
                if (!chk[idx]) { chk[idx] = true; added.Add(r.Id); }
                string err = CheckRequires(p, gameDir, r, chk, added, path);
                if (err != null) { path.RemoveAt(path.Count - 1); return err; }
            }
            path.RemoveAt(path.Count - 1);
            return null;
        }

        // True if component c (transitively) lists `id` in requires.
        bool RequiresTransitively(Preset p, ComponentDef c, string id, List<string> seen)
        {
            if (c == null || p == null) return false;
            if (seen == null) seen = new List<string>();
            if (seen.IndexOf(c.Id) >= 0) return false;
            seen.Add(c.Id);
            foreach (string req in c.Requires)
            {
                if (string.Equals(req, id, StringComparison.OrdinalIgnoreCase)) return true;
                ComponentDef r = Core.FindComponent(p, req);
                if (r != null && RequiresTransitively(p, r, id, seen)) return true;
            }
            return false;
        }

        void OnCardToggle(int i)
        {
            if (_busy || _radminBusy || _updateBusy) return;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            if (i < 0 || i >= it.Preset.Components.Count || i >= _checked.Length) return;
            ComponentDef c = it.Preset.Components[i];
            _confirmAll = false;
            if (!_checked[i])
            {
                // checking on: auto-check missing prerequisites, hint about them
                _checked[i] = true;
                _explicitUnchecked.Remove(c.Id);
                List<string> added = new List<string>();
                string err = CheckRequires(it.Preset, it.Dir, c, _checked, added, null);
                if (err != null)
                {
                    _checked[i] = false;
                    foreach (string id in added) { int idx = IndexOfComponent(it.Preset, id); if (idx >= 0 && idx < _checked.Length) _checked[idx] = false; }
                    SetStatus("✗ 不能勾选「" + c.Name + "」：" + err, P.Err);
                    UpdateUi();
                    return;
                }
                if (added.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (string id in added) { if (sb.Length > 0) sb.Append("、"); sb.Append(Core.ComponentShortName(it.Preset, id)); }
                    SetStatus("「" + Core.ComponentShortName(it.Preset, c.Id) + "」需要前置：" + sb.ToString() + "（已自动勾选）。", P.Warn);
                    UpdateUi();
                    return;
                }
            }
            else
            {
                // checking off: also uncheck components that depend on this one
                _checked[i] = false;
                _explicitUnchecked.Add(c.Id);
                List<string> dropped = new List<string>();
                for (int j = 0; j < it.Preset.Components.Count && j < _checked.Length; j++)
                {
                    if (!_checked[j] || j == i) continue;
                    if (RequiresTransitively(it.Preset, it.Preset.Components[j], c.Id, null))
                    {
                        _checked[j] = false;
                        _explicitUnchecked.Add(it.Preset.Components[j].Id);
                        dropped.Add(it.Preset.Components[j].Name);
                    }
                }
                if (dropped.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (string n in dropped)
                    {
                        if (sb.Length > 0) sb.Append("、");
                        int colon = n.IndexOf(" —", StringComparison.Ordinal);
                        if (colon < 0) colon = n.IndexOf("（", StringComparison.Ordinal);
                        sb.Append(colon > 0 ? n.Substring(0, colon).Trim() : n);
                    }
                    SetStatus("取消「" + Core.ComponentShortName(it.Preset, c.Id) + "」也取消了依赖它的：" + sb.ToString() + "。", P.Warn);
                    UpdateUi();
                    return;
                }
            }
            UpdateUi();
        }

        void OnShowComponentDetail(int idx)
        {
            if (_busy || _radminBusy || _updateBusy) return;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            if (idx < 0 || idx >= it.Preset.Components.Count) return;
            ComponentDef comp = it.Preset.Components[idx];
            bool inst = Core.IsInstalled(it.Dir, comp);
            using (ComponentDetailDialog dlg = new ComponentDetailDialog(it.Preset, comp, inst, it.Dir))
                dlg.ShowDialog(this);
        }

        void StartInstallSelected()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            List<ComponentDef> comps = new List<ComponentDef>();
            for (int i = 0; i < it.Preset.Components.Count; i++)
                if (i < _checked.Length && _checked[i]) comps.Add(it.Preset.Components[i]);
            if (comps.Count == 0) return;
            string dir = it.Dir;
            Preset preset = it.Preset;
            string nick = Core.DefaultNick();
            _busy = true; _busyText = "正在安装…"; _progress = 0; _confirmAll = false;
            SetStatus("正在准备安装…", P.Sub);
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                try { Core.InstallComponents(dir, preset, comps, nick, UiProgress); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { FinishInstall(comps, err); });
            });
        }

        void FinishInstall(List<ComponentDef> comps, Exception err)
        {
            if (IsDisposed) return;
            _busy = false; _progress = -1;
            if (err != null)
            {
                SetStatus("✗ 安装失败：" + err.Message, P.Err);
            }
            else
            {
                StringBuilder sb = new StringBuilder();
                foreach (ComponentDef c in comps) { if (sb.Length > 0) sb.Append("、"); sb.Append(c.Name); }
                SetStatus("✓ 安装完成：" + sb.ToString() + " · Steam 切离线模式 → 启动游戏 → 多人游戏。", P.Good);
            }
            _explicitUnchecked.Clear();
            ResetChecked();
            UpdateUi();
        }

        void OnUninstallComponent(int idx)
        {
            if (_busy || _radminBusy || _updateBusy) return;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            if (idx < 0 || idx >= it.Preset.Components.Count) return;
            ComponentDef comp = it.Preset.Components[idx];
            if (!Core.IsInstalled(it.Dir, comp)) return;
            List<string> ids = new List<string>();
            ids.Add(comp.Id);
            string dir = it.Dir;
            string compName = comp.Name;
            _busy = true; _busyText = "正在卸载…"; _progress = 0; _confirmAll = false;
            SetStatus("正在卸载：" + compName + "…", P.Sub);
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                try { Core.UninstallComponents(dir, ids, UiProgress); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { FinishUninstall("✓ 已卸载：" + compName + "。", err); });
            });
        }

        void OnUninstallAll()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            List<string> ids = new List<string>();
            foreach (ComponentDef c in it.Preset.Components) if (Core.IsInstalled(it.Dir, c)) ids.Add(c.Id);
            if (ids.Count == 0) ids = Core.SavedCompIds(it.Dir);
            if (ids.Count == 0) return;
            if (!_confirmAll)
            {
                _confirmAll = true;
                SetStatus("再点一次「确认全部卸载」：将卸载全部组件并还原原版文件。", P.Warn);
                UpdateUi();
                return;
            }
            _confirmAll = false;
            string dir = it.Dir;
            _busy = true; _busyText = "正在卸载…"; _progress = 0;
            SetStatus("正在卸载全部组件…", P.Sub);
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                try { Core.UninstallComponents(dir, ids, UiProgress); }
                catch (Exception ex) { err = ex; }
                UiInvoke(delegate { FinishUninstall("✓ 已全部卸载，原版文件已还原。", err); });
            });
        }

        void FinishUninstall(string okText, Exception err)
        {
            if (IsDisposed) return;
            _busy = false; _progress = -1;
            _confirmAll = false;
            if (err != null) SetStatus("✗ 卸载失败：" + err.Message, P.Err);
            else SetStatus(okText, P.Good);
            _explicitUnchecked.Clear();
            ResetChecked();
            UpdateUi();
        }

        void OnPrimary()
        {
            if (_busy || _radminBusy || _updateBusy) return;
            if (_confirmAll) { _confirmAll = false; UpdateUi(); }
            StartInstallSelected();
        }

        void UiProgress(int p, string msg)
        {
            UiInvoke(delegate
            {
                if (IsDisposed) return;
                _progress = p;
                SetStatus(msg, P.Sub);
            });
        }

        void UiInvoke(Action a)
        {
            if (IsDisposed) return;
            try { if (IsHandleCreated) BeginInvoke(a); } catch { }
        }

        // -------------------------------------------------------------- input
        // v1.5: double-click the title bar toggles the maximized (zoomed) state.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks >= 2 && e.Y >= 0 && e.Y < S(74)) { ToggleZoom(); return; }
            if (_confirmAll && !_busy && !_radminBusy && !_updateBusy)
            {
                bool onUnAll = _btnUnAll.Bounds.Contains(e.Location);
                if (!onUnAll) { _confirmAll = false; UpdateUi(); }
            }
            GameItem it = Selected;
            if (!_busy && !_radminBusy && !_updateBusy && InRightScrollbar(e.Location))
            {
                _rScrollDrag = true;
                _rScrollDragY = e.Y;
                _rScrollDragScroll = _rScroll;
                return;
            }
            if (!_busy && !_radminBusy && !_updateBusy && _presetsLoaded && it != null && it.Preset != null && it.Preset.IsSupported)
            {
                // collapsible MOD section header (follows the right-panel scroll offset)
                Rectangle hr = GetModHeaderRect(it.Preset);
                if (!hr.IsEmpty && _rRightView.Contains(e.Location) && hr.Contains(e.Location))
                {
                    _modsExpanded = !_modsExpanded;
                    _rScroll = 0;
                    _rScrollDrag = false;
                    _hoverCard = -1;
                    _hoverModHeader = false;
                    SetDefaultStatus();
                    UpdateUi();
                    return;
                }
                if (_rRightView.Contains(e.Location))
                {
                    int n = it.Preset.Components.Count;
                    for (int i = 0; i < n; i++)
                    {
                        Rectangle cr = GetCompRect(it.Preset, i);
                        if (!cr.IsEmpty && cr.Contains(e.Location)) { OnCardToggle(i); return; }
                    }
                }
            }
            if (!_busy && !_radminBusy && !_updateBusy)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) _rScrollDrag = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_rScrollDrag)
            {
                GameItem dit = Selected;
                if (dit != null && dit.Preset != null && dit.Preset.IsSupported)
                {
                    int max = MaxRightScroll(dit.Preset);
                    int track = _rRightView.Height - RightThumbH(dit.Preset);
                    if (track < 1) track = 1;
                    _rScroll = _rScrollDragScroll + (int)((double)(e.Y - _rScrollDragY) * max / track);
                    ClampRightScroll(dit.Preset);
                    UpdateUi();
                }
                return;
            }
            int h = -1;
            bool hoverModHeader = false;
            GameItem it = Selected;
            if (_presetsLoaded && it != null && it.Preset != null && it.Preset.IsSupported && !_busy && !_radminBusy && !_updateBusy)
            {
                if (!InRightScrollbar(e.Location) && _rRightView.Contains(e.Location))
                {
                    Rectangle hr = GetModHeaderRect(it.Preset);
                    if (!hr.IsEmpty && hr.Contains(e.Location))
                    {
                        hoverModHeader = true;
                    }
                    else
                    {
                        int n = it.Preset.Components.Count;
                        for (int i = 0; i < n; i++)
                        {
                            Rectangle cr = GetCompRect(it.Preset, i);
                            if (!cr.IsEmpty && cr.Contains(e.Location)) { h = i; break; }
                        }
                    }
                }
            }
            if (h != _hoverCard || hoverModHeader != _hoverModHeader)
            {
                _hoverCard = h;
                _hoverModHeader = hoverModHeader;
                Cursor = (h >= 0 || hoverModHeader) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_rRightView.Contains(e.Location)) ScrollRightByWheel(e.Delta);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (_confirmAll) { _confirmAll = false; SetDefaultStatus(); UpdateUi(); e.Handled = true; return; }
                if (!_busy && !_radminBusy && !_updateBusy) Close();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                if (!_busy && !_radminBusy && !_updateBusy && _btnInstall.Enabled) OnPrimary();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.F5)
            {
                OnRefresh();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00A3) // WM_NCLBUTTONDBLCLK on our (custom) caption
            {
                try { if ((int)m.WParam.ToInt64() == 2) { ToggleZoom(); return; } } catch { }
            }
            if (m.Msg == 0x02E0)
            {
                try
                {
                    int nd = (int)(m.WParam.ToInt64() & 0xFFFF);
                    if (nd >= 72)
                    {
                        _baseS = nd / 96f;
                        if (!_zoomed) { _s = _baseS; RebuildFonts(); }
                        else
                        {
                            Rectangle wa = Screen.FromControl(this).WorkingArea;
                            float zs = Math.Min(wa.Width / (float)LOGIC_W, wa.Height / (float)LOGIC_H);
                            if (zs < _baseS) zs = _baseS;
                            if (zs > _baseS * 3f) zs = _baseS * 3f;
                            _s = zs;
                            RebuildFonts();
                        }
                    }
                }
                catch { }
                base.WndProc(ref m);
                try { if (IsHandleCreated) BeginInvoke((Action)delegate { ApplyLayout(); }); } catch { }
                return;
            }
            base.WndProc(ref m);
        }

        // -------------------------------------------------------------- layout
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) { _baseS = d; _s = d; } } } catch { }
            if (!_zoomed) RebuildFonts();
            ApplyLayout();
        }

        // v1.5: maximize/restore = zoom to the largest size that fits the working area
        // (keeps the 800:690 aspect; layout + fonts are rebuilt at the new scale).
        void ToggleZoom()
        {
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (!_zoomed)
                {
                    _zoomRestoreBounds = Bounds;
                    float zs = Math.Min(wa.Width / (float)LOGIC_W, wa.Height / (float)LOGIC_H);
                    if (zs < _baseS) zs = _baseS;
                    if (zs > _baseS * 3f) zs = _baseS * 3f;
                    _zoomed = true;
                    _s = zs;
                    RebuildFonts();
                    UpdateZoomButton();
                    ApplyLayout();
                    int cw = Width, ch = Height;
                    Location = new Point(wa.X + Math.Max(0, (wa.Width - cw) / 2), wa.Y + Math.Max(0, (wa.Height - ch) / 2));
                }
                else
                {
                    _zoomed = false;
                    _s = _baseS;
                    RebuildFonts();
                    UpdateZoomButton();
                    ApplyLayout();
                    if (!_zoomRestoreBounds.IsEmpty) { try { Bounds = _zoomRestoreBounds; } catch { } }
                }
            }
            catch { }
        }

        void UpdateZoomButton()
        {
            try
            {
                if (_btnMax != null)
                {
                    _btnMax.Caption = _zoomed ? "▣" : "□";
                    _btnMax.Invalidate();
                }
            }
            catch { }
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }

            _btnClose.Bounds = new Rectangle(S(LOGIC_W - 24 - 30), S(19), S(30), S(30));
            _btnMax.Bounds = new Rectangle(S(LOGIC_W - 24 - 30 - 8 - 30), S(19), S(30), S(30));
            _btnMin.Bounds = new Rectangle(S(LOGIC_W - 24 - 30 - 8 - 30 - 8 - 30), S(19), S(30), S(30));
            _btnScan.Bounds = new Rectangle(S(LOGIC_W - 24 - 30 - 8 - 30 - 8 - 30 - 8 - 92), S(19), S(92), S(30));
            _btnSettings.Bounds = new Rectangle(S(LOGIC_W - 24 - 30 - 8 - 30 - 8 - 30 - 8 - 92 - 8 - 60), S(19), S(60), S(30));
            _btnUpdate.Bounds = new Rectangle(S(LOGIC_W - 24 - 210), S(49), S(210), S(23));

            _rLeftPanel = new RectangleF(S(24), S(98), S(300), S(458));
            _rRightPanel = new RectangleF(S(340), S(98), S(436), S(458));

            _list.S = _s;
            _list.Bounds = new Rectangle(S(34), S(132), S(280), S(374));
            try { _list.EnsureVisible(_list.Sel); } catch { }

            _btnPick.Bounds = new Rectangle(S(40), S(518), S(108), S(28));
            _rRightView = RightViewRect();

            _rRadminStrip = new RectangleF(S(24), S(566), S(752), S(54));
            _btnRadminRefresh.Bounds = new Rectangle(S(LOGIC_W - 24 - 16 - 64), S(579), S(64), S(28));
            _btnRadminInstall.Bounds = new Rectangle(S(LOGIC_W - 24 - 16 - 64 - 8 - 156), S(579), S(156), S(28));
            _btnRadminRun.Bounds = new Rectangle(S(LOGIC_W - 24 - 16 - 64 - 8 - 64), S(579), S(64), S(28));

            _btnInstall.Bounds = new Rectangle(S(24), S(630), S(176), S(40));
            _btnUnAll.Bounds = new Rectangle(S(210), S(630), S(116), S(40));
            _btnAnalyse.Bounds = new Rectangle(S(430), S(630), S(150), S(40));
            _btnCloseBottom.Bounds = new Rectangle(S(LOGIC_W - 24 - 92), S(630), S(92), S(40));
            UpdateZoomButton();
            ResumeLayout(false);
            UpdateUi();
            Invalidate();
        }

        static bool IsModComponent(ComponentDef c)
        {
            return c != null && string.Equals(c.Kind, "mod", StringComparison.OrdinalIgnoreCase);
        }

        int CountMods(Preset p)
        {
            int n = 0;
            if (p != null) foreach (ComponentDef c in p.Components) if (IsModComponent(c)) n++;
            return n;
        }

        // v2.3: the right content column (core cards + MOD header + MOD cards) is
        // one scrollable list. Geometry is computed in content coordinates (y=0 at
        // the viewport top) and then shifted by -_rScroll for painting / hit tests.
        Rectangle RightViewRect()
        {
            return new Rectangle(S(356), S(186), S(404), S(300));   // ends above progress bar (S(488)) / status (S(494))
        }

        struct RightMetricsData
        {
            public int NC, NM;
            public int CoreH, ModH, HeaderY, ModsY, ContentH;
        }

        RightMetricsData RightMetrics(Preset p)
        {
            RightMetricsData m = new RightMetricsData();
            if (p == null) return m;
            for (int i = 0; i < p.Components.Count; i++)
            {
                if (IsModComponent(p.Components[i])) m.NM++;
                else m.NC++;
            }
            int gap = S(8);
            int viewH = _rRightView.Height > 0 ? _rRightView.Height : S(300);
            if (m.NC > 0)
            {
                // no MOD section: keep the old full-height core cards; with MODs the
                // core block keeps its nominal 136 px (same as v1.1-v2.2).
                int nominal = m.NM > 0 ? S(136) : viewH;
                int h = (nominal - gap * (m.NC - 1)) / m.NC;
                if (h > S(112)) h = S(112);
                if (h < S(52)) h = S(52);
                m.CoreH = h;
            }
            m.HeaderY = -1;
            m.ModsY = -1;
            int y = 0;
            if (m.NC > 0) y = m.NC * m.CoreH + (m.NC - 1) * gap;
            if (m.NM > 0)
            {
                if (m.NC > 0) y += S(6);
                m.HeaderY = y;
                y += S(26);
                if (_modsExpanded)
                {
                    y += S(4);
                    m.ModsY = y;
                    int h = (S(128) - gap * (m.NM - 1)) / m.NM;
                    if (h > S(112)) h = S(112);
                    if (h < S(52)) h = S(52);
                    m.ModH = h;
                    y = m.ModsY + m.NM * m.ModH + (m.NM - 1) * gap;
                }
            }
            m.ContentH = y;
            return m;
        }

        int MaxRightScroll(Preset p)
        {
            if (p == null || _rRightView.Height <= 0) return 0;
            int m = RightMetrics(p).ContentH - _rRightView.Height;
            return m < 0 ? 0 : m;
        }

        void ClampRightScroll(Preset p)
        {
            if (p == null) { _rScroll = 0; _rScrollDrag = false; return; }
            int max = MaxRightScroll(p);
            if (_rScroll > max) _rScroll = max;
            if (_rScroll < 0) _rScroll = 0;
        }

        // Geometry of one component card in screen coordinates (already shifted by
        // the right-panel scroll offset). Returns Empty when hidden/collapsed.
        Rectangle GetCompRect(Preset p, int compIdx)
        {
            if (p == null || compIdx < 0 || compIdx >= p.Components.Count) return Rectangle.Empty;
            ComponentDef c = p.Components[compIdx];
            bool isMod = IsModComponent(c);
            if (isMod && !_modsExpanded) return Rectangle.Empty;
            RightMetricsData m = RightMetrics(p);
            int gap = S(8);
            int kC = 0, kM = 0;
            for (int i = 0; i < compIdx; i++)
            {
                if (IsModComponent(p.Components[i])) kM++;
                else kC++;
            }
            int y, h;
            if (isMod)
            {
                if (m.NM <= 0 || m.ModsY < 0) return Rectangle.Empty;
                y = m.ModsY + kM * (m.ModH + gap);
                h = m.ModH;
            }
            else
            {
                if (m.NC <= 0) return Rectangle.Empty;
                y = kC * (m.CoreH + gap);
                h = m.CoreH;
            }
            return new Rectangle(_rRightView.X, _rRightView.Y + y - _rScroll, _rRightView.Width, h);
        }

        Rectangle GetModHeaderRect(Preset p)
        {
            if (p == null) return Rectangle.Empty;
            RightMetricsData m = RightMetrics(p);
            if (m.NM <= 0 || m.HeaderY < 0) return Rectangle.Empty;
            return new Rectangle(_rRightView.X, _rRightView.Y + m.HeaderY - _rScroll, _rRightView.Width, S(26));
        }

        bool InRightScrollbar(Point pt)
        {
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return false;
            if (MaxRightScroll(it.Preset) <= 0) return false;
            return _rRightView.Contains(pt) && pt.X >= _rRightView.Right - S(12);
        }

        int RightThumbH(Preset p)
        {
            int contentH = RightMetrics(p).ContentH;
            int vh = _rRightView.Height;
            int th = vh * vh / Math.Max(1, contentH);
            int min = S(22);
            return th < min ? min : th;
        }

        void ScrollRightByWheel(int delta)
        {
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return;
            if (MaxRightScroll(it.Preset) <= 0) return;
            _rScroll -= (int)Math.Round(delta / 120.0 * S(72));
            ClampRightScroll(it.Preset);
            _rScrollDrag = false;
            _hoverCard = -1;
            _hoverModHeader = false;
            UpdateUi();
        }

        public bool HandleRightWheelScreen(Point screenPt, int delta)
        {
            Point pt = PointToClient(screenPt);
            if (!_rRightView.Contains(pt)) return false;
            GameItem it = Selected;
            if (it == null || it.Preset == null || !it.Preset.IsSupported) return false;
            if (MaxRightScroll(it.Preset) <= 0) return false;
            ScrollRightByWheel(delta);
            return true;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (_wheelFilter != null) Application.RemoveMessageFilter(_wheelFilter); } catch { }
            base.OnFormClosed(e);
        }

        void DrawRightScrollbar(Graphics g, Preset p)
        {
            int max = MaxRightScroll(p);
            if (max <= 0) return;
            int w = S(5);
            int x = _rRightView.Right - w - S(3);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(34, 34, 44)))
            using (GraphicsPath tp = P.RoundRect(new RectangleF(x, _rRightView.Top, w, _rRightView.Height), w / 2f))
                g.FillPath(tb, tp);
            int th = RightThumbH(p);
            int ty = _rRightView.Top + (int)((double)_rScroll / max * (_rRightView.Height - th));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(76, 76, 92)))
            using (GraphicsPath sp = P.RoundRect(new RectangleF(x, ty, w, th), w / 2f))
                g.FillPath(sb, sp);
        }

        // --------------------------------------------------------------- paint
        void DrawWrapped(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paras = text.Replace("\r", "").Split('\n');
            int y = rect.Y;
            int lineH = TextRenderer.MeasureText(g, "Ag国", font).Height;
            foreach (string para in paras)
            {
                if (y + lineH > rect.Bottom + 2) break;
                Rectangle r = new Rectangle(rect.X, y, rect.Width, rect.Bottom - y);
                TextRenderer.DrawText(g, para, font, r, color,
                    TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Size sz = TextRenderer.MeasureText(g, para, font, new Size(rect.Width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = sz.Height;
                if (h < lineH) h = lineH;
                y += h;
            }
        }

        void DrawOne(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, font, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        // One component/mod card (shared by the core component list and the MOD section).
        void PaintComponentCard(Graphics g, GameItem sel, int i, Rectangle r)
        {
            ComponentDef c = sel.Preset.Components[i];
            bool chk = i < _checked.Length && _checked[i];
            bool inst = Core.IsInstalled(sel.Dir, c);
            bool hov = (i == _hoverCard);
            using (GraphicsPath cp = P.RoundRect(r, SF(10f)))
            {
                using (SolidBrush b = new SolidBrush(chk ? P.CardCheckedBg : P.CardBg)) g.FillPath(b, cp);
                Color bc = chk ? Color.FromArgb(150, 120, 50) : (hov ? Color.FromArgb(84, 84, 100) : Color.FromArgb(52, 52, 64));
                using (Pen pen = new Pen(bc, chk ? Math.Max(1.3f, _s * 1.2f) : 1f)) g.DrawPath(pen, cp);
            }
            Rectangle cb = new Rectangle(r.X + S(14), r.Y + r.Height / 2 - S(9), S(18), S(18));
            if (chk)
            {
                using (GraphicsPath cp = P.RoundRect(cb, SF(5f)))
                using (SolidBrush b = new SolidBrush(P.Accent)) g.FillPath(b, cp);
                TextRenderer.DrawText(g, "✓", _fCheck, cb, P.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                using (GraphicsPath cp = P.RoundRect(cb, SF(5f)))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 22, 28))) g.FillPath(b, cp);
                    using (Pen pen = new Pen(Color.FromArgb(100, 100, 116), Math.Max(1f, _s))) g.DrawPath(pen, cp);
                }
            }
            int textW = r.Width - S(44) - S(56);
            DrawOne(g, c.Name, _fCardName, new Rectangle(r.X + S(44), r.Y + S(4), textW, S(20)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            // small meta line: status · version · size · author · requires
            int metaY = r.Y + S(22);
            int metaH = S(14);
            string st;
            Color stCol;
            if (inst && Core.HasUpdate(sel.Dir, c))
            {
                st = "可更新 v" + Core.InstalledVersion(sel.Dir, c.Id) + " → v" + Core.TargetVersion(c);
                stCol = P.Accent;
            }
            else
            {
                st = inst ? "已安装" : "未安装";
                stCol = inst ? P.Good : P.Faint;
            }
            Size sts = TextRenderer.MeasureText(g, st, _fTiny);
            DrawOne(g, st, _fTiny, new Rectangle(r.X + S(44), metaY, sts.Width + S(2), metaH), stCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            List<string> metas = new List<string>();
            if (c.Upstream != null)
            {
                if (!string.IsNullOrEmpty(c.UpstreamVersion))
                {
                    metas.Add("上游 v" + c.UpstreamVersion);
                    if (!string.Equals(Core.NormalizeVer(c.Version), c.UpstreamVersion, StringComparison.OrdinalIgnoreCase))
                        metas.Add("仓库 v" + c.Version);
                }
                else if (c.UpstreamChecked) metas.Add("上游不可用 · 仓库 v" + c.Version);
                else if (!string.IsNullOrEmpty(c.Version)) metas.Add("v" + c.Version);
            }
            else if (!string.IsNullOrEmpty(c.Version)) metas.Add("v" + c.Version);
            if (c.Size > 0) metas.Add(Core.SizeText(c.Size));
            if (!string.IsNullOrEmpty(c.Author)) metas.Add(c.Author);
            if (c.Requires != null && c.Requires.Count > 0)
            {
                StringBuilder rq = new StringBuilder("需要 ");
                for (int k = 0; k < c.Requires.Count; k++)
                {
                    if (k > 0) rq.Append("、");
                    rq.Append(Core.ComponentShortName(sel.Preset, c.Requires[k]));
                }
                metas.Add(rq.ToString());
            }
            if (metas.Count > 0)
            {
                string metatxt = string.Join(" · ", metas.ToArray());
                int mx = r.X + S(44) + sts.Width + S(6);
                DrawOne(g, metatxt, _fTiny, new Rectangle(mx, metaY, r.X + S(44) + textW - mx, metaH), P.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            DrawWrapped(g, c.Description, _fSmall, new Rectangle(r.X + S(44), r.Y + S(37), textW, r.Height - S(39)),
                chk ? Color.FromArgb(196, 196, 206) : P.Sub);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int W = Width, H = Height;

            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, W, H);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, W - 1f, H - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            RectangleF logo = new RectangleF(SF(24f), SF(20f), SF(40f), SF(40f));
            using (GraphicsPath lp = P.RoundRect(logo, SF(11f)))
            using (SolidBrush b = new SolidBrush(P.Accent)) g.FillPath(b, lp);
            TextRenderer.DrawText(g, "SL", _fLogo, Rectangle.Round(logo), P.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            DrawOne(g, "SteamLAN", _fTitle, new Rectangle(S(76), S(13), S(420), S(36)), P.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            DrawOne(g, "SteamLAN 管理器 · 多游戏局域网联机安装器 · v" + Core.Version, _fSub,
                new Rectangle(S(78), S(49), S(520), S(20)), P.Sub, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            int total = _items.Count;
            int supported = 0;
            foreach (GameItem it in _items) if (it.Preset != null && !it.Planned) supported++;
            string sum;
            if (_presetsLoaded) sum = "Steam 里共 " + total + " 个游戏，其中已支持 " + supported + " 个";
            else if (_presetsLoading) sum = "Steam 里共 " + total + " 个游戏 · 正在读取兼容列表…";
            else sum = "Steam 里共 " + total + " 个游戏 · 兼容列表未加载";
            DrawOne(g, sum, _fBody, new Rectangle(S(24), S(74), S(520), S(20)), P.Sub, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            string sum2 = "";
            if (_presetsLoaded) sum2 = "· 预设 " + CountSupportedPresets() + " 个 · 来自 " + SourceShort();
            else if (_presetsLoading) sum2 = "· 来源 GitHub";
            else sum2 = "· 预设未加载";
            DrawOne(g, sum2, _fSmall, new Rectangle(S(360), S(75), S(230), S(20)), P.Faint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            using (GraphicsPath lp = P.RoundRect(_rLeftPanel, SF(12f)))
            {
                using (SolidBrush b = new SolidBrush(P.Panel)) g.FillPath(b, lp);
                using (Pen pen = new Pen(P.PanelBorder, Math.Max(1f, _s))) g.DrawPath(pen, lp);
            }
            using (GraphicsPath rp = P.RoundRect(_rRightPanel, SF(12f)))
            {
                using (SolidBrush b = new SolidBrush(P.Panel)) g.FillPath(b, rp);
                using (Pen pen = new Pen(P.PanelBorder, Math.Max(1f, _s))) g.DrawPath(pen, rp);
            }
            PaintRadminStrip(g);

            DrawOne(g, "游戏（" + _items.Count + "）", _fCaption, new Rectangle(S(40), S(108), S(200), S(18)), P.Sub, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            DrawOne(g, "非 Steam 目录 / 扫不到时", _fTiny, new Rectangle(S(156), S(522), S(160), S(20)), P.Faint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            GameItem sel = Selected;
            if (sel == null)
            {
                DrawOne(g, _items.Count == 0 ? "没有找到 Steam 游戏" : "从左侧选择一个游戏", _fBody,
                    new Rectangle(S(356), S(240), S(404), S(24)), P.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else
            {
                string title = (sel.Preset != null ? sel.Preset.Name : sel.Name);
                DrawOne(g, title, _fGameTitle, new Rectangle(S(358), S(108), S(300), S(24)), P.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                string right = string.IsNullOrEmpty(sel.AppId) ? "自定义目录" : ("AppID " + sel.AppId);
                DrawOne(g, right, _fSmall, new Rectangle(S(560), S(110), S(200), S(20)), P.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                DrawOne(g, sel.Dir, _fTiny, new Rectangle(S(358), S(133), S(404), S(16)), P.Faint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

                if (!_presetsLoaded)
                {
                    if (_presetsLoading)
                    {
                        DrawWrapped(g, "正在从 GitHub 读取 SteamLAN 兼容列表（presets）…\n" + (_presetsSource ?? ""), _fBody,
                            new Rectangle(S(358), S(156), S(404), S(80)), P.Sub);
                    }
                    else
                    {
                        string msg = "没有加载到兼容列表（presets）。\n" + _presetsError +
                                     "\n点「重新扫描」重试；离线时可设 STEAMLAN_PRESETS_BASE 指向本地 presets 目录（或 http 镜像）。";
                        DrawWrapped(g, msg, _fBody, new Rectangle(S(358), S(156), S(404), S(160)), P.Warn);
                    }
                }
                else if (sel.Preset == null)
                {
                    DrawWrapped(g, "这个游戏还没有 SteamLAN 预设（未知 / 未支持）。\n点下方「分析这个游戏」→ 看引擎/联网库判型（S1–S7）与推荐方法 → 「自动尝试（推荐）」或「手动尝试…」一键装基座（可一键卸载还原）；成功后可存为本地预设草稿。\n（空间不够时可直接在已安装目录上试，装前自动备份、可还原。）",
                        _fSmall, new Rectangle(S(358), S(152), S(404), S(86)), P.Sub);
                }
                else if (sel.Planned)
                {
                    DrawWrapped(g, sel.Preset.Summary, _fSmall, new Rectangle(S(358), S(152), S(404), S(60)), P.Sub);
                    string pill = "即将支持";
                    Size ps = TextRenderer.MeasureText(g, pill, _fSmall);
                    RectangleF pr = new RectangleF(SF(358f), SF(216f), ps.Width + SF(18f), SF(24f));
                    using (GraphicsPath pp = P.RoundRect(pr, SF(12f)))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 138, 166, 226))) g.FillPath(b, pp);
                    TextRenderer.DrawText(g, pill, _fSmall, Rectangle.Round(pr), P.PlannedBlue, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    DrawWrapped(g, sel.Preset.Summary, _fSmall, new Rectangle(S(358), S(150), S(404), S(34)), P.Sub);
                    ClampRightScroll(sel.Preset);
                    int n = sel.Preset.Components.Count;
                    // v2.4: TextRenderer.DrawText is GDI and ignores Graphics.SetClip
                    // (GDI+ clip only clipped the card fills, text leaked below the
                    // viewport). Paint the whole scrollable content into an offscreen
                    // bitmap the size of the viewport, then blit it 1:1 — the bitmap
                    // clips GDI text too. Coordinates are shifted by -view origin.
                    int vw = _rRightView.Width, vh = _rRightView.Height;
                    if (vw > 0 && vh > 0)
                    {
                        using (Bitmap vbuf = new Bitmap(vw, vh))
                        using (Graphics gb = Graphics.FromImage(vbuf))
                        {
                            gb.SmoothingMode = SmoothingMode.AntiAlias;
                            gb.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                            using (SolidBrush pb = new SolidBrush(P.Panel)) gb.FillRectangle(pb, 0, 0, vw, vh);
                            for (int i = 0; i < n; i++)
                            {
                                Rectangle cr = GetCompRect(sel.Preset, i);
                                if (cr.IsEmpty || !cr.IntersectsWith(_rRightView)) continue;
                                Rectangle lr = new Rectangle(cr.X - _rRightView.X, cr.Y - _rRightView.Y, cr.Width, cr.Height);
                                PaintComponentCard(gb, sel, i, lr);
                            }
                            int modCount = CountMods(sel.Preset);
                            if (modCount > 0)
                            {
                                Rectangle hr = GetModHeaderRect(sel.Preset);
                                if (!hr.IsEmpty && hr.IntersectsWith(_rRightView))
                                {
                                    Rectangle lh = new Rectangle(hr.X - _rRightView.X, hr.Y - _rRightView.Y, hr.Width, hr.Height);
                                    using (GraphicsPath hp = P.RoundRect(lh, SF(9f)))
                                    {
                                        using (SolidBrush b = new SolidBrush(_hoverModHeader ? P.RowHover : P.CardBg)) gb.FillPath(b, hp);
                                        using (Pen pen = new Pen(_hoverModHeader ? Color.FromArgb(84, 84, 100) : Color.FromArgb(52, 52, 64), Math.Max(1f, _s)))
                                            gb.DrawPath(pen, hp);
                                    }
                                    string mtitle = "MOD（" + modCount + "）";
                                    DrawOne(gb, mtitle, _fCardName, new Rectangle(lh.X + S(12), lh.Y, S(200), lh.Height), P.Text,
                                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                                    DrawOne(gb, _modsExpanded ? "▾" : "▸", _fSmall, new Rectangle(lh.Right - S(28), lh.Y, S(18), lh.Height), P.Accent,
                                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                                }
                            }
                            g.DrawImageUnscaled(vbuf, _rRightView.X, _rRightView.Y);
                        }
                    }
                    DrawRightScrollbar(g, sel.Preset);
                    if (_progress >= 0)
                    {
                        RectangleF bar = new RectangleF(SF(356f), SF(488f), SF(404f), SF(4f));
                        using (GraphicsPath bp = P.RoundRect(bar, SF(2f)))
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(44, 44, 54))) g.FillPath(b, bp);
                        int p = _progress; if (p < 0) p = 0; if (p > 100) p = 100;
                        if (p > 0)
                        {
                            float fw = bar.Width * p / 100f;
                            if (fw < SF(4f)) fw = SF(4f);
                            using (GraphicsPath fp = P.RoundRect(new RectangleF(bar.X, bar.Y, fw, bar.Height), SF(2f)))
                            using (SolidBrush b = new SolidBrush(P.Accent)) g.FillPath(b, fp);
                        }
                    }
                }
                DrawWrapped(g, _status, _fBody, new Rectangle(S(356), S(494), S(404), S(58)), _statusColor);
            }
        }

        int CountSupportedPresets()
        {
            int n = 0;
            foreach (Preset p in _presets) if (p.IsSupported) n++;
            return n;
        }
    }

    // --------------------------------------------------- Radmin install dialog
    // Modal dark dialog shown before installing Radmin VPN: tool info (version,
    // build, size, download source, sha256), install directory (default
    // C:\Program Files\Radmin VPN, "浏览…" = FolderBrowserDialog), then
    // "开始静默安装" (/VERYSILENT /DIR=…) or "手动安装…" (interactive wizard).
    class RadminInstallDialog : Form
    {
        const int LOGIC_W = 560;
        const int LOGIC_H = 360;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        ToolDef _tool;
        float _s = 1f;
        TextBox _txtDir;
        FlatButton _btnBrowse, _btnInstall, _btnManual, _btnCancel;
        Font _fTitle, _fBody, _fSmall, _fTiny, _fButton;
        string _err = "";

        public string ChosenDir = "";
        public int Choice; // 1 = silent install to ChosenDir, 2 = manual interactive install

        public RadminInstallDialog(ToolDef tool)
        {
            _tool = tool;
            Text = "安装 Radmin VPN";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            _fBody = new Font("Microsoft YaHei UI", 9.5f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fTiny = new Font("Microsoft YaHei UI", 8f);
            _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

            _txtDir = new TextBox();
            _txtDir.BorderStyle = BorderStyle.None;
            _txtDir.BackColor = P.Field;
            _txtDir.ForeColor = P.Text;
            _txtDir.Font = new Font("Microsoft YaHei UI", 9.5f);
            _txtDir.AutoSize = false;
            _txtDir.Text = Core.DefaultRadminDir();
            Controls.Add(_txtDir);

            _btnBrowse = Make("浏览…", false);
            _btnInstall = Make("开始静默安装", true);
            _btnManual = Make("手动安装…", false);
            _btnCancel = Make("取消", false);
            Controls.Add(_btnBrowse);
            Controls.Add(_btnInstall);
            Controls.Add(_btnManual);
            Controls.Add(_btnCancel);

            _btnBrowse.Click += delegate(object s, EventArgs e) { OnBrowse(); };
            _btnInstall.Click += delegate(object s, EventArgs e) { AcceptInstall(); };
            _btnManual.Click += delegate(object s, EventArgs e) { Choice = 2; DialogResult = DialogResult.OK; Close(); };
            _btnCancel.Click += delegate(object s, EventArgs e) { DialogResult = DialogResult.Cancel; Close(); };
            _txtDir.TextChanged += delegate(object s, EventArgs e) { if (_err.Length > 0) { _err = ""; Invalidate(); } };
        }

        FlatButton Make(string caption, bool accent)
        {
            FlatButton b = new FlatButton();
            b.Caption = caption;
            b.Font = _fButton;
            b.Accent = accent;
            b.Radius = 9f;
            return b;
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            _txtDir.Bounds = new Rectangle(S(34), S(142), S(406), S(24));
            _btnBrowse.Bounds = new Rectangle(S(456), S(137), S(80), S(32));
            _btnInstall.Bounds = new Rectangle(S(24), S(300), S(152), S(38));
            _btnManual.Bounds = new Rectangle(S(184), S(300), S(124), S(38));
            _btnCancel.Bounds = new Rectangle(S(LOGIC_W - 24 - 90), S(300), S(90), S(38));
            ResumeLayout(false);
            Invalidate();
        }

        void OnBrowse()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择 Radmin VPN 安装目录";
                dlg.ShowNewFolderButton = true;
                try
                {
                    string cur = (_txtDir.Text ?? "").Trim().Trim('"');
                    if (cur.Length > 0)
                    {
                        if (Directory.Exists(cur)) dlg.SelectedPath = cur;
                        else
                        {
                            string parent = Path.GetDirectoryName(cur.TrimEnd('\\'));
                            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) dlg.SelectedPath = parent;
                        }
                    }
                }
                catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string picked = dlg.SelectedPath;
                if (!string.IsNullOrEmpty(picked)) _txtDir.Text = picked;
            }
        }

        void AcceptInstall()
        {
            string raw = (_txtDir.Text ?? "").Trim().Trim('"');
            if (raw.Length == 0) { _err = "请填写安装位置，或点「浏览…」选择文件夹。"; Invalidate(); return; }
            if (!Path.IsPathRooted(raw)) { _err = "请填写完整的绝对路径，例如 C:\\Program Files\\Radmin VPN。"; Invalidate(); return; }
            string full;
            try { full = Path.GetFullPath(raw); } catch { _err = "安装位置不是有效的路径。"; Invalidate(); return; }
            string root = null;
            try { root = Path.GetPathRoot(full); } catch { }
            if (!string.IsNullOrEmpty(root) && string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            { _err = "不能安装到磁盘根目录，请选择一个子目录。"; Invalidate(); return; }
            try
            {
                foreach (char ch in Path.GetInvalidPathChars())
                    if (full.IndexOf(ch) >= 0) { _err = "安装位置包含无效字符。"; Invalidate(); return; }
                string rest = (root != null && full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) ? full.Substring(root.Length) : full;
                foreach (string part in rest.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    { _err = "安装位置包含无效的文件夹名。"; Invalidate(); return; }
                }
            }
            catch { }
            ChosenDir = full.TrimEnd('\\');
            Choice = 1;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Enter) { AcceptInstall(); e.Handled = true; e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        void DrawOne(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, font, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        void DrawWrapped(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paras = text.Replace("\r", "").Split('\n');
            int y = rect.Y;
            int lineH = TextRenderer.MeasureText(g, "Ag国", font).Height;
            foreach (string para in paras)
            {
                if (y + lineH > rect.Bottom + 2) break;
                Rectangle r = new Rectangle(rect.X, y, rect.Width, rect.Bottom - y);
                TextRenderer.DrawText(g, para, font, r, color, TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Size sz = TextRenderer.MeasureText(g, para, font, new Size(rect.Width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = sz.Height;
                if (h < lineH) h = lineH;
                y += h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            DrawOne(g, "安装 Radmin VPN（Radmin LAN）", _fTitle, new Rectangle(S(24), S(16), S(512), S(30)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            string ver = _tool != null ? _tool.Version : "";
            if (_tool != null && !string.IsNullOrEmpty(_tool.Build) && !string.Equals(_tool.Build, _tool.Version, StringComparison.OrdinalIgnoreCase))
                ver += "（build " + _tool.Build + "）";
            string l1 = "版本 " + ver + (_tool != null && _tool.Size > 0 ? " · 大小 " + Core.SizeText(_tool.Size) : "") + " · Inno Setup（/VERYSILENT /DIR）";
            DrawOne(g, l1, _fBody, new Rectangle(S(24), S(50), S(512), S(20)), P.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            string host = "";
            try { if (_tool != null && !string.IsNullOrEmpty(_tool.Url)) host = new Uri(_tool.Url).Host; } catch { }
            string l2 = "下载来源：官网" + (host.Length > 0 ? " " + host : "") + "（失败回退 GitHub 镜像；校验 sha256）";
            DrawOne(g, l2, _fSmall, new Rectangle(S(24), S(72), S(512), S(18)), P.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            string sha = _tool != null ? (_tool.Sha256 ?? "") : "";
            if (sha.Length > 24) sha = sha.Substring(0, 24) + "…";
            DrawOne(g, "sha256 " + sha, _fTiny, new Rectangle(S(24), S(91), S(512), S(16)), P.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            DrawOne(g, "安装位置（静默安装到这个目录，可改）：", _fBody, new Rectangle(S(24), S(114), S(430), S(20)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            using (GraphicsPath fp = P.RoundRect(new RectangleF(SF(24f), SF(136f), SF(424f), SF(32f)), SF(8f)))
            {
                using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
            }

            string hint = "安装到 Program Files 需要管理员权限：点「开始静默安装」后会弹出 UAC 确认（Radmin VPN Setup，发布者 Famatech），点「是」继续。\n想自己点安装向导？点「手动安装…」：下载后打开官方安装包（下载失败时改为打开官方下载页）；装完回到管理器点「刷新」即可。";
            DrawWrapped(g, hint, _fSmall, new Rectangle(S(24), S(180), S(512), S(86)), P.Sub);

            if (_err.Length > 0)
                DrawOne(g, "✗ " + _err, _fSmall, new Rectangle(S(24), S(268), S(512), S(20)), P.Err,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    // -------------------------------------------------- component detail dialog
    // v1.3: modal dark dialog with a component's metadata (status, version, size,
    // author, dependencies, source page) and its full description (`details` from
    // the preset, falling back to `description`), in a copyable read-only text box.
    class ComponentDetailDialog : Form
    {
        const int LOGIC_W = 560;
        const int LOGIC_H = 470;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        Preset _preset;
        ComponentDef _comp;
        bool _installed;
        bool _hasUpdate;
        string _gameDir = "";
        float _s = 1f;
        TextBox _txtDetails;
        FlatButton _btnPage, _btnClose;
        Font _fTitle, _fBody, _fSmall, _fButton, _fLabel;
        string _depsText = "无（独立组件）";
        int _rowCount = 6;
        int _detailsLabelY = 198, _detailsFieldY = 218, _detailsFieldH = 182;

        public ComponentDetailDialog(Preset preset, ComponentDef comp, bool installed, string gameDir)
        {
            _preset = preset;
            _comp = comp;
            _installed = installed;
            _gameDir = gameDir ?? "";
            _hasUpdate = installed && comp != null && Core.HasUpdate(_gameDir, comp);
            _rowCount = 6 + (comp != null && comp.Upstream != null ? 1 : 0) + (comp != null && comp.Nexus != null ? 1 : 0);
            Text = comp != null && !string.IsNullOrEmpty(comp.Name) ? comp.Name : "组件详情";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            _fBody = new Font("Microsoft YaHei UI", 9.5f);
            _fSmall = new Font("Microsoft YaHei UI", 9f);
            _fLabel = new Font("Microsoft YaHei UI", 8f);
            _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

            if (comp != null && comp.Requires != null && comp.Requires.Count > 0)
            {
                StringBuilder sb = new StringBuilder("需要前置：");
                for (int k = 0; k < comp.Requires.Count; k++)
                {
                    if (k > 0) sb.Append("、");
                    sb.Append(Core.ComponentShortName(preset, comp.Requires[k]));
                }
                _depsText = sb.ToString();
            }

            _txtDetails = new TextBox();
            _txtDetails.Multiline = true;
            _txtDetails.ReadOnly = true;
            _txtDetails.WordWrap = true;
            _txtDetails.ScrollBars = ScrollBars.Vertical;
            _txtDetails.BorderStyle = BorderStyle.None;
            _txtDetails.BackColor = P.Field;
            _txtDetails.ForeColor = P.Text;
            _txtDetails.Font = new Font("Microsoft YaHei UI", 9f);
            _txtDetails.TabStop = false;
            _txtDetails.HideSelection = false;
            string details = comp != null ? (string.IsNullOrEmpty(comp.Details) ? comp.Description : comp.Details) : "";
            _txtDetails.Text = (details ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            Controls.Add(_txtDetails);

            _btnPage = new FlatButton();
            _btnPage.Caption = "打开来源页";
            _btnPage.Font = _fButton;
            _btnPage.Radius = 9f;
            _btnPage.BackColor = P.Card;
            _btnPage.Click += delegate(object s, EventArgs e) { OpenPage(); };
            Controls.Add(_btnPage);

            _btnClose = new FlatButton();
            _btnClose.Caption = "关闭";
            _btnClose.Font = _fButton;
            _btnClose.Radius = 9f;
            _btnClose.Accent = true;
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };
            Controls.Add(_btnClose);

            this.Shown += delegate(object s, EventArgs e)
            {
                try { _txtDetails.SelectionLength = 0; _btnClose.Focus(); } catch { }
            };
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            _detailsLabelY = 66 + _rowCount * 21 + 4;
            _detailsFieldY = _detailsLabelY + 20;
            int fieldBottom = 400;
            _detailsFieldH = fieldBottom - _detailsFieldY;
            if (_detailsFieldH < 90) _detailsFieldH = 90;
            int txtY = _detailsFieldY + 10;
            int txtH = _detailsFieldH - 20;
            _txtDetails.Bounds = new Rectangle(S(34), S(txtY), S(492), S(txtH));
            bool hasPage = _comp != null && !string.IsNullOrEmpty(_comp.Page);
            _btnPage.Visible = hasPage;
            _btnPage.Bounds = new Rectangle(S(24), S(418), S(120), S(36));
            _btnClose.Bounds = new Rectangle(S(LOGIC_W - 24 - 90), S(418), S(90), S(36));
            ResumeLayout(false);
            Invalidate();
        }

        void OpenPage()
        {
            if (_comp == null || string.IsNullOrEmpty(_comp.Page)) return;
            try { Process.Start(new ProcessStartInfo(_comp.Page) { UseShellExecute = true }); }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                Close();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        void DrawOne(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, font, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        void DrawWrapped(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paras = text.Replace("\r", "").Split('\n');
            int y = rect.Y;
            int lineH = TextRenderer.MeasureText(g, "Ag国", font).Height;
            foreach (string para in paras)
            {
                if (y + lineH > rect.Bottom + 2) break;
                Rectangle r = new Rectangle(rect.X, y, rect.Width, rect.Bottom - y);
                TextRenderer.DrawText(g, para, font, r, color, TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Size sz = TextRenderer.MeasureText(g, para, font, new Size(rect.Width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = sz.Height;
                if (h < lineH) h = lineH;
                y += h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            string title = _comp != null ? _comp.Name : "";
            DrawWrapped(g, title, _fTitle, new Rectangle(S(24), S(14), S(512), S(46)), P.Text);

            string targetVer = _comp != null ? Core.TargetVersion(_comp) : "";
            string ver = !string.IsNullOrEmpty(targetVer) ? "v" + targetVer : "—";
            if (_comp != null && _comp.Upstream != null)
                ver += !string.IsNullOrEmpty(_comp.UpstreamVersion) ? "（上游）" : "（仓库回退）";
            string size = _comp != null && _comp.Size > 0 ? Core.SizeText(_comp.Size) + "（" + _comp.Size.ToString("N0") + " 字节）" : "—";
            string author = _comp != null && !string.IsNullOrEmpty(_comp.Author) ? _comp.Author : "—";
            string page = _comp != null && !string.IsNullOrEmpty(_comp.Page) ? _comp.Page : "—";
            string pageShort = page;
            if (pageShort.Length > 64) pageShort = pageShort.Substring(0, 61) + "…";
            string st = _installed ? "已安装" : "未安装";
            if (_hasUpdate && _comp != null)
                st += " · 可更新 v" + Core.InstalledVersion(_gameDir, _comp.Id) + " → v" + targetVer;
            if (_installed && !string.IsNullOrEmpty(_gameDir)) st += " · " + _gameDir;
            List<string> labels = new List<string>(new string[] { "状态", "版本", "大小", "作者", "依赖", "来源" });
            List<string> values = new List<string>(new string[] { st, ver, size, author, _depsText, pageShort });
            if (_comp != null && _comp.Upstream != null)
            {
                labels.Add("下载");
                string utxt = "上游优先（" + _comp.Upstream.Repo +
                    (!string.IsNullOrEmpty(_comp.UpstreamTag) ? " " + _comp.UpstreamTag : "") + "，失败回退 GitHub 仓库）";
                if (string.IsNullOrEmpty(_comp.UpstreamVersion) && !string.IsNullOrEmpty(_comp.UpstreamError))
                    utxt = "上游不可用（" + GitHubMirror.ShortErr(_comp.UpstreamError, 40) + "）→ 回退仓库 v" + _comp.Version;
                values.Add(utxt);
            }
            if (_comp != null && _comp.Nexus != null)
            {
                labels.Add("下载");
                values.Add("Nexus 优先（mod " + _comp.Nexus.ModId + "，失败回退 GitHub 仓库）");
            }
            int rowY = S(66);
            int rowH = S(21);
            for (int i = 0; i < labels.Count; i++)
            {
                DrawOne(g, labels[i], _fLabel, new Rectangle(S(24), rowY, S(54), rowH), P.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                Color vc = (i == 0 && _installed) ? (_hasUpdate ? P.Accent : P.Good) : P.Text;
                DrawOne(g, values[i], _fSmall, new Rectangle(S(84), rowY, S(452), rowH), vc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                rowY += rowH;
            }

            DrawOne(g, "详细说明", _fLabel, new Rectangle(S(24), S(_detailsLabelY), S(200), S(16)), P.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using (GraphicsPath fp = P.RoundRect(new RectangleF(SF(24f), SF(_detailsFieldY), SF(512f), SF(_detailsFieldH)), SF(10f)))
            {
                using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
            }
        }
    }

    // ------------------------------------------------------------ analyse dialog
    // v1.9: 静态侦察结果 + 「未知游戏」尝试面板：
    //   自动尝试（推荐方法）/ 手动尝试… / 卸载还原 / 启动游戏 / 保存为预设草稿。
    // For a supported preset (unknownGame=false) it stays a read-only report.
    class AnalyseDialog : Form
    {
        const int LOGIC_W = 680;
        const int LOGIC_H = 660;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        GameAnalysis _res;
        string _dir, _name, _appId, _gameExe;
        bool _unknown;
        float _s = 1f;
        TextBox _txt;
        FlatButton _btnAuto, _btnManual, _btnUninstall, _btnLaunch, _btnSave, _btnClose;
        Font _fTitle, _fBody, _fSmall, _fButton, _fBadge;
        RectangleF _badgeRect;
        bool _busy;
        string _status = "";
        Color _statusColor = P.Sub;
        const string DefaultStatus = "";

        public bool Changed;      // installed / uninstalled something
        public bool DraftSaved;   // local preset draft written

        public AnalyseDialog(GameAnalysis res, string dir, string name, string appId, bool unknownGame, string knownExe)
        {
            _res = res;
            _dir = dir ?? "";
            _name = name ?? "";
            _appId = appId ?? "";
            _unknown = unknownGame;
            _gameExe = unknownGame ? (res != null ? res.MainExe : "") : (knownExe ?? "");
            Text = unknownGame ? "分析 / 尝试未知游戏" : "静态侦察结果";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            _fBody = new Font("Microsoft YaHei UI", 9f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _fBadge = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);

            _txt = new TextBox();
            _txt.Multiline = true;
            _txt.ReadOnly = true;
            _txt.WordWrap = true;
            _txt.ScrollBars = ScrollBars.Vertical;
            _txt.BorderStyle = BorderStyle.None;
            _txt.BackColor = P.Field;
            _txt.ForeColor = P.Text;
            _txt.Font = new Font("Microsoft YaHei UI", 9f);
            _txt.TabStop = false;
            string report = res != null ? res.ToText() : "";
            report = report.Replace("[analyse] ", "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            _txt.Text = report;
            Controls.Add(_txt);

            _btnAuto = MakeBtn("自动尝试（推荐）", true);
            _btnAuto.Click += delegate(object s, EventArgs e) { OnAuto(); };
            _btnManual = MakeBtn("手动尝试…", false);
            _btnManual.Click += delegate(object s, EventArgs e) { OnManual(); };
            _btnUninstall = MakeBtn("卸载 / 还原", false);
            _btnUninstall.Click += delegate(object s, EventArgs e) { OnUninstall(); };
            _btnLaunch = MakeBtn("启动游戏", false);
            _btnLaunch.Click += delegate(object s, EventArgs e) { OnLaunch(); };
            _btnSave = MakeBtn("保存为预设草稿", false);
            _btnSave.Click += delegate(object s, EventArgs e) { OnSave(); };
            _btnClose = MakeBtn("关闭", true);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };

            if (_res != null) SetStatus(_res.RecommendText ?? "", P.Sub);
        }

        FlatButton MakeBtn(string caption, bool accent)
        {
            FlatButton b = new FlatButton();
            b.Caption = caption;
            b.Font = _fButton;
            b.Radius = 9f;
            if (accent) b.Accent = true;
            Controls.Add(b);
            return b;
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        void InvokeUi(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
        }

        void SetStatus(string text, Color color)
        {
            _status = text ?? "";
            _statusColor = color;
            try { Invalidate(); } catch { }
        }

        bool IsInstalled()
        {
            try { return TryFlow.InstalledIds(_dir).Count > 0; } catch { return false; }
        }

        void RefreshState()
        {
            bool installed = IsInstalled();
            if (_unknown)
            {
                bool canTry = _res != null && (_res.Recommend ?? "none") != "none";
                _btnAuto.Visible = true;
                _btnManual.Visible = true;
                _btnUninstall.Visible = installed;
                _btnSave.Visible = true;
                _btnAuto.Enabled = !_busy && canTry && !string.IsNullOrEmpty(_res.MainExe);
                _btnManual.Enabled = !_busy && !string.IsNullOrEmpty(_res.MainExe);
                _btnUninstall.Enabled = !_busy && installed;
                _btnSave.Enabled = !_busy;
                _btnAuto.Caption = _busy ? "正在处理…" : (canTry ? "自动尝试（推荐）" : "自动尝试（不推荐）");
            }
            else
            {
                _btnAuto.Visible = false;
                _btnManual.Visible = false;
                _btnUninstall.Visible = false;
                _btnSave.Visible = false;
            }
            _btnLaunch.Visible = !string.IsNullOrEmpty(_gameExe);
            _btnLaunch.Enabled = !_busy && !string.IsNullOrEmpty(_gameExe);
            _btnClose.Enabled = !_busy;
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
            RefreshState();
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            _txt.Bounds = new Rectangle(S(24), S(150), S(632), S(300));
            _btnAuto.Bounds = new Rectangle(S(24), S(508), S(196), S(36));
            _btnManual.Bounds = new Rectangle(S(228), S(508), S(120), S(36));
            _btnUninstall.Bounds = new Rectangle(S(356), S(508), S(120), S(36));
            _btnLaunch.Bounds = new Rectangle(S(484), S(508), S(120), S(36));
            _btnSave.Bounds = new Rectangle(S(24), S(554), S(170), S(36));
            _btnClose.Bounds = new Rectangle(S(LOGIC_W - 24 - 90), S(554), S(90), S(36));
            ResumeLayout(false);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                if (!_busy) Close();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        // ------------------------------------------------------------ actions
        void Progress(int p, string msg)
        {
            InvokeUi(delegate { if (!IsDisposed) SetStatus(msg, P.Sub); });
        }

        void FinishInstall(Exception err)
        {
            if (IsDisposed) return;
            _busy = false;
            if (err != null)
            {
                SetStatus("✗ 尝试失败：" + err.Message, P.Err);
            }
            else
            {
                Changed = true;
                SetStatus("✓ 已安装基座（可一键「卸载 / 还原」回原版）。点「启动游戏」试试，成功后「保存为预设草稿」。", P.Good);
            }
            RefreshState();
        }

        void OnAuto()
        {
            if (_busy || _res == null) return;
            string mk = _res.Recommend ?? "none";
            if (mk == "none") { SetStatus(_res.RecommendText ?? "不建议尝试。", P.Warn); return; }
            if (string.IsNullOrEmpty(_res.MainExe)) { SetStatus("✗ 找不到游戏主 exe（无法安装）。", P.Err); return; }
            string autoApp = string.IsNullOrEmpty(_res.AppId) ? (_appId ?? "") : _res.AppId;
            if (string.IsNullOrEmpty(autoApp)) { SetStatus("未检测到 Steam AppID：请点「手动尝试…」填写 AppID（或用 Steam 库里带 AppID 的条目）。", P.Warn); return; }
            _busy = true;
            SetStatus("正在安装：" + TryFlow.MethodLabel(mk) + "…", P.Sub);
            RefreshState();
            GameAnalysis res = _res;
            string dir = _dir, name = _name;
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                try { TryFlow.Install(res, dir, name, mk, null, autoApp, Core.DefaultNick(), Progress); }
                catch (Exception ex) { err = ex; }
                InvokeUi(delegate { FinishInstall(err); });
            });
        }

        void OnManual()
        {
            if (_busy || _res == null) return;
            if (string.IsNullOrEmpty(_res.MainExe)) { SetStatus("✗ 找不到游戏主 exe（无法安装）。", P.Err); return; }
            using (ManualTryDialog dlg = new ManualTryDialog(_res))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.Choice == 4) { SetStatus("已取消：不安装，只看分析结论。", P.Sub); return; }
                if (dlg.Choice == 5)
                {
                    string zip = dlg.ZipPath;
                    _busy = true;
                    SetStatus("正在安装手动选择的组件包：" + zip + "…", P.Sub);
                    RefreshState();
                    GameAnalysis res = _res; string dir = _dir, name = _name; string dlgApp = dlg.AppId;
                    ThreadPool.QueueUserWorkItem(delegate(object st)
                    {
                        Exception err = null;
                        try { TryFlow.InstallZip(res, dir, name, zip, dlgApp, Core.DefaultNick(), Progress); }
                        catch (Exception ex) { err = ex; }
                        InvokeUi(delegate { FinishInstall(err); });
                    });
                    return;
                }
                string mk = dlg.Choice == 1 ? "offline" : (dlg.Choice == 2 ? "steam" : "eos");
                string tdir = dlg.TargetDir;
                string dlgApp2 = dlg.AppId;
                _busy = true;
                SetStatus("正在安装：" + TryFlow.MethodLabel(mk) + "…", P.Sub);
                RefreshState();
                GameAnalysis res2 = _res; string dir2 = _dir, name2 = _name;
                ThreadPool.QueueUserWorkItem(delegate(object st)
                {
                    Exception err = null;
                    try { TryFlow.Install(res2, dir2, name2, mk, tdir, dlgApp2, Core.DefaultNick(), Progress); }
                    catch (Exception ex) { err = ex; }
                    InvokeUi(delegate { FinishInstall(err); });
                });
            }
        }

        void OnUninstall()
        {
            if (_busy || !IsInstalled()) return;
            _busy = true;
            SetStatus("正在卸载 / 还原…", P.Sub);
            RefreshState();
            string dir = _dir;
            ThreadPool.QueueUserWorkItem(delegate(object st)
            {
                Exception err = null;
                try { TryFlow.UninstallAll(dir, Progress); }
                catch (Exception ex) { err = ex; }
                InvokeUi(delegate
                {
                    if (IsDisposed) return;
                    _busy = false;
                    if (err != null) SetStatus("✗ 卸载失败：" + err.Message, P.Err);
                    else { Changed = true; SetStatus("✓ 已卸载并还原原版文件（原版 steam_api64.dll 已恢复）。", P.Good); }
                    RefreshState();
                });
            });
        }

        void OnLaunch()
        {
            if (_busy) return;
            try
            {
                if (!TryFlow.LaunchGame(_dir, _gameExe))
                {
                    SetStatus("✗ 启动失败：找不到 " + _gameExe, P.Err);
                    return;
                }
                SetStatus("已启动游戏：" + _gameExe + "（进去看看是否能离线进菜单 / 多人）", P.Sub);
            }
            catch (Exception ex) { SetStatus("✗ 启动失败：" + ex.Message, P.Err); }
        }

        void OnSave()
        {
            if (_busy) return;
            try
            {
                string path = TryFlow.SaveDraft(_res, _dir, _name);
                DraftSaved = true;
                SetStatus("✓ 已保存本地预设草稿：\n" + path + "\n（把该文件放入仓库 presets/<id>.json 并登记 presets/index.json 即可贡献；下次启动生效）", P.Good);
            }
            catch (Exception ex) { SetStatus("✗ 保存草稿失败：" + ex.Message, P.Err); }
        }

        // -------------------------------------------------------------- paint
        void DrawWrapped(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paras = text.Replace("\r", "").Split('\n');
            int y = rect.Y;
            int lineH = TextRenderer.MeasureText(g, "Ag国", font).Height;
            foreach (string para in paras)
            {
                if (y + lineH > rect.Bottom + 2) break;
                Rectangle r = new Rectangle(rect.X, y, rect.Width, rect.Bottom - y);
                TextRenderer.DrawText(g, para, font, r, color, TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Size sz = TextRenderer.MeasureText(g, para, font, new Size(rect.Width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = sz.Height;
                if (h < lineH) h = lineH;
                y += h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            string title = (_unknown ? "分析 / 尝试未知游戏" : "静态侦察（只读）");
            if (!string.IsNullOrEmpty(_name)) title += " — " + _name;
            if (_res != null && !string.IsNullOrEmpty(_res.Engine)) title += " · " + _res.Engine;
            TextRenderer.DrawText(g, title, _fTitle, new Rectangle(S(24), S(14), S(632), S(30)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // verdict badge
            string method = _res != null ? _res.Method : "?";
            Color badgeCol = P.Accent;
            if (method == "S7") badgeCol = P.Err;
            else if (method == "S5") badgeCol = P.Warn;
            else if (method == "S4") badgeCol = P.PlannedBlue;
            string badge = method + " · " + (_res != null ? _res.Confidence + "%" : "");
            Size bs = TextRenderer.MeasureText(g, badge, _fBadge);
            _badgeRect = new RectangleF(SF(24f), SF(50f), bs.Width + SF(22f), SF(28f));
            using (GraphicsPath bp = P.RoundRect(_badgeRect, SF(9f)))
            using (SolidBrush b = new SolidBrush(badgeCol)) g.FillPath(b, bp);
            TextRenderer.DrawText(g, badge, _fBadge, Rectangle.Round(_badgeRect), P.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            string reason = _res != null ? (_res.Reason ?? "") : "";
            Rectangle rr = new Rectangle(S(24) + (int)_badgeRect.Width + S(12), S(48), S(632) - (int)_badgeRect.Width - S(12), S(50));
            DrawWrapped(g, reason, _fSmall, rr, P.Sub);

            // recommendation line
            string rec = _res != null ? (_res.RecommendText ?? "") : "";
            Color recCol = P.Good;
            if (_res != null && (_res.Recommend == "none")) recCol = P.Warn;
            if (_unknown) DrawWrapped(g, rec, _fBody, new Rectangle(S(24), S(104), S(632), S(40)), recCol);

            // report field frame (the TextBox sits inside)
            using (GraphicsPath fp = P.RoundRect(new RectangleF(SF(24f), SF(150f), SF(632f), SF(300f)), SF(10f)))
            {
                using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
            }
            // status line
            Color sc = _statusColor;
            if (_status.Length > 0) DrawWrapped(g, _status, _fSmall, new Rectangle(S(24), S(456), S(632), S(46)), sc);
        }
    }

    // ------------------------------------------------------- manual try dialog (v1.9)
    // 手动尝试：自己选方法（仅离线 / 离线+局域网 / EOS 基座 / 不装 / 自行选组件 zip）
    // 和落点 target_dir（相对游戏目录，可空 = 根目录）。
    class ManualTryDialog : Form
    {
        const int LOGIC_W = 600;
        const int LOGIC_H = 470;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        GameAnalysis _res;
        float _s = 1f;
        RadioButton _rbOffline, _rbSteam, _rbEos, _rbNone, _rbZip;
        TextBox _txtTarget, _txtZip, _txtAppId;
        FlatButton _btnBrowse, _btnOk, _btnCancel;
        Font _fTitle, _fBody, _fSmall, _fButton;
        string _dirDefaultSteam, _dirDefaultEos;
        int _targetLabelY;

        public int Choice = 0;       // 1 offline, 2 steam, 3 eos, 4 none, 5 zip
        public string TargetDir = "";
        public string ZipPath = "";
        public string AppId = "";
        int _appIdLabelY;

        public ManualTryDialog(GameAnalysis res)
        {
            _res = res;
            _dirDefaultSteam = res != null ? (res.SteamApiDir ?? "") : "";
            _dirDefaultEos = res != null ? (res.EosDir ?? "") : "";
            Text = "手动尝试";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            _fBody = new Font("Microsoft YaHei UI", 9.5f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

            _rbOffline = MakeRadio("仅离线（steam-base 离线身份；原生 LAN/IP 直连可直接用）", true);
            _rbSteam = MakeRadio("离线 + 局域网（steam-base：gbe_fork 离线身份 + 局域网大厅/P2P）", false);
            _rbEos = MakeRadio("EOS 基座（EOS-Reimagined 分叉，替换 EOSSDK-Win64-Shipping.dll）", false);
            _rbNone = MakeRadio("不装，只看分析结论", false);
            _rbZip = MakeRadio("自行选择组件文件（带 manifest.json 的组件 zip）", false);
            _rbSteam.CheckedChanged += delegate(object s, EventArgs e) { if (_rbSteam.Checked) _txtTarget.Text = _dirDefaultSteam; };
            _rbEos.CheckedChanged += delegate(object s, EventArgs e) { if (_rbEos.Checked) _txtTarget.Text = _dirDefaultEos; };
            _rbOffline.CheckedChanged += delegate(object s, EventArgs e) { if (_rbOffline.Checked) _txtTarget.Text = _dirDefaultSteam; };

            _txtTarget = new TextBox();
            _txtTarget.BackColor = P.Field;
            _txtTarget.ForeColor = P.Text;
            _txtTarget.BorderStyle = BorderStyle.FixedSingle;
            _txtTarget.Font = _fBody;
            _txtTarget.Text = _dirDefaultSteam;
            Controls.Add(_txtTarget);

            _txtZip = new TextBox();
            _txtZip.BackColor = P.Field;
            _txtZip.ForeColor = P.Text;
            _txtZip.BorderStyle = BorderStyle.FixedSingle;
            _txtZip.Font = _fBody;
            Controls.Add(_txtZip);

            _txtAppId = new TextBox();
            _txtAppId.BackColor = P.Field;
            _txtAppId.ForeColor = P.Text;
            _txtAppId.BorderStyle = BorderStyle.FixedSingle;
            _txtAppId.Font = _fBody;
            _txtAppId.Text = res != null ? (res.AppId ?? "") : "";
            Controls.Add(_txtAppId);

            _btnBrowse = new FlatButton();
            _btnBrowse.Caption = "浏览…";
            _btnBrowse.Font = _fButton;
            _btnBrowse.Radius = 8f;
            _btnBrowse.Click += delegate(object s, EventArgs e) { OnBrowse(); };
            Controls.Add(_btnBrowse);

            _btnOk = new FlatButton();
            _btnOk.Caption = "安装 / 确定";
            _btnOk.Font = _fButton;
            _btnOk.Radius = 9f;
            _btnOk.Accent = true;
            _btnOk.Click += delegate(object s, EventArgs e) { OnOk(); };
            Controls.Add(_btnOk);

            _btnCancel = new FlatButton();
            _btnCancel.Caption = "取消";
            _btnCancel.Font = _fButton;
            _btnCancel.Radius = 9f;
            _btnCancel.Click += delegate(object s, EventArgs e) { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnCancel);
        }

        RadioButton MakeRadio(string caption, bool checked_)
        {
            RadioButton r = new RadioButton();
            r.Text = caption;
            r.Checked = checked_;
            r.AutoSize = true;
            r.ForeColor = P.Text;
            r.BackColor = P.Card;
            r.Font = _fBody;
            r.TabStop = true;
            Controls.Add(r);
            return r;
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        void OnBrowse()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "组件 zip (*.zip)|*.zip|所有文件 (*.*)|*.*";
                dlg.Title = "选择组件文件（zip，内含 manifest.json）";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _txtZip.Text = dlg.FileName;
                _rbZip.Checked = true;
            }
        }

        void OnOk()
        {
            if (_rbNone.Checked) { Choice = 4; DialogResult = DialogResult.OK; Close(); return; }
            if (_rbZip.Checked)
            {
                if (!File.Exists(_txtZip.Text.Trim())) { _btnOk.Caption = "请选择 zip 文件"; return; }
                Choice = 5;
                AppId = _txtAppId.Text.Trim();
                ZipPath = _txtZip.Text.Trim();
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            Choice = _rbOffline.Checked ? 1 : (_rbSteam.Checked ? 2 : 3);
            AppId = _txtAppId.Text.Trim();
            TargetDir = _txtTarget.Text.Trim().Replace('\\', '/').Trim('/');
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            int x = S(30), y = S(64), w = S(540);
            _rbOffline.Location = new Point(x, y); y += S(34);
            _rbSteam.Location = new Point(x, y); y += S(34);
            _rbEos.Location = new Point(x, y); y += S(34);
            _rbNone.Location = new Point(x, y); y += S(34);
            _rbZip.Location = new Point(x, y); y += S(32);
            _txtZip.Location = new Point(x, y); _txtZip.Size = new Size(S(440), S(24));
            _btnBrowse.Bounds = new Rectangle(S(LOGIC_W - 30 - 84), y - S(2), S(84), S(28));
            y += S(38);
            _targetLabelY = y;
            _txtTarget.Location = new Point(x, y + S(20)); _txtTarget.Size = new Size(S(540), S(24));
            _appIdLabelY = y + S(56);
            _txtAppId.Location = new Point(x, y + S(76)); _txtAppId.Size = new Size(S(200), S(24));
            _btnOk.Bounds = new Rectangle(S(LOGIC_W - 30 - 100 - 10 - 90), S(LOGIC_H - 26 - 36), S(100), S(36));
            _btnCancel.Bounds = new Rectangle(S(LOGIC_W - 30 - 90), S(LOGIC_H - 26 - 36), S(90), S(36));
            ResumeLayout(false);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                // only drag when clicking a non-control area (labels are painted, controls handle themselves)
                if (e.Y < S(50) || e.Y > S(LOGIC_H) - S(70))
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, 0x2, 0);
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, "手动尝试 — 选择方法与落点（可选）", _fTitle, new Rectangle(S(28), S(16), S(540), S(30)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "组件落点 target_dir（相对游戏目录；可空 = 根目录）", _fSmall,
                new Rectangle(S(30), _targetLabelY, S(540), S(18)), P.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Steam AppID（可选，写入 steam_settings/steam_appid.txt）", _fSmall,
                new Rectangle(S(30), _appIdLabelY, S(540), S(18)), P.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "装前会自动备份原版文件；之后可在结果面板「卸载 / 还原」。", _fSmall,
                new Rectangle(S(30), S(LOGIC_H) - S(58), S(400), S(18)), P.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    // ---------------------------------------------------------- settings dialog
    // v1.4: Nexus Mods API key.  The key is stored in
    // %APPDATA%\SteamLAN\settings.json and never echoed (masked input, status shows
    // only the length); env NEXUS_API_KEY takes precedence.
    class SettingsDialog : Form
    {
        const int LOGIC_W = 560;
        const int LOGIC_H = 640;
        const int NODE_COLS = 2;
        const int NODE_VISIBLE_ROWS = 8;
        const int NODE_TOP = 276;
        const int NODE_ROW_H = 28;
        const int NODE_COL_W = 250;

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        float _s = 1f;
        TextBox _txtKey, _txtMirror;
        FlatButton _btnSave, _btnClear, _btnCancel, _btnCredits;
        List<GitHubMirror.NodeOption> _nodes = new List<GitHubMirror.NodeOption>();
        List<FlatButton> _nodeBtns = new List<FlatButton>();
        int _nodeRows = 1, _nodeScroll = 0;
        Font _fTitle, _fBody, _fSmall, _fTiny, _fButton;
        string _statusText = "";
        string _msg = "";
        string _nodeKey = "auto";
        Color _msgColor = P.Sub;

        public string Message = "";
        public bool MessageIsError;

        public SettingsDialog()
        {
            Text = "设置";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            _fBody = new Font("Microsoft YaHei UI", 9.5f);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fTiny = new Font("Microsoft YaHei UI", 8f);
            _fButton = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _statusText = CurrentStatus();

            _txtKey = new TextBox();
            _txtKey.BorderStyle = BorderStyle.None;
            _txtKey.BackColor = P.Field;
            _txtKey.ForeColor = P.Text;
            _txtKey.Font = new Font("Microsoft YaHei UI", 9.5f);
            _txtKey.AutoSize = false;
            _txtKey.PasswordChar = '●';
            _txtKey.UseSystemPasswordChar = false;
            Controls.Add(_txtKey);

            _btnSave = Make("保存", true);
            _btnClear = Make("清除已保存的 Key", false);
            _btnCancel = Make("取消", false);
            _btnCredits = Make("致谢 / 第三方许可…", false);
            Controls.Add(_btnSave);
            Controls.Add(_btnClear);
            Controls.Add(_btnCancel);
            Controls.Add(_btnCredits);

            _btnSave.Click += delegate(object s, EventArgs e) { OnSave(); };
            _btnClear.Click += delegate(object s, EventArgs e) { OnClear(); };
            _btnCancel.Click += delegate(object s, EventArgs e) { DialogResult = DialogResult.Cancel; Close(); };
            _btnCredits.Click += delegate(object s, EventArgs e) { OpenCredits(); };

            // v2.6: download node / source selector.  Data-driven list:
            // auto / off / direct / GitLab / each prefix mirror / each raw CDN
            // (jsDelivr) / custom prefix; order and URLs come from
            // GitHubMirror.Nodes() (mirrors.json + built-in defaults).
            _nodeKey = GitHubMirror.Node();
            _nodes = GitHubMirror.Nodes();
            for (int i = 0; i < _nodes.Count; i++)
            {
                GitHubMirror.NodeOption o = _nodes[i];
                FlatButton b = Make(o.Label, false);
                b.Font = _fSmall;
                b.Radius = 7f;
                b.Tag = o.Key;
                b.Click += delegate(object s, EventArgs e)
                {
                    FlatButton fb = s as FlatButton;
                    SetNode(fb != null && fb.Tag != null ? fb.Tag.ToString() : "auto");
                };
                b.MouseWheel += delegate(object s, MouseEventArgs e) { ScrollNodes(e.Delta); };
                Controls.Add(b);
                _nodeBtns.Add(b);
            }
            _nodeRows = Math.Max(1, (_nodes.Count + NODE_COLS - 1) / NODE_COLS);

            _txtMirror = new TextBox();
            _txtMirror.BorderStyle = BorderStyle.None;
            _txtMirror.BackColor = P.Field;
            _txtMirror.ForeColor = P.Text;
            _txtMirror.Font = new Font("Microsoft YaHei UI", 9.5f);
            _txtMirror.AutoSize = false;
            string cp = GitHubMirror.CustomPrefix();
            _txtMirror.Text = cp.Length > 0 ? cp : "https://gh-proxy.com/";
            Controls.Add(_txtMirror);
            SetNode(_nodeKey);

            this.Shown += delegate(object s, EventArgs e)
            {
                try { _txtKey.SelectionLength = 0; _txtKey.Focus(); } catch { }
            };
        }

        void SetNode(string key)
        {
            string n = GitHubMirror.NormalizeNode(key);
            if (n.Length == 0) n = "auto";
            _nodeKey = n;
            for (int i = 0; i < _nodeBtns.Count; i++)
            {
                string k = _nodeBtns[i].Tag as string ?? "";
                _nodeBtns[i].Accent = string.Equals(k, _nodeKey, StringComparison.Ordinal);
            }
            int sel = -1;
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i].Key == _nodeKey) { sel = i; break; }
            if (sel >= 0)
            {
                int row = sel / NODE_COLS;
                if (row < _nodeScroll) _nodeScroll = row;
                if (row >= _nodeScroll + NODE_VISIBLE_ROWS) _nodeScroll = row - NODE_VISIBLE_ROWS + 1;
                if (_nodeScroll < 0) _nodeScroll = 0;
                int max = Math.Max(0, _nodeRows - NODE_VISIBLE_ROWS);
                if (_nodeScroll > max) _nodeScroll = max;
            }
            _txtMirror.Visible = _nodeKey == "custom";
            LayoutNodes();
            Invalidate();
        }

        void ScrollNodes(int delta)
        {
            int max = Math.Max(0, _nodeRows - NODE_VISIBLE_ROWS);
            if (max <= 0) return;
            int ns = _nodeScroll + (delta > 0 ? -1 : 1);
            if (ns < 0) ns = 0;
            if (ns > max) ns = max;
            if (ns == _nodeScroll) return;
            _nodeScroll = ns;
            LayoutNodes();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollNodes(e.Delta);
            base.OnMouseWheel(e);
        }

        string MirrorDesc()
        {
            return GitHubMirror.DescribeNode(_nodeKey);
        }

        FlatButton Make(string caption, bool accent)
        {
            FlatButton b = new FlatButton();
            b.Caption = caption;
            b.Font = _fButton;
            b.Accent = accent;
            b.Radius = 9f;
            return b;
        }

        string CurrentStatus()
        {
            if (NexusClient.HasEnvApiKey())
            {
                string e = (Environment.GetEnvironmentVariable("NEXUS_API_KEY") ?? "").Trim();
                return "当前：使用环境变量 NEXUS_API_KEY（长度 " + e.Length + "，优先于已保存的 Key）";
            }
            string saved = NexusClient.GetSavedApiKey();
            if (saved.Length > 0) return "当前：已保存 API Key（长度 " + saved.Length + "，不回显）";
            return "当前：未设置（组件会直接从 GitHub 仓库下载）";
        }

        void OnSave()
        {
            string k = (_txtKey.Text ?? "").Trim();
            string custom = (_txtMirror.Text ?? "").Trim();
            if (_nodeKey == "custom")
            {
                if (custom.Length == 0)
                {
                    _msg = "自定义前缀需要填 url（如 https://gh-proxy.com/）。";
                    _msgColor = P.Err;
                    Invalidate();
                    return;
                }
                if (custom.IndexOf("://", StringComparison.Ordinal) < 0 && !custom.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    custom = "https://" + custom;
                if (!custom.EndsWith("/")) custom += "/";
            }
            try
            {
                bool keyChanged = false;
                if (k.Length > 0) { NexusClient.SaveApiKey(k); keyChanged = true; }
                GitHubMirror.SaveNode(_nodeKey, _nodeKey == "custom" ? custom : "");
                Message = keyChanged ? "设置已保存（Nexus API Key + 下载节点）。" : "设置已保存（下载节点；Nexus API Key 未修改）。";
                MessageIsError = false;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                _msg = "保存失败：" + ex.Message;
                _msgColor = P.Err;
                Invalidate();
            }
        }

        // v2.7: 致谢 / 第三方许可 对话框（入口在设置里）
        void OpenCredits()
        {
            using (CreditsDialog dlg = new CreditsDialog())
                dlg.ShowDialog(this);
        }

        void OnClear()
        {
            try { NexusClient.ClearApiKey(); } catch { }
            _txtKey.Text = "";
            _statusText = CurrentStatus();
            Message = NexusClient.HasEnvApiKey()
                ? "已清除保存的 Nexus API Key（环境变量 NEXUS_API_KEY 仍然生效）。"
                : "已清除保存的 Nexus API Key。";
            MessageIsError = false;
            DialogResult = DialogResult.OK;
            Close();
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
        }

        void LayoutNodes()
        {
            for (int i = 0; i < _nodeBtns.Count; i++)
            {
                int row = i / NODE_COLS, col = i % NODE_COLS;
                int vis = row - _nodeScroll;
                if (vis < 0 || vis >= NODE_VISIBLE_ROWS) { _nodeBtns[i].Visible = false; continue; }
                _nodeBtns[i].Bounds = new Rectangle(
                    S(24 + col * (NODE_COL_W + 12)), S(NODE_TOP + vis * NODE_ROW_H), S(NODE_COL_W), S(24));
                _nodeBtns[i].Visible = true;
            }
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            _txtKey.Bounds = new Rectangle(S(34), S(186), S(492), S(24));
            _txtMirror.Bounds = new Rectangle(S(34), S(540), S(492), S(24));
            _btnSave.Bounds = new Rectangle(S(24), S(580), S(96), S(38));
            _btnClear.Bounds = new Rectangle(S(130), S(580), S(156), S(38));
            _btnCancel.Bounds = new Rectangle(S(LOGIC_W - 24 - 90), S(580), S(90), S(38));
            _btnCredits.Bounds = new Rectangle(S(292), S(580), S(146), S(38));
            LayoutNodes();
            ResumeLayout(false);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Enter) { OnSave(); e.Handled = true; e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        void DrawOne(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, font, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        void DrawWrapped(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] paras = text.Replace("\r", "").Split('\n');
            int y = rect.Y;
            int lineH = TextRenderer.MeasureText(g, "Ag国", font).Height;
            foreach (string para in paras)
            {
                if (y + lineH > rect.Bottom + 2) break;
                Rectangle r = new Rectangle(rect.X, y, rect.Width, rect.Bottom - y);
                TextRenderer.DrawText(g, para, font, r, color, TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                Size sz = TextRenderer.MeasureText(g, para, font, new Size(rect.Width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = sz.Height;
                if (h < lineH) h = lineH;
                y += h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            DrawOne(g, "设置 · Nexus API Key / 下载节点（下载源）", _fTitle, new Rectangle(S(24), S(16), S(512), S(30)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            string info =
                "Nexus 优先下载：带 nexus 配置的组件先走 Nexus，无 Key / 超时 / 失败 / 校验不过自动回退 GitHub 仓库。\n" +
                "Key 在 nexusmods.com → Account settings → API Keys 生成；download_link 仅 Premium 可用（免费 403 回退）。\n" +
                "API Key 存 %APPDATA%\\SteamLAN\\settings.json（不回显）；环境变量 NEXUS_API_KEY 优先。";
            DrawOne(g, info, _fSmall, new Rectangle(S(24), S(48), S(512), S(78)), P.Sub,
                TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left);

            DrawOne(g, _statusText, _fBody, new Rectangle(S(24), S(132), S(512), S(20)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            DrawOne(g, "输入新的 Nexus API Key（留空 = 保持当前）：", _fSmall, new Rectangle(S(24), S(160), S(480), S(18)), P.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using (GraphicsPath fp = P.RoundRect(new RectangleF(SF(24f), SF(180f), SF(512f), SF(34f)), SF(8f)))
            {
                using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
            }
            if (_msg.Length > 0)
                DrawOne(g, _msg, _fSmall, new Rectangle(S(24), S(222), S(512), S(20)), _msgColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            DrawOne(g, "下载节点 / 下载源（列表取自 manager/mirrors.json，改列表不用重发 EXE）：", _fSmall, new Rectangle(S(24), S(250), S(512), S(18)), P.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            DrawWrapped(g, "当前：" + MirrorDesc(), _fTiny, new Rectangle(S(24), S(502), S(512), S(32)), P.Faint);

            if (_nodeKey == "custom")
            {
                using (GraphicsPath fp = P.RoundRect(new RectangleF(SF(24f), SF(536f), SF(512f), SF(34f)), SF(8f)))
                {
                    using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                    using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
                }
                if (_txtMirror.Text.Trim().Length == 0)
                    DrawOne(g, "https://gh-proxy.com/", _fSmall, new Rectangle(S(34), S(540), S(480), S(24)), P.Faint,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    // ------------------------------------------------------------ credits dialog
    // v2.7: 「致谢 / 第三方许可」页面（入口：设置对话框底部「致谢 / 第三方许可…」）。
    // 数据内置在 exe 里（离线可看），与仓库 THIRD_PARTY_NOTICES.md 对应：每条列
    // 名称 / 作者 / 许可证 / 链接 / 用途；底部按钮打开仓库里的
    // THIRD_PARTY_NOTICES.md、LICENSE、LICENSES/LGPL-3.0.txt（Process.Start，
    // 与组件详情「打开来源页」同一逻辑）。可滚轮 / 方向键 / PgUp PgDn 滚动，
    // 点条目里的链接也会用浏览器打开；Esc / Enter 关闭。
    class CreditsDialog : Form
    {
        const int LOGIC_W = 660;
        const int LOGIC_H = 660;
        const int BODY_X = 24;
        const int BODY_Y = 98;
        const int BODY_W = 612;
        const int BODY_H = 464;
        const int PAD_TOP = 8;
        const string RepoBlob = "https://github.com/fdvecbtwdh/SteamLAN/blob/main/";

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        class Entry
        {
            public string Name, Author, License, Url, Usage;
            public Entry(string name, string author, string license, string url, string usage)
            {
                Name = name; Author = author; License = license; Url = url; Usage = usage;
            }
        }

        class LinkHit
        {
            public Rectangle Rect;
            public string Url;
        }

        // 与 THIRD_PARTY_NOTICES.md 保持一致（改这里时也改那边；反之亦然）
        static readonly Entry[] Entries = new Entry[]
        {
            new Entry("SteamLAN（本程序）", "SteamLAN 贡献者（fdvecbtwdh）", "GPL-3.0",
                "https://github.com/fdvecbtwdh/SteamLAN",
                "管理器、安装器、预设（presets）、文档与联机代理源码本体"),
            new Entry("gbe_fork（Goldberg Steam Emulator 活跃分叉）", "Detanup01 及 gbe_fork 贡献者", "LGPL-3.0",
                "https://github.com/Detanup01/gbe_fork",
                "steam_api64_orig.dll（Defilade 联机补丁）/ bigwalk-steam 组件；未改动其二进制"),
            new Entry("EOS-Reimagined（本仓库分叉）", "anishgoyal1108 及贡献者", "GPL-3.0",
                "https://github.com/anishgoyal1108/EOS-Reimagined",
                "bigwalk-eos 组件（EOSSDK-Win64-Shipping.dll）；分叉源码在 third_party/eos-reimagined/"),
            new Entry("Defilade_zh", "Minidoracat", "MIT",
                "https://github.com/Minidoracat/Defilade_zh",
                "Defilade 完整汉化 + 字体（优先直连上游 release，失败回退仓库 zip）"),
            new Entry("DefiladeSE", "P3LAYModding / DefiladeSE Team", "MIT",
                "https://github.com/P3LAYModding/DefiladeSE",
                "Mod 加载器 / Script Extender，全部 Defilade mod 的前置（Nexus mods/3）"),
            new Entry("Defilade Cheat & Sandbox Menu", "P3LAY / DefiladeSE Team",
                "未声明（按原样打包，作者要求可下架）",
                "https://www.nexusmods.com/defilade/mods/1",
                "作弊 / 沙盒菜单，F10（Nexus mods/1）"),
            new Entry("Low Tide — Zombie Evacuation Mode", "WEIK3",
                "未声明（按原样打包，作者要求可下架）",
                "https://www.nexusmods.com/defilade/mods/338",
                "僵尸撤离模式（Nexus mods/338）"),
            new Entry("Mayo Defense Pack — HESCO, TOW, HMG & AA Defences", "Mayo / MayoShnaise",
                "未声明（按原样打包，作者要求可下架）",
                "https://www.nexusmods.com/defilade/mods/216",
                "防御工事包（Nexus mods/216）"),
            new Entry("Urban Warfare — Mega City Generator", "Emp3rorKronk",
                "未声明（按原样打包，作者要求可下架）",
                "https://www.nexusmods.com/defilade/mods/167",
                "城市地图生成器（Nexus mods/167）"),
            new Entry("Smooth Camera Rotation", "Emp3rorKronk",
                "未声明（按原样打包，作者要求可下架）",
                "https://www.nexusmods.com/defilade/mods/119",
                "平滑相机旋转（Nexus mods/119）"),
            new Entry("Radmin VPN", "Famatech Corp.",
                "专有（仅提供官方安装包链接，不随仓库分发）",
                "https://www.radmin-vpn.com/",
                "虚拟局域网联机工具；管理器运行时从官网下载，官方原包仅作下载回退镜像"),
            new Entry(".NET Framework 4.x", "Microsoft",
                "Windows 自带（Microsoft .NET Framework 许可）",
                "https://dotnet.microsoft.com/download/dotnet-framework",
                "管理器运行环境（Windows 10 / 11 自带，无需单独安装）"),
        };

        const string NotDistributedNote =
            "不随仓库分发：Valve 的 steam_api64.dll（来自玩家自己已安装的 Steam 游戏，由安装器备份）与 Defilade 游戏本体文件（Defilade.exe、Defilade.pck 等）。" +
            "完整声明见仓库 THIRD_PARTY_NOTICES.md / LICENSE / LICENSES/LGPL-3.0.txt。";

        float _s = 1f;
        int _scroll, _contentH;
        int _hoverLink = -1;
        List<LinkHit> _links = new List<LinkHit>();
        Font _fTitle, _fHead, _fSmall, _fTiny, _fButton, _fLink, _fLinkU;
        FlatButton _btnNotice, _btnLicense, _btnLgpl, _btnClose;

        public CreditsDialog()
        {
            Text = "致谢 / 第三方许可";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = P.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Core.ExePath()); } catch { }

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _s = g.DpiX / 96f; }
            if (_s < 1f) _s = 1f;

            _fTitle = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            _fHead = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _fSmall = new Font("Microsoft YaHei UI", 8.5f);
            _fTiny = new Font("Microsoft YaHei UI", 8f);
            _fButton = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _fLink = new Font("Microsoft YaHei UI", 8.5f);
            _fLinkU = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Underline);

            _btnNotice = MakeBtn("第三方声明 THIRD_PARTY_NOTICES.md", RepoBlob + "THIRD_PARTY_NOTICES.md");
            _btnLicense = MakeBtn("LICENSE（GPL-3.0）", RepoBlob + "LICENSE");
            _btnLgpl = MakeBtn("LGPL-3.0 全文", RepoBlob + "LICENSES/LGPL-3.0.txt");
            _btnClose = MakeBtn("关闭", null);
            _btnClose.Accent = true;
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };
        }

        FlatButton MakeBtn(string caption, string url)
        {
            FlatButton b = new FlatButton();
            b.Caption = caption;
            b.Font = _fButton;
            b.Radius = 8f;
            if (url != null)
            {
                string u = url;
                b.Click += delegate(object s, EventArgs e) { OpenUrl(u); };
            }
            Controls.Add(b);
            return b;
        }

        static void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        static Color LicenseColor(string license)
        {
            string l = license ?? "";
            if (l.StartsWith("GPL", StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("LGPL", StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("MIT", StringComparison.OrdinalIgnoreCase))
                return P.Good;
            if (l.StartsWith("未声明", StringComparison.Ordinal) || l.StartsWith("专有", StringComparison.Ordinal))
                return P.Warn;
            return P.Sub;
        }

        int S(int v) { return (int)Math.Round(v * _s); }
        float SF(float v) { return v * _s; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) { float d = g.DpiX / 96f; if (d >= 1f) _s = d; } } catch { }
            ApplyLayout();
            _contentH = MeasureAll();
        }

        void ApplyLayout()
        {
            SuspendLayout();
            ClientSize = new Size(S(LOGIC_W), S(LOGIC_H));
            try
            {
                using (GraphicsPath gp = P.RoundRect(new RectangleF(0, 0, Width, Height), SF(14f)))
                    Region = new Region(gp);
            }
            catch { }
            _btnNotice.Bounds = new Rectangle(S(24), S(574), S(224), S(32));
            _btnLicense.Bounds = new Rectangle(S(256), S(574), S(150), S(32));
            _btnLgpl.Bounds = new Rectangle(S(414), S(574), S(120), S(32));
            _btnClose.Bounds = new Rectangle(S(LOGIC_W - 24 - 90), S(616), S(90), S(36));
            ResumeLayout(false);
            Invalidate();
        }

        Rectangle BodyRect()
        {
            return new Rectangle(S(BODY_X), S(BODY_Y), S(BODY_W), S(BODY_H));
        }

        int ViewH() { return S(BODY_H) - S(PAD_TOP) * 2; }
        int MaxScroll() { return Math.Max(0, _contentH - ViewH()); }

        void SetScroll(int v)
        {
            int max = MaxScroll();
            if (v < 0) v = 0;
            if (v > max) v = max;
            if (v == _scroll) return;
            _scroll = v;
            _hoverLink = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        void ScrollBy(int delta) { SetScroll(_scroll + delta); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-(e.Delta / 120) * S(64));
            base.OnMouseWheel(e);
        }

        int HitLink(Point p)
        {
            if (!BodyRect().Contains(p)) return -1;
            for (int i = 0; i < _links.Count; i++)
                if (_links[i].Rect.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitLink(e.Location);
            if (hit != _hoverLink)
            {
                _hoverLink = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (BodyRect().Contains(e.Location))
            {
                int hit = HitLink(e.Location);
                if (hit >= 0) { OpenUrl(_links[hit].Url); return; }
                return;   // 点内容区不拖动窗口
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                Close();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            int page = ViewH() - S(32);
            if (e.KeyCode == Keys.Down) { ScrollBy(S(48)); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { ScrollBy(-S(48)); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { ScrollBy(page); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { ScrollBy(-page); e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { SetScroll(0); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { SetScroll(int.MaxValue); e.Handled = true; }
            if (!e.Handled) base.OnKeyDown(e);
        }

        static int TextH(string text, Font font, int w)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size sz = TextRenderer.MeasureText(text, font, new Size(Math.Max(1, w), 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return sz.Height;
        }

        static int TextW(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size sz = TextRenderer.MeasureText(text, font, new Size(4000, 100),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return sz.Width;
        }

        void DrawOne(Graphics g, string text, Font font, Rectangle r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, font, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        // 画（g == null 时仅测量高度）一条致谢条目，返回下一条的 y（内容坐标）
        int DrawEntry(Graphics g, int idx, int y, int x, int w)
        {
            Entry e = Entries[idx];
            bool draw = g != null;
            TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left;

            int nameH = TextH(e.Name, _fHead, w);
            if (draw) DrawOne(g, e.Name, _fHead, new Rectangle(x, y, w, nameH + S(2)), P.Text, wrap);
            y += nameH + S(2);

            string author = "作者：" + e.Author;
            int authorH = TextH(author, _fSmall, w);
            if (draw) DrawOne(g, author, _fSmall, new Rectangle(x, y, w, authorH + S(2)), P.Sub, wrap);
            y += authorH + S(1);

            string lic = "许可证：" + e.License;
            int licH = TextH(lic, _fSmall, w);
            if (draw) DrawOne(g, lic, _fSmall, new Rectangle(x, y, w, licH + S(2)), LicenseColor(e.License), wrap);
            y += licH + S(1);

            string usage = "用途：" + e.Usage;
            int useH = TextH(usage, _fSmall, w);
            if (draw) DrawOne(g, usage, _fSmall, new Rectangle(x, y, w, useH + S(2)), P.Sub, wrap);
            y += useH + S(3);

            // 链接行（可点击，打开浏览器）
            int rowH = Math.Max(TextH("链接：Ag", _fSmall, w), S(16));
            if (draw)
            {
                string label = "链接：";
                DrawOne(g, label, _fSmall, new Rectangle(x, y, w, rowH), P.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                int lx = x + TextW(label, _fSmall);
                int lw = Math.Max(8, w - (lx - x));
                bool hov = _hoverLink == _links.Count;
                DrawOne(g, e.Url, hov ? _fLinkU : _fLink, new Rectangle(lx, y, lw, rowH),
                    hov ? P.AccentHover : P.Accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                LinkHit lh = new LinkHit();
                lh.Rect = new Rectangle(lx, y, Math.Min(TextW(e.Url, _fLink) + S(4), lw), rowH);
                lh.Url = e.Url;
                _links.Add(lh);
            }
            y += rowH + S(6);

            if (draw)
            {
                using (Pen pen = new Pen(P.Border, Math.Max(1f, _s)))
                    g.DrawLine(pen, x, y, x + w, y);
            }
            y += S(8);
            return y;
        }

        int DrawNote(Graphics g, int y, int x, int w)
        {
            string t = NotDistributedNote;
            int h = TextH(t, _fTiny, w);
            if (g != null)
                DrawOne(g, t, _fTiny, new Rectangle(x, y, w, h + S(2)), P.Faint,
                    TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left);
            return y + h + S(10);
        }

        int MeasureAll()
        {
            int x = S(BODY_X + 14);
            int w = S(BODY_W - 28 - 12);
            int y = 0;
            for (int i = 0; i < Entries.Length; i++)
                y = DrawEntry(null, i, y, x, w);
            y = DrawNote(null, y, x, w);
            return y + S(PAD_TOP);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush b = new SolidBrush(P.Card)) g.FillRectangle(b, 0, 0, Width, Height);
            using (GraphicsPath path = P.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), SF(14f)))
            using (Pen pen = new Pen(P.Border, Math.Max(1f, _s))) g.DrawPath(pen, path);

            DrawOne(g, "致谢 / 第三方许可", _fTitle, new Rectangle(S(24), S(14), S(612), S(28)), P.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            DrawOne(g, "SteamLAN Manager v" + Core.Version + " — 本程序（SteamLAN）以 GNU GPL-3.0 发布；以下列出引用的仓库、第三方组件与运行环境，各自保留原许可证。列表内置在 EXE 里，离线也能看。",
                _fSmall, new Rectangle(S(24), S(46), S(612), S(46)), P.Sub,
                TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left);

            Rectangle br = BodyRect();
            using (GraphicsPath fp = P.RoundRect(new RectangleF(br.X, br.Y, br.Width, br.Height), SF(10f)))
            {
                using (SolidBrush b = new SolidBrush(P.Field)) g.FillPath(b, fp);
                using (Pen pen = new Pen(P.FieldBorder, Math.Max(1f, _s))) g.DrawPath(pen, fp);
            }

            _contentH = MeasureAll();
            int max = MaxScroll();
            if (_scroll > max) _scroll = max;
            if (_scroll < 0) _scroll = 0;

            int viewH = ViewH();
            int x = S(BODY_X + 14);
            int w = S(BODY_W - 28 - 12);
            _links.Clear();

            // TextRenderer 不吃 Graphics.SetClip，先画到离屏位图再贴（同 v2.4 右栏做法）
            using (Bitmap bmp = new Bitmap(br.Width, viewH))
            using (Graphics bg = Graphics.FromImage(bmp))
            {
                bg.Clear(P.Field);
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                bg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                int y = S(PAD_TOP) - _scroll;
                for (int i = 0; i < Entries.Length; i++)
                    y = DrawEntry(bg, i, y, x - br.X, w);
                DrawNote(bg, y, x - br.X, w);
                g.DrawImageUnscaled(bmp, br.X, br.Y + S(PAD_TOP));
            }
            // 链接命中框从离屏位图坐标换算到窗体坐标
            for (int i = 0; i < _links.Count; i++)
            {
                Rectangle r = _links[i].Rect;
                r.Offset(br.X, br.Y + S(PAD_TOP));
                _links[i].Rect = r;
            }

            // 细滚动条
            int trackX = br.Right - S(9);
            int trackW = S(4);
            int trackY = br.Y + S(PAD_TOP);
            int trackH = viewH;
            using (SolidBrush tb = new SolidBrush(P.FieldBorder))
                g.FillRectangle(tb, trackX, trackY, trackW, trackH);
            if (max > 0)
            {
                int thumbH = Math.Max(S(24), (int)((long)trackH * viewH / Math.Max(1, _contentH)));
                if (thumbH > trackH) thumbH = trackH;
                int thumbY = trackY + (int)((long)(trackH - thumbH) * _scroll / max);
                using (SolidBrush sb = new SolidBrush(P.Border))
                    g.FillRectangle(sb, trackX, thumbY, trackW, thumbH);
            }

            string hint = "共 " + Entries.Length + " 项 · 滚轮 / ↑ ↓ / PgUp PgDn 滚动 · 点击链接用浏览器打开";
            DrawOne(g, hint, _fTiny, new Rectangle(S(24), S(616), S(470), S(36)), P.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
}
