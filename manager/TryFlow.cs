// SteamLAN Manager v1.9 — "unknown game" try flow helpers
// -----------------------------------------------------------------------------
// Shared by the GUI (AnalyseDialog / ManualTryDialog) and the CLI (`--try`):
//   * generic base components (steam-base-v1.zip / eos-base-v1.zip) as
//     transient presets that reuse the normal manifest install/uninstall path
//     (backup/restore, ${APPID}/${DLC} templates, target_dir prefix);
//   * method resolution from the static analyzer verdict (S1-S7);
//   * launching the game exe; saving / loading local preset drafts under
//     %APPDATA%\SteamLAN\presets\<id>.json.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SteamLAN
{
    static class TryFlow
    {
        // Generic base components hosted on GitHub Release `components-v1`.
        // Keep in sync with `manager/build_components.py` (base / eosbase) and
        // presets/_template.json.
        public const string SteamBaseUrl = "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/steam-base-v1.zip";
        public const long SteamBaseSize = 3734627;
        public const string SteamBaseSha = "372218c7a1f91cd8f5c33d5248d9a180e7e703910eff59de09383df4eb626656";
        public const string EosBaseUrl = "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/eos-base-v1.zip";
        public const long EosBaseSize = 704220;
        public const string EosBaseSha = "5d48c1117e6b4aaeba542328509a67ea60353b46f6ef9f83d05620eb10f14dc3";

        public static string DraftsDir()
        {
            string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(app)) app = Path.GetTempPath();
            return Path.Combine(Path.Combine(app, "SteamLAN"), "presets");
        }

        public static string SanitizeId(string name)
        {
            string s = (name ?? "").Trim().ToLowerInvariant();
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (c == ' ' || c == '-' || c == '_' || c == '.') sb.Append('-');
                else if (c > 127) sb.Append(c);
            }
            string r = sb.ToString().Trim('-');
            while (r.Contains("--")) r = r.Replace("--", "-");
            if (r.Length > 40) r = r.Substring(0, 40).Trim('-');
            if (r.Length == 0) r = "game";
            return r;
        }

        static string JoinRel(string dir, string rel)
        {
            string d = (dir ?? "").Replace('\\', '/').Trim('/');
            string r = (rel ?? "").Replace('\\', '/').Trim('/');
            if (d.Length == 0) return r;
            if (r.Length == 0) return d;
            return d + "/" + r;
        }

        // "recommended" | "steam"/"s1"/"s2"/"s3"/"lan" | "eos"/"s4" | "offline"/"s6" | "none"
        // -> steam | eos | offline | none
        public static string ResolveMethod(GameAnalysis res, string requested)
        {
            string req = (requested ?? "").Trim().ToLowerInvariant();
            if (req.Length == 0 || req == "recommended" || req == "auto")
                return res != null ? (res.Recommend ?? "none") : "none";
            if (req == "steam" || req == "s1" || req == "s2" || req == "s3" || req == "lan") return "steam";
            if (req == "eos" || req == "s4") return "eos";
            if (req == "offline" || req == "s6" || req == "offline-only") return "offline";
            if (req == "none") return "none";
            return "";
        }

        public static string MethodLabel(string key)
        {
            if (key == "steam") return "通用基座 steam-base（离线身份 + gbe 局域网）";
            if (key == "eos") return "EOS 基座（EOS-Reimagined）";
            if (key == "offline") return "仅离线（steam-base 离线身份）";
            if (key == "none") return "不建议尝试（S5/S7）";
            return key ?? "";
        }

        // Build a transient preset for an unknown game so the normal
        // Core.InstallComponents / UninstallComponents path can be reused.
        // targetOverride: optional relative target_dir (manual dialog / --target-dir).
        public static Preset BuildPreset(GameAnalysis res, string gameDir, string name, string methodKey, string targetOverride, string appIdOverride)
        {
            if (res == null) throw new Exception("缺少分析结果");
            if (string.IsNullOrEmpty(res.MainExe)) throw new Exception("找不到游戏主 exe（无法用组件安装机制安装）");
            string dirName = string.IsNullOrEmpty(name) ? Path.GetFileName(gameDir.TrimEnd('\\', '/')) : name;
            Preset p = new Preset();
            p.Id = SanitizeId(dirName);
            p.Name = dirName;
            p.AppId = (appIdOverride ?? "").Trim();
            if (p.AppId.Length == 0) p.AppId = res.AppId ?? "";
            p.Status = "supported";
            p.GameExe = res.MainExe;
            p.GameFiles = new List<string>();
            p.Version = "";
            p.Summary = "";
            p.Dlc = new List<string>();

            string overrideDir = (targetOverride ?? "").Replace('\\', '/').Trim('/');
            ComponentDef c = new ComponentDef();
            c.Version = "1";
            c.Author = "SteamLAN";
            c.Page = "https://github.com/fdvecbtwdh/SteamLAN";
            if (methodKey == "eos")
            {
                string tdir = overrideDir.Length > 0 ? overrideDir : (res.EosDir ?? "");
                c.Id = "eos";
                c.Name = "EOS 局域网联机基座（EOS-Reimagined 分叉）";
                c.Description = "把 EOSSDK-Win64-Shipping.dll 换成 EOS-Reimagined 局域网 P2P；自动备份原版 DLL。";
                c.Url = EosBaseUrl;
                c.Size = EosBaseSize;
                c.Sha256 = EosBaseSha;
                c.TargetDir = tdir;
                c.InstalledIf = new List<string> { JoinRel(tdir, "eosr-version.txt") };
            }
            else
            {
                string tdir = overrideDir.Length > 0 ? overrideDir : (res.SteamApiDir ?? "");
                c.Id = "lan";
                c.Name = "Steam 离线身份" + (methodKey == "offline" ? "基座（仅离线）" : " + 局域网基座（SteamLAN）");
                c.Description = (methodKey == "offline"
                    ? "gbe_fork 离线身份（steam_settings appid 自动填写）；原生 LAN/IP 直连可直接用。"
                    : "gbe_fork 离线身份 + 局域网大厅/P2P 基座（appid 自动填写）；自动备份原版 DLL。");
                c.Url = SteamBaseUrl;
                c.Size = SteamBaseSize;
                c.Sha256 = SteamBaseSha;
                c.TargetDir = tdir;
                c.InstalledIf = new List<string> { JoinRel(tdir, "steam_api64_orig.dll"), JoinRel(tdir, "steam_settings/steam_appid.txt") };
            }
            p.Components.Add(c);
            return p;
        }

        // For `--try --method manual --component-zip <zip>`: wrap a user-provided
        // component zip (must contain manifest.json) as a transient preset.
        public static Preset BuildPresetFromZip(GameAnalysis res, string gameDir, string name, string zipPath, string appIdOverride)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) throw new Exception("组件 zip 不存在：" + (zipPath ?? ""));
            string manifestId = "";
            try
            {
                using (System.IO.Compression.ZipArchive za = System.IO.Compression.ZipFile.OpenRead(zipPath))
                {
                    foreach (System.IO.Compression.ZipArchiveEntry e in za.Entries)
                    {
                        if (!string.Equals(e.FullName, "manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                        using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8))
                        {
                            Dictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(sr.ReadToEnd()) as Dictionary<string, object>;
                            manifestId = JsonHelp.Str(d, "id") ?? "";
                        }
                        break;
                    }
                }
            }
            catch (Exception ex) { throw new Exception("读取组件 zip 失败：" + ex.Message); }
            if (manifestId.Length == 0) throw new Exception("组件 zip 缺少 manifest.json 或 id");
            Preset p = BuildPreset(res, gameDir, name, "steam", "", appIdOverride);
            ComponentDef c = new ComponentDef();
            c.Id = manifestId;
            c.Name = Path.GetFileName(zipPath);
            c.Description = "手动选择的组件包";
            c.Version = "";
            c.Url = Path.GetFullPath(zipPath);
            c.Size = 0;
            c.Sha256 = "";
            c.TargetDir = "";
            c.InstalledIf = new List<string>();
            p.Components.Clear();
            p.Components.Add(c);
            return p;
        }

        // Install one of the generic methods. report gets progress messages.
        public static void Install(GameAnalysis res, string gameDir, string name, string methodKey, string targetOverride,
                                   string appIdOverride, string nick, Action<int, string> report)
        {
            Preset p = BuildPreset(res, gameDir, name, methodKey, targetOverride, appIdOverride);
            List<ComponentDef> comps = new List<ComponentDef>();
            comps.AddRange(p.Components);
            Core.InstallComponents(gameDir, p, comps, string.IsNullOrEmpty(nick) ? Core.DefaultNick() : nick, report);
        }

        public static void InstallZip(GameAnalysis res, string gameDir, string name, string zipPath, string appIdOverride, string nick, Action<int, string> report)
        {
            Preset p = BuildPresetFromZip(res, gameDir, name, zipPath, appIdOverride);
            List<ComponentDef> comps = new List<ComponentDef>();
            comps.AddRange(p.Components);
            Core.InstallComponents(gameDir, p, comps, string.IsNullOrEmpty(nick) ? Core.DefaultNick() : nick, report);
        }

        public static List<string> InstalledIds(string gameDir)
        {
            return Core.SavedCompIds(gameDir);
        }

        public static void UninstallAll(string gameDir, Action<int, string> report)
        {
            List<string> ids = Core.SavedCompIds(gameDir);
            if (ids.Count == 0) throw new Exception("目录里没有已安装的 SteamLAN 组件：" + gameDir);
            Core.UninstallComponents(gameDir, ids, report);
        }

        public static bool LaunchGame(string gameDir, string exeRel)
        {
            if (string.IsNullOrEmpty(exeRel)) return false;
            string full = Path.Combine(gameDir, exeRel.Replace('/', '\\'));
            if (!File.Exists(full)) return false;
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = full;
            psi.WorkingDirectory = Path.GetDirectoryName(full);
            psi.UseShellExecute = true;
            Process.Start(psi);
            return true;
        }

        // Save a local preset draft under %APPDATA%\SteamLAN\presets\<id>.json
        public static string SaveDraft(GameAnalysis res, string gameDir, string name)
        {
            if (res == null) throw new Exception("缺少分析结果");
            string dirName = string.IsNullOrEmpty(name) ? Path.GetFileName(gameDir.TrimEnd('\\', '/')) : name;
            string id = SanitizeId(dirName);
            Preset p = BuildPreset(res, gameDir, dirName, res.Recommend == "eos" ? "eos" : (res.Recommend == "offline" ? "offline" : "steam"), "", "");
            ComponentDef c = p.Components[0];
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": 1,\n");
            sb.Append("  \"id\": \"").Append(GameAnalysis.JsonEscape(id)).Append("\",\n");
            sb.Append("  \"name\": \"").Append(GameAnalysis.JsonEscape(dirName)).Append("\",\n");
            sb.Append("  \"appid\": \"").Append(GameAnalysis.JsonEscape(p.AppId)).Append("\",\n");
            sb.Append("  \"status\": \"supported\",\n");
            sb.Append("  \"game_exe\": \"").Append(GameAnalysis.JsonEscape(p.GameExe)).Append("\",\n");
            sb.Append("  \"game_files\": [],\n");
            sb.Append("  \"version\": \"\",\n");
            sb.Append("  \"summary\": \"").Append(GameAnalysis.JsonEscape("由管理器「未知游戏」流程生成的草稿：" + res.Method + "（" + res.Confidence + "%）· " + res.Engine + "。")).Append("\",\n");
            sb.Append("  \"match\": {\n");
            List<string> mf = new List<string>();
            if (!string.IsNullOrEmpty(p.GameExe)) mf.Add(p.GameExe);
            if (res.SteamApiPresent) mf.Add(JoinRel(res.SteamApiDir, "steam_api64.dll"));
            if (res.EosPresent) mf.Add(JoinRel(res.EosDir, "EOSSDK-Win64-Shipping.dll"));
            sb.Append("    \"files\": ").Append(StrArr(mf)).Append(",\n");
            List<string> mi = new List<string>();
            if (res.SteamApiPresent) mi.Add("steam_api64.dll");
            if (res.EosPresent) mi.Add("EOSSDK-Win64-Shipping.dll");
            sb.Append("    \"imports\": ").Append(StrArr(mi)).Append(",\n");
            sb.Append("    \"tags\": ").Append(StrArr(Take(res.StoreCategories, 6))).Append("\n");
            sb.Append("  },\n");
            sb.Append("  \"method\": \"").Append(GameAnalysis.JsonEscape(res.Method)).Append("\",\n");
            sb.Append("  \"engine\": \"").Append(GameAnalysis.JsonEscape(res.Engine)).Append("\",\n");
            sb.Append("  \"tested_version\": \"").Append(GameAnalysis.JsonEscape("")).Append("\",\n");
            sb.Append("  \"verified\": \"\",\n");
            sb.Append("  \"notes\": \"").Append(GameAnalysis.JsonEscape("管理器 v1.9「未知游戏」流程自动草稿（" + DateTime.Now.ToString("yyyy-MM-dd") + "）：" + res.RecommendText + "；本地草稿，测试通过后可把本文件移到仓库 presets/ 并登记 presets/index.json。")).Append("\",\n");
            sb.Append("  \"components\": [\n    {\n");
            sb.Append("      \"id\": \"").Append(GameAnalysis.JsonEscape(c.Id)).Append("\",\n");
            sb.Append("      \"name\": \"").Append(GameAnalysis.JsonEscape(c.Name)).Append("\",\n");
            sb.Append("      \"description\": \"").Append(GameAnalysis.JsonEscape(c.Description)).Append("\",\n");
            sb.Append("      \"version\": \"1\",\n");
            sb.Append("      \"url\": \"").Append(GameAnalysis.JsonEscape(c.Url)).Append("\",\n");
            sb.Append("      \"size\": ").Append(c.Size).Append(",\n");
            sb.Append("      \"sha256\": \"").Append(GameAnalysis.JsonEscape(c.Sha256)).Append("\",\n");
            if (!string.IsNullOrEmpty(c.TargetDir))
                sb.Append("      \"target_dir\": \"").Append(GameAnalysis.JsonEscape(c.TargetDir)).Append("\",\n");
            sb.Append("      \"installed_if\": ").Append(StrArr(c.InstalledIf)).Append("\n");
            sb.Append("    }\n  ]\n}\n");
            string dir = DraftsDir();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, id + ".json");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        static List<string> Take(List<string> l, int n)
        {
            List<string> r = new List<string>();
            for (int i = 0; i < l.Count && i < n; i++) r.Add(l[i]);
            return r;
        }

        static string StrArr(List<string> l)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[");
            for (int i = 0; i < l.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(GameAnalysis.JsonEscape(l[i])).Append("\"");
            }
            sb.Append("]");
            return sb.ToString();
        }

        // Local preset drafts (v1.9): loaded in addition to the remote presets.
        public static List<Preset> LoadDrafts()
        {
            List<Preset> r = new List<Preset>();
            try
            {
                string dir = DraftsDir();
                if (!Directory.Exists(dir)) return r;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                foreach (string f in Directory.GetFiles(dir, "*.json"))
                {
                    try
                    {
                        Dictionary<string, object> d = ser.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                        if (d == null) continue;
                        Preset p = PresetClient.ParsePresetPublic(d);
                        if (string.IsNullOrEmpty(p.Id)) p.Id = Path.GetFileNameWithoutExtension(f);
                        r.Add(p);
                    }
                    catch { }
                }
            }
            catch { }
            return r;
        }

        public static void MergeDrafts(List<Preset> list)
        {
            if (list == null) return;
            foreach (Preset d in LoadDrafts())
            {
                bool replaced = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i].Id, d.Id, StringComparison.OrdinalIgnoreCase)) { list[i] = d; replaced = true; break; }
                }
                if (!replaced)
                {
                    // supported drafts go after remote supported presets
                    int idx = list.Count;
                    for (int i = 0; i < list.Count; i++) if (!list[i].IsSupported) { idx = i; break; }
                    list.Insert(idx, d);
                }
            }
        }
    }
}
