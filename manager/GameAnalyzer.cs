// SteamLAN Manager v1.7 — 静态侦察器（static game reconnaissance）
// -----------------------------------------------------------------------------
// Read-only analysis of any game directory (no process start, no file writes
// except an optional Steam-store API cache under %LOCALAPPDATA%\SteamLAN):
//
//   * engine fingerprints  (Unity / Unity IL2CPP / Unreal / Godot / Java /
//     GameMaker / Source / .NET / Ren'Py / LÖVE / Native)
//   * network library fingerprints (steam_api64.dll, EOSSDK, Photon, Mirror,
//     Facepunch.Steamworks, Lidgren, ENet, RakNet, FishNet, Netcode for GameObjects…)
//   * PE import tables: which exe/dll imports which network DLL and which
//     Steam interface functions (SteamAPI_ISteamMatchmaking_* …)
//   * strings in exes/dlls: Steam interface versions (SteamMatchMaking009,
//     SteamNetworkingSockets013, ISteamMatchmaking_*, ConnectP2P,
//     ConnectByIPAddress …), EOS markers, third-party net libraries
//   * anti-cheat files/strings (EAC / BattlEye / start_protected_game.exe /
//     .sys drivers …) -> S7
//   * optional Steam store categories/genres via appdetails API (cached, 6s
//     timeout, skipped on failure)
//   * verdict S1-S7 + confidence + evidence list (docs/universal-method.md §2)
//
// CLI:  SteamLAN-Manager-v1.7.exe --analyse --dir <path> [--appid <id>] [--json]
//       SteamLAN-Manager-v1.7.exe --analyse --appid <id>   (resolves the dir from
//       the local Steam libraries; --dir wins when both are given)
// GUI:  「分析这个游戏」button in the main window -> AnalyseDialog.
// -----------------------------------------------------------------------------
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace SteamLAN
{
    class GameAnalysis
    {
        public string Dir = "";
        public string AppId = "";
        public string Engine = "";
        public List<string> Engines = new List<string>();
        public List<string> Anticheat = new List<string>();
        public List<string> Libs = new List<string>();
        public List<string> Imports = new List<string>();
        public List<string> SteamInterfaces = new List<string>();
        public List<string> Markers = new List<string>();
        public bool SteamApiPresent;
        public bool EosPresent;
        public bool NativeNoSteam;
        public List<string> StoreCategories = new List<string>();
        public List<string> StoreGenres = new List<string>();
        public string StoreName = "";
        public string StoreNote = "";
        public string Method = "S7";
        public int Confidence;
        public string Reason = "";
        public List<string> Candidates = new List<string>();
        public List<string> Evidence = new List<string>();
        public string Flags = "";
        // v1.9: paths for the unknown-game "try" flow
        public string SteamApiDir = "";   // relative dir of steam_api64.dll ("" = game root)
        public string EosDir = "";        // relative dir of EOSSDK*.dll ("" = game root)
        public string MainExe = "";       // relative path of the main game exe
        public string Recommend = "none"; // steam | eos | offline | none
        public string RecommendText = "";
        public string JsonText = null;

        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            Line(sb, "dir=" + Dir);
            Line(sb, "appid=" + (AppId.Length > 0 ? AppId : "(未知)"));
            Line(sb, "engine=" + Engine + (Engines.Count > 0 ? "  (" + string.Join(", ", Engines.ToArray()) + ")" : ""));
            Line(sb, "anticheat=" + (Anticheat.Count > 0 ? string.Join(", ", Anticheat.ToArray()) : "none"));
            Line(sb, "libs=" + (Libs.Count > 0 ? string.Join(", ", Libs.ToArray()) : "(未发现常见联网库)"));
            Line(sb, "steam_api=" + (SteamApiPresent ? "yes" : "no") + " eos=" + (EosPresent ? "yes" : "no") +
                      " nosteam=" + (NativeNoSteam ? "yes" : "no"));
            if (Imports.Count > 0)
            {
                Line(sb, "imports:");
                foreach (string s in Imports) Line(sb, "  " + s);
            }
            Line(sb, "steam_interfaces=" + (SteamInterfaces.Count > 0 ? string.Join(", ", SteamInterfaces.ToArray()) : "(none)"));
            if (Markers.Count > 0) Line(sb, "markers=" + string.Join(", ", Markers.ToArray()));
            if (StoreName.Length > 0 || StoreCategories.Count > 0 || StoreNote.Length > 0)
            {
                string st = "store:";
                if (StoreName.Length > 0) st += " name=" + StoreName + ";";
                if (StoreCategories.Count > 0) st += " categories=" + string.Join(", ", StoreCategories.ToArray()) + ";";
                if (StoreGenres.Count > 0) st += " genres=" + string.Join(", ", StoreGenres.ToArray()) + ";";
                if (StoreNote.Length > 0) st += " note=" + StoreNote;
                Line(sb, st);
            }
            if (Flags.Length > 0) Line(sb, "flags=" + Flags);
            Line(sb, "steam_api_dir=" + (SteamApiDir.Length > 0 ? SteamApiDir : "(root)"));
            Line(sb, "eos_dir=" + (EosDir.Length > 0 ? EosDir : "(root)"));
            Line(sb, "main_exe=" + (MainExe.Length > 0 ? MainExe : "(unknown)"));
            Line(sb, "recommend=" + Recommend + "  " + RecommendText);
            Line(sb, "verdict=" + Method + "  confidence=" + Confidence + "%");
            Line(sb, "reason=" + Reason);
            if (Candidates.Count > 0) Line(sb, "candidates=" + string.Join(" | ", Candidates.ToArray()));
            if (Evidence.Count > 0)
            {
                Line(sb, "evidence:");
                foreach (string s in Evidence) Line(sb, "  - " + s);
            }
            return sb.ToString();
        }

        static void Line(StringBuilder sb, string s) { sb.Append("[analyse] ").Append(s).Append("\r\n"); }

        public string ToJson()
        {
            if (JsonText != null) return JsonText;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"ok\": true,\n");
            FieldS(sb, "dir", Dir, true);
            FieldS(sb, "appid", AppId, true);
            FieldS(sb, "engine", Engine, true);
            FieldA(sb, "engines", Engines, true);
            FieldA(sb, "anticheat", Anticheat, true);
            FieldA(sb, "libs", Libs, true);
            FieldB(sb, "steam_api", SteamApiPresent, true);
            FieldB(sb, "eos", EosPresent, true);
            FieldB(sb, "nosteam", NativeNoSteam, true);
            FieldA(sb, "imports", Imports, true);
            FieldA(sb, "steam_interfaces", SteamInterfaces, true);
            FieldA(sb, "markers", Markers, true);
            FieldS(sb, "store_name", StoreName, true);
            FieldA(sb, "store_categories", StoreCategories, true);
            FieldA(sb, "store_genres", StoreGenres, true);
            FieldS(sb, "store_note", StoreNote, true);
            FieldS(sb, "method", Method, true);
            sb.Append("  \"confidence\": ").Append(Confidence.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            FieldS(sb, "reason", Reason, true);
            FieldA(sb, "candidates", Candidates, true);
            FieldS(sb, "flags", Flags, true);
            FieldS(sb, "steam_api_dir", SteamApiDir, true);
            FieldS(sb, "eos_dir", EosDir, true);
            FieldS(sb, "main_exe", MainExe, true);
            FieldS(sb, "recommend", Recommend, true);
            FieldS(sb, "recommend_text", RecommendText, true);
            FieldA(sb, "evidence", Evidence, false);
            sb.Append("}\n");
            JsonText = sb.ToString();
            return JsonText;
        }

        static void FieldS(StringBuilder sb, string k, string v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": \"").Append(JsonEscape(v)).Append("\"").Append(comma ? ",\n" : "\n");
        }

        static void FieldB(StringBuilder sb, string k, bool v, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": ").Append(v ? "true" : "false").Append(comma ? ",\n" : "\n");
        }

        static void FieldA(StringBuilder sb, string k, List<string> list, bool comma)
        {
            sb.Append("  \"").Append(k).Append("\": ").Append(StrArray(list)).Append(comma ? ",\n" : "\n");
        }

        static string StrArray(List<string> list)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(JsonEscape(list[i])).Append("\"");
            }
            sb.Append("]");
            return sb.ToString();
        }

        public static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }

    static class GameAnalyzer
    {
        class FEntry
        {
            public string Rel;     // forward-slash relative path
            public string Name;    // lower-case file name
            public long Size;
            public string Full;
        }

        class PeImport
        {
            public string Dll = "";
            public List<string> Funcs = new List<string>();
        }

        class PeInfo
        {
            public List<PeImport> Imports = new List<PeImport>();
            public List<string> Exports = new List<string>();
            public List<string> Sections = new List<string>();
            public bool HasClr;
            public string Error = "";
        }

        // file/folder names that never carry game networking fingerprints
        static readonly string[] SkipDirs = new string[] {
            "jre", "jre64", "__commonredist", "_commonredist", "commonredist", "redist",
            "directx", "vcredist", "dotnet", "support", "installers", "logs", "crashdumps",
            "cache", "shadercache", "temp", "tmp", ".git"
        };

        static readonly string[] AnticheatPatterns = new string[] {
            "easyanticheat", "easyanticheat_eos", "eac_launcher", "start_protected_game",
            "battleye", "beclient", "beservice", "bedaisy", "battleye.sys",
            "gameguard", "xigncode", "vgk.sys", "vanguard.exe", "vgtray", "faceitclient", "faceit_ac",
            "eseadriver", "pnkbstr", "punkbuster", "anticheat.dll", "anticheat.exe", "anticheat_x64",
            "anti-cheat.dll", "anti-cheat.exe", "sguard64"
        };

        static readonly string[] HelperExes = new string[] {
            "unins", "vcredist", "dxsetup", "dxwebsetup", "ue4prereq", "ueprereqsetup",
            "crashreport", "crashhandler", "crashpad", "7za", "notepad", "installer",
            "redist", "setup", "launcher_installer"
        };

        public static string DetectAppId(string dir)
        {
            try
            {
                string p = Path.Combine(dir, "steam_appid.txt");
                if (File.Exists(p))
                {
                    string first = "";
                    foreach (string l in File.ReadAllLines(p))
                    {
                        first = (l ?? "").Trim();
                        if (first.Length > 0) break;
                    }
                    string digits = "";
                    foreach (char c in first) if (c >= '0' && c <= '9') digits += c; else break;
                    if (digits.Length >= 2) return digits;
                }
            }
            catch { }
            try
            {
                List<GameItem> items = Core.ScanGames(new List<Preset>());
                string full = Path.GetFullPath(dir).TrimEnd('\\');
                foreach (GameItem it in items)
                {
                    if (string.Equals(it.Dir.TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(it.AppId))
                        return it.AppId;
                }
            }
            catch { }
            return "";
        }

        public static GameAnalysis Analyse(string dir, string appid, bool fetchStore)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                throw new Exception("游戏目录不存在：" + (dir ?? ""));
            dir = Path.GetFullPath(dir);
            List<FEntry> files = new List<FEntry>();
            HashSet<string> topDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Walk(dir, dir, files, topDirs, 120000);

            GameAnalysis a = new GameAnalysis();
            a.Dir = dir;
            a.AppId = appid ?? "";
            if (a.AppId.Length == 0) a.AppId = DetectAppId(dir);

            // ---------------------------------------------------------- engine
            DetectEngine(a, dir, files, topDirs);

            // ------------------------------------------------------- anticheat
            DetectAntiCheat(a, files);

            // -------------------------------------------------- PE imports
            List<FEntry> pes = PickPeFiles(files);
            Dictionary<string, PeInfo> peMap = new Dictionary<string, PeInfo>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> libFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (FEntry f in files)
            {
                if (f.Name.EndsWith(".dll") || f.Name.EndsWith(".exe"))
                {
                    if (!libFile.ContainsKey(f.Name)) libFile[f.Name] = f.Rel;
                }
            }
            int parsed = 0;
            foreach (FEntry f in pes)
            {
                if (parsed >= 400 && !IsRootFile(f.Rel)) continue;
                PeInfo pi = ParsePe(f.Full);
                peMap[f.Rel] = pi;
                if (pi.Error.Length == 0) parsed++;
            }

            // --------------------------------------------------- network libs
            DetectLibs(a, files, topDirs, peMap);

            // imports: who imports which interesting DLL / Steam interface functions
            HashSet<string> ifaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> markers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, PeInfo> kv in peMap)
            {
                PeInfo pi = kv.Value;
                if (pi.Error.Length > 0) continue;
                // SteamStub DRM: ".bind" section in an exe
                if (kv.Key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string sec in pi.Sections)
                    {
                        if (sec.StartsWith(".bind", StringComparison.OrdinalIgnoreCase))
                        {
                            AddFlag(a, "SteamStub DRM（.bind 节）: " + kv.Key);
                            break;
                        }
                    }
                }
                foreach (PeImport imp in pi.Imports)
                {
                    string dll = imp.Dll.ToLowerInvariant();
                    string dllShort = dll;
                    int bs = dllShort.LastIndexOfAny(new char[] { '\\', '/' });
                    if (bs >= 0) dllShort = dllShort.Substring(bs + 1);
                    bool interesting = dllShort.Contains("steam") || dllShort.Contains("eos") || dllShort.Contains("photon") ||
                                       dllShort.Contains("raknet") || dllShort.Contains("enet") || dllShort.Contains("lidgren") ||
                                       dllShort.Contains("mirror") || dllShort.Contains("facepunch") || dllShort.Contains("litenet");
                    if (dllShort == "mscoree.dll") { pi.HasClr = true; }
                    if (!interesting) continue;
                    List<string> steamFuncs = new List<string>();
                    foreach (string fn in imp.Funcs)
                    {
                        string lf = fn.ToLowerInvariant();
                        if (lf.Contains("pissteam") || lf.StartsWith("steamapi_") || lf.StartsWith("steamgameserver") ||
                            lf.StartsWith("steaminternal"))
                            steamFuncs.Add(fn);
                        if (dllShort.StartsWith("steam_api") || dllShort.Contains("steam"))
                            NoteSteamFunc(ifaces, markers, fn);
                    }
                    StringBuilder line = new StringBuilder();
                    line.Append(kv.Key).Append(" → ").Append(dllShort);
                    line.Append("（").Append(imp.Funcs.Count).Append(" 个导入函数");
                    if (steamFuncs.Count > 0 && steamFuncs.Count <= 8)
                        line.Append("：").Append(string.Join(", ", steamFuncs.ToArray()));
                    else if (steamFuncs.Count > 8)
                        line.Append("；其中 Steam 函数 ").Append(steamFuncs.Count).Append(" 个");
                    line.Append("）");
                    if (!a.Imports.Contains(line.ToString())) a.Imports.Add(line.ToString());
                }
            }

            // ------------------------------------------------- strings scan
            ScanStrings(a, pes, peMap, ifaces, markers);

            // canonical ordering of interface names
            string[] order = new string[] {
                "Matchmaking", "MatchmakingServers", "NetworkingSockets", "NetworkingMessages", "Networking (legacy)",
                "NetworkingUtils", "GameServer", "Friends", "UGC", "UserStats", "RemoteStorage", "Apps"
            };
            foreach (string k in order) if (ifaces.Contains(k)) a.SteamInterfaces.Add(k);
            foreach (string k in ifaces) if (!a.SteamInterfaces.Contains(k)) a.SteamInterfaces.Add(k);
            if (markers.Contains("ConnectP2P") || markers.Contains("CreateListenSocketP2P")) AddUnique(a.Markers, "P2P (SNS)");
            if (markers.Contains("ConnectByIPAddress") || markers.Contains("CreateListenSocketIP")) AddUnique(a.Markers, "SNS IP");
            foreach (string k in new string[] { "ConnectP2P", "CreateListenSocketP2P", "ConnectByIPAddress", "CreateListenSocketIP",
                                                "ConnectToSteamServer", "Steam Server Browser", "NoSteam" })
                if (markers.Contains(k)) AddUnique(a.Markers, k);
            if (markers.Contains("NoSteam")) a.NativeNoSteam = true;

            // -------------------------------------------------- store (optional)
            if (fetchStore && a.AppId.Length > 0) FetchStore(a, a.AppId);

            // ------------------------------------------------------ classify
            Classify(a, ifaces, markers, peMap);
            DetectPaths(a, files);
            Recommend(a);
            return a;
        }

        // ------------------------------------------------------------ walking
        static void Walk(string root, string dir, List<FEntry> files, HashSet<string> topDirs, int maxFiles)
        {
            Stack<string> stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && files.Count < maxFiles)
            {
                string cur = stack.Pop();
                string[] sub = null, fs = null;
                try { sub = Directory.GetDirectories(cur); } catch { sub = new string[0]; }
                try { fs = Directory.GetFiles(cur); } catch { fs = new string[0]; }
                foreach (string s in sub)
                {
                    string n = Path.GetFileName(s).ToLowerInvariant();
                    if (cur == root) topDirs.Add(n);
                    bool skip = false;
                    foreach (string sd in SkipDirs) if (n == sd) { skip = true; break; }
                    if (skip) continue;
                    try
                    {
                        FileAttributes fa = File.GetAttributes(s);
                        if ((fa & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch { }
                    stack.Push(s);
                }
                foreach (string f in fs)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        FEntry e = new FEntry();
                        e.Full = f;
                        string rel = f.Substring(root.Length).TrimStart('\\').Replace('\\', '/');
                        e.Rel = rel;
                        e.Name = fi.Name.ToLowerInvariant();
                        e.Size = fi.Length;
                        files.Add(e);
                    }
                    catch { }
                }
            }
        }

        static bool IsRootFile(string rel) { return rel != null && rel.IndexOf('/') < 0; }

        // ------------------------------------------------------------- engine
        static readonly string[] EngineOrder = new string[] {
            "Unity", "Unreal Engine", "Godot", "Java", "GameMaker", "Source", "Ren'Py", "LÖVE", ".NET", "Native"
        };

        static void DetectEngine(GameAnalysis a, string dir, List<FEntry> files, HashSet<string> topDirs)
        {
            Dictionary<string, string> ev = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool unity = false, il2cpp = false, unreal = false, godot = false, dotnet = false, gamemaker = false,
                 java = false, source = false, renpy = false, love = false;
            bool hasJre = false;
            foreach (string td in topDirs) if (td.StartsWith("jre")) hasJre = true;
            bool hasJar = false;
            bool hasRootExe = false;
            foreach (FEntry f in files)
            {
                string n = f.Name, rel = f.Rel.ToLowerInvariant();
                if (IsRootFile(f.Rel) && n.EndsWith(".exe") && !IsHelperExe(n)) hasRootExe = true;
                if (n == "unityplayer.dll") { unity = true; if (!ev.ContainsKey("Unity")) ev["Unity"] = "UnityPlayer.dll"; }
                if (n == "gameassembly.dll") { unity = true; il2cpp = true; if (!ev.ContainsKey("Unity")) ev["Unity"] = "GameAssembly.dll（IL2CPP）"; }
                if (n == "assembly-csharp.dll") { dotnet = true; if (!ev.ContainsKey(".NET")) ev[".NET"] = "Assembly-CSharp.dll"; }
                if (n.EndsWith("_data/globalgamemanagers") || n.EndsWith("_data/managed/assembly-csharp.dll") ||
                    rel.Contains("_data/globalgamemanagers") || rel.Contains("_data/managed/"))
                {
                    if (!unity) { unity = true; if (!ev.ContainsKey("Unity")) ev["Unity"] = rel.Substring(0, rel.IndexOf("_data/") + 5) + "（*_Data）"; }
                }
                if (n.EndsWith(".pck") && f.Size > 1024)
                {
                    godot = true; if (!ev.ContainsKey("Godot")) ev["Godot"] = f.Rel;
                }
                if (n.EndsWith("-win64-shipping.exe"))
                {
                    unreal = true; if (!ev.ContainsKey("Unreal Engine")) ev["Unreal Engine"] = f.Rel;
                }
                if (n.EndsWith(".pak") && rel.Contains("content/paks/") && f.Size > 1024 * 1024)
                {
                    unreal = true; if (!ev.ContainsKey("Unreal Engine")) ev["Unreal Engine"] = f.Rel;
                }
                if (n == "data.win") { gamemaker = true; if (!ev.ContainsKey("GameMaker")) ev["GameMaker"] = f.Rel; }
                if (n.EndsWith(".jar") && (IsRootFile(f.Rel) || f.Size > 1024 * 1024)) hasJar = true;
                if (n == "gameinfo.txt") source = true;
                if (n.EndsWith(".vpk") && f.Size > 1024 * 1024) { if (!ev.ContainsKey("Source")) ev["Source"] = f.Rel; }
                if (n.EndsWith(".rpa")) { renpy = true; if (!ev.ContainsKey("Ren'Py")) ev["Ren'Py"] = f.Rel; }
                if (n.EndsWith(".love")) { love = true; if (!ev.ContainsKey("LÖVE")) ev["LÖVE"] = f.Rel; }
            }
            if (hasJar && (hasJre || Directory.Exists(Path.Combine(dir, "jre64")) || Directory.Exists(Path.Combine(dir, "jre"))))
            {
                java = true;
                if (!ev.ContainsKey("Java")) ev["Java"] = "jre* + *.jar";
            }
            if (source && !ev.ContainsKey("Source")) ev["Source"] = "gameinfo.txt";

            // PE-derived hints filled later by ScanStrings (Godot Engine string, CLR header, UnityPlayer)
            if (unity) AddEngine(a, ev, "Unity");
            if (unreal) AddEngine(a, ev, "Unreal Engine");
            if (godot) AddEngine(a, ev, "Godot");
            if (java) AddEngine(a, ev, "Java");
            if (gamemaker) AddEngine(a, ev, "GameMaker");
            if (source) AddEngine(a, ev, "Source");
            if (renpy) AddEngine(a, ev, "Ren'Py");
            if (love) AddEngine(a, ev, "LÖVE");
            if (dotnet && !unity) AddEngine(a, ev, ".NET");
            // large root exes: stream-search engine markers (a 200 MB exe's "Godot Engine"
            // string sits in the middle, outside the head/tail string-scan windows)
            string[] markers = new string[] { "Godot Engine", "UnrealEngine", "UnityPlayer", "Ren'Py", "LÖVE" };
            foreach (FEntry f in files)
            {
                if (!f.Name.EndsWith(".exe") || !IsRootFile(f.Rel) || IsHelperExe(f.Name) || f.Size < 16 * 1024 * 1024) continue;
                List<string> found = FindAsciiTokens(f.Full, markers);
                foreach (string tok in found)
                {
                    if (tok == "Godot Engine") { godot = true; if (!ev.ContainsKey("Godot")) ev["Godot"] = f.Rel + "（\"Godot Engine\" 字符串）"; }
                    else if (tok == "UnrealEngine") { unreal = true; if (!ev.ContainsKey("Unreal Engine")) ev["Unreal Engine"] = f.Rel + "（\"UnrealEngine\" 字符串）"; }
                    else if (tok == "UnityPlayer") { unity = true; if (!ev.ContainsKey("Unity")) ev["Unity"] = f.Rel + "（\"UnityPlayer\" 字符串）"; }
                    else if (tok == "Ren'Py") { renpy = true; if (!ev.ContainsKey("Ren'Py")) ev["Ren'Py"] = f.Rel; }
                    else if (tok == "LÖVE") { love = true; if (!ev.ContainsKey("LÖVE")) ev["LÖVE"] = f.Rel; }
                }
            }
            if (godot) AddEngine(a, ev, "Godot");
            if (unreal) AddEngine(a, ev, "Unreal Engine");
            if (unity) AddEngine(a, ev, "Unity");
            if (renpy) AddEngine(a, ev, "Ren'Py");
            if (love) AddEngine(a, ev, "LÖVE");
            if (a.Engines.Count == 0 && hasRootExe) AddEngine(a, ev, "Native");

            // pick primary in preference order
            a.Engine = "Unknown";
            foreach (string e in EngineOrder)
                if (a.Engines.Contains(e)) { a.Engine = e; break; }
            if (a.Engine == "Unity" && il2cpp) a.Engine = "Unity（IL2CPP）";
            foreach (string e in a.Engines)
            {
                string val;
                if (ev.TryGetValue(e, out val)) a.Evidence.Add("引擎 " + e + "：" + val);
            }
            if (il2cpp) a.Evidence.Add("引擎 Unity IL2CPP：GameAssembly.dll");
        }

        static void AddEngine(GameAnalysis a, Dictionary<string, string> ev, string name)
        {
            if (!a.Engines.Contains(name)) a.Engines.Add(name);
            if (!ev.ContainsKey(name)) ev[name] = name;
        }

        static bool IsHelperExe(string nameLower)
        {
            foreach (string h in HelperExes) if (nameLower.Contains(h)) return true;
            return false;
        }

        // --------------------------------------------------------- anti-cheat
        static void DetectAntiCheat(GameAnalysis a, List<FEntry> files)
        {
            foreach (FEntry f in files)
            {
                string n = f.Name;
                string matched = null;
                foreach (string p in AnticheatPatterns)
                {
                    if (n.Contains(p)) { matched = p; break; }
                }
                if (matched == null) continue;
                string desc = f.Rel;
                if (!a.Anticheat.Contains(desc)) a.Anticheat.Add(desc);
            }
            foreach (string s in a.Anticheat) a.Evidence.Add("反作弊文件：" + s);
        }

        // ------------------------------------------------------------ PE files
        static List<FEntry> PickPeFiles(List<FEntry> files)
        {
            List<FEntry> pes = new List<FEntry>();
            foreach (FEntry f in files)
            {
                if (!f.Name.EndsWith(".exe") && !f.Name.EndsWith(".dll")) continue;
                long lim = f.Name.EndsWith(".exe") ? 450L * 1024 * 1024 : 80L * 1024 * 1024;
                if (f.Size <= 0 || f.Size > lim) continue;
                pes.Add(f);
            }
            // root first, then shallower, then larger steam/net dlls earlier
            pes.Sort(delegate(FEntry x, FEntry y)
            {
                int px = Priority(x.Name), py = Priority(y.Name);
                if (px != py) return px.CompareTo(py);
                int dx = Depth(x.Rel), dy = Depth(y.Rel);
                if (dx != dy) return dx.CompareTo(dy);
                return x.Size.CompareTo(y.Size) * -1;
            });
            return pes;
        }

        static int Depth(string rel)
        {
            int d = 0;
            foreach (char c in rel) if (c == '/') d++;
            return d;
        }

        static int Priority(string nameLower)
        {
            if (nameLower == "steam_api64.dll" || nameLower == "steam_api.dll") return 0;
            if (nameLower.Contains("steam") || nameLower.Contains("eos")) return 1;
            if (nameLower == "assembly-csharp.dll" || nameLower.Contains("managed")) return 2;
            if (nameLower.EndsWith(".exe")) return 3;
            return 5;
        }

        static byte[] ReadBytesSafe(string path, int maxBytes)
        {
            return ReadBytesSafeAt(path, 0, maxBytes);
        }

        static byte[] ReadBytesSafeAt(string path, long offset, int maxBytes)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (offset < 0) offset = 0;
                    if (offset > fs.Length) return null;
                    fs.Seek(offset, SeekOrigin.Begin);
                    int len = (int)Math.Min(fs.Length - offset, (long)maxBytes);
                    byte[] buf = new byte[len];
                    int off = 0;
                    while (off < len)
                    {
                        int r = fs.Read(buf, off, len - off);
                        if (r <= 0) break;
                        off += r;
                    }
                    if (off == len) return buf;
                    byte[] trim = new byte[off];
                    Array.Copy(buf, trim, off);
                    return trim;
                }
            }
            catch { return null; }
        }

        static ushort U16(byte[] d, int o) { return (ushort)(d[o] | (d[o + 1] << 8)); }
        static uint U32(byte[] d, int o) { return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)); }
        static ulong U64(byte[] d, int o) { return (ulong)U32(d, o) | ((ulong)U32(d, o + 4) << 32); }

        static PeInfo ParsePe(string path)
        {
            PeInfo pi = new PeInfo();
            try
            {
                byte[] head = ReadBytesSafe(path, 0x1000);
                if (head == null || head.Length < 0x40 || head[0] != 'M' || head[1] != 'Z') { pi.Error = "not PE"; return pi; }
                long fsize = new FileInfo(path).Length;
                if (fsize > 80L * 1024 * 1024) { pi.Error = "too big"; return pi; }
                byte[] d = ReadBytesSafe(path, (int)fsize);
                if (d == null) { pi.Error = "read"; return pi; }
                int pe = (int)U32(d, 0x3c);
                if (pe <= 0 || pe + 24 > d.Length || d[pe] != 'P' || d[pe + 1] != 'E' || d[pe + 2] != 0 || d[pe + 3] != 0)
                { pi.Error = "bad PE"; return pi; }
                int nsec = U16(d, pe + 6);
                int optSize = U16(d, pe + 20);
                int opt = pe + 24;
                if (opt + optSize > d.Length || optSize < 2) { pi.Error = "bad opt"; return pi; }
                int magic = U16(d, opt);
                bool pe64 = magic == 0x20b;
                if (magic != 0x20b && magic != 0x10b) { pi.Error = "unknown magic"; return pi; }
                int dd = opt + (pe64 ? 112 : 96);
                int nDirs = (int)U32(d, opt + (pe64 ? 108 : 92));
                int secOff = opt + optSize;
                List<int[]> secs = new List<int[]>(); // va, vsize, rawPtr, rawSize
                for (int i = 0; i < nsec; i++)
                {
                    int so = secOff + i * 40;
                    if (so + 40 > d.Length) break;
                    string sn = Encoding.ASCII.GetString(d, so, 8).TrimEnd('\0');
                    pi.Sections.Add(sn);
                    int vs = (int)U32(d, so + 8), va = (int)U32(d, so + 12), rs = (int)U32(d, so + 16), rp = (int)U32(d, so + 20);
                    secs.Add(new int[] { va, vs, rp, rs });
                }
                // CLI header in data directory #14 (COM descriptor) -> .NET assembly
                if (nDirs > 14 && dd + 14 * 8 + 8 <= d.Length)
                {
                    uint clrRva = U32(d, dd + 14 * 8), clrSize = U32(d, dd + 14 * 8 + 4);
                    if (clrRva != 0 && clrSize != 0) pi.HasClr = true;
                }
                // export table (used to recognise Steam API emulator/proxy DLLs by their
                // huge SteamAPI_* export list, e.g. Goldberg's version.dll / Juij_Steam.dll)
                if (nDirs >= 1 && dd + 8 <= d.Length)
                {
                    uint expRva = U32(d, dd), expSize = U32(d, dd + 4);
                    if (expRva != 0 && expSize != 0)
                    {
                        int eo = RvaToOff(expRva, secs);
                        if (eo >= 0 && eo + 40 <= d.Length)
                        {
                            uint nNames = U32(d, eo + 24), aNames = U32(d, eo + 32);
                            int no = RvaToOff(aNames, secs);
                            if (no >= 0 && nNames < 20000)
                            {
                                for (int i = 0; i < (int)nNames && no + i * 4 + 4 <= d.Length; i++)
                                {
                                    uint nr = U32(d, no + i * 4);
                                    int np = RvaToOff(nr, secs);
                                    if (np >= 0 && np < d.Length) pi.Exports.Add(ReadCStr(d, np, 200));
                                }
                            }
                        }
                    }
                }
                if (nDirs <= 1) return pi;
                uint impRva = U32(d, dd + 8), impSize = U32(d, dd + 12);
                if (impRva == 0 || impSize == 0) return pi;
                int o = RvaToOff(impRva, secs);
                if (o < 0) return pi;
                int guard = 0;
                while (o + 20 <= d.Length && guard++ < 4096)
                {
                    uint oft = U32(d, o), tds = U32(d, o + 4), fc = U32(d, o + 8), nameRva = U32(d, o + 12), ft = U32(d, o + 16);
                    if (nameRva == 0) break;
                    int no = RvaToOff(nameRva, secs);
                    PeImport imp = new PeImport();
                    imp.Dll = no >= 0 ? ReadCStr(d, no, 260) : "";
                    int to = RvaToOff(oft != 0 ? oft : ft, secs);
                    if (to >= 0)
                    {
                        int step = pe64 ? 8 : 4;
                        int fg = 0;
                        while (to + step <= d.Length && fg++ < 20000)
                        {
                            ulong v = pe64 ? U64(d, to) : (ulong)U32(d, to);
                            if (v == 0) break;
                            bool ord = pe64 ? ((v & 0x8000000000000000UL) != 0) : ((v & 0x80000000UL) != 0);
                            if (ord)
                            {
                                imp.Funcs.Add("#" + (v & 0xffff).ToString());
                            }
                            else
                            {
                                int hn = RvaToOff((uint)v, secs);
                                if (hn >= 0 && hn + 2 < d.Length)
                                {
                                    string fn = ReadCStr(d, hn + 2, 512);
                                    imp.Funcs.Add(fn);
                                }
                            }
                            to += step;
                        }
                    }
                    if (imp.Dll.Length > 0) pi.Imports.Add(imp);
                    o += 20;
                }
            }
            catch (Exception ex) { pi.Error = ex.Message; }
            return pi;
        }

        static int RvaToOff(uint rva, List<int[]> secs)
        {
            if (rva == 0) return -1;
            foreach (int[] s in secs)
            {
                int va = s[0], vs = s[1], rp = s[2], rs = s[3];
                int span = Math.Max(vs, rs);
                if ((long)rva >= va && (long)rva < (long)va + span)
                {
                    int off = rp + (int)rva - va;
                    return off >= 0 ? off : -1;
                }
            }
            return (int)rva; // headers / unmapped
        }

        static string ReadCStr(byte[] d, int off, int max)
        {
            if (off < 0 || off >= d.Length) return "";
            int end = off;
            int lim = Math.Min(d.Length, off + max);
            while (end < lim && d[end] != 0) end++;
            return Encoding.ASCII.GetString(d, off, end - off);
        }

        // ------------------------------------------------------- network libs
        static void DetectLibs(GameAnalysis a, List<FEntry> files, HashSet<string> topDirs, Dictionary<string, PeInfo> peMap)
        {
            HashSet<string> libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FEntry f in files)
            {
                string n = f.Name;
                if (n == "steam_api64.dll" || n == "steam_api.dll")
                {
                    libs.Add("Steam");
                    a.SteamApiPresent = true;
                    a.Evidence.Add("Steam 库：" + f.Rel);
                    continue;
                }
                bool isBinary = n.EndsWith(".dll") || n.EndsWith(".exe");
                if (!isBinary) continue;
                if (n.StartsWith("eossdk"))
                {
                    libs.Add("EOS");
                    a.EosPresent = true;
                    a.Evidence.Add("EOS 库：" + f.Rel);
                }
                if (n.Contains("photon")) { libs.Add("Photon"); a.Evidence.Add("第三方网络库 Photon：" + f.Rel); }
                if (n.Contains("facepunch.steamworks")) { libs.Add("Facepunch.Steamworks"); a.Evidence.Add("Facepunch.Steamworks：" + f.Rel); }
                if (n.Contains("lidgren")) { libs.Add("Lidgren"); a.Evidence.Add("Lidgren：" + f.Rel); }
                if (n.Contains("raknet"))
                {
                    libs.Add("RakNet");
                    if (!n.Contains("znet")) a.Evidence.Add("RakNet：" + f.Rel);
                    else a.Evidence.Add("RakNet / ZNet 模块：" + f.Rel);
                }
                if (n == "enet.dll" || (n.StartsWith("enet") && n.EndsWith(".dll"))) { libs.Add("ENet"); a.Evidence.Add("ENet：" + f.Rel); }
                if (n.Contains("litenetlib")) { libs.Add("LiteNetLib"); a.Evidence.Add("LiteNetLib：" + f.Rel); }
                if (n.StartsWith("fishnet") && n.EndsWith(".dll")) { libs.Add("FishNet"); a.Evidence.Add("FishNet：" + f.Rel); }
                if (n.Contains("unity.netcode")) { libs.Add("Netcode for GameObjects"); a.Evidence.Add("Unity Netcode for GameObjects：" + f.Rel); }
                if (n == "mirror.dll" || (n.StartsWith("mirror.") && n.EndsWith(".dll"))) { libs.Add("Mirror"); a.Evidence.Add("Mirror：" + f.Rel); }
                if (n.Contains("nosteam")) { a.NativeNoSteam = true; libs.Add("NoSteam"); a.Evidence.Add("原生无 Steam 模块：" + f.Rel); }
            }
            // EOS imported by some PE even if the dll name is odd / bundled elsewhere
            foreach (KeyValuePair<string, PeInfo> kv in peMap)
            {
                foreach (PeImport imp in kv.Value.Imports)
                {
                    string dll = imp.Dll.ToLowerInvariant();
                    if (dll.Contains("eossdk")) { a.EosPresent = true; libs.Add("EOS"); }
                }
            }
            // EOS SDK embedded in an exe name ending -Win64-Shipping without separate dll? strings scan handles EOS_ markers.
            a.Libs = new List<string>(libs);
            a.Libs.Sort(StringComparer.OrdinalIgnoreCase);
        }

        static void NoteSteamFunc(HashSet<string> ifaces, HashSet<string> markers, string fn)
        {
            if (string.IsNullOrEmpty(fn)) return;
            string f = fn;
            if (f.Contains("ISteamMatchmakingServers")) ifaces.Add("MatchmakingServers");
            else if (f.Contains("ISteamMatchmaking_") || f.Contains("ISteamMatchmaking_") || f.EndsWith("ISteamMatchmaking")) ifaces.Add("Matchmaking");
            if (f.Contains("ISteamNetworkingSockets"))
            {
                ifaces.Add("NetworkingSockets");
                if (f.Contains("ConnectP2P")) markers.Add("ConnectP2P");
                if (f.Contains("CreateListenSocketP2P")) markers.Add("CreateListenSocketP2P");
                if (f.Contains("ConnectByIPAddress")) markers.Add("ConnectByIPAddress");
                if (f.Contains("CreateListenSocketIP")) markers.Add("CreateListenSocketIP");
            }
            if (f.Contains("ISteamNetworkingMessages")) ifaces.Add("NetworkingMessages");
            if (f.Contains("ISteamNetworkingUtils")) ifaces.Add("NetworkingUtils");
            if (f.Contains("ISteamNetworking_") || f.Contains("ISteamNetworking0")) ifaces.Add("Networking (legacy)");
            if (f.Contains("ISteamGameServer")) ifaces.Add("GameServer");
            if (f.Contains("ISteamFriends")) ifaces.Add("Friends");
            if (f.Contains("ISteamUGC")) ifaces.Add("UGC");
            if (f.Contains("ISteamUserStats")) ifaces.Add("UserStats");
            if (f.Contains("ISteamRemoteStorage")) ifaces.Add("RemoteStorage");
            if (f.Contains("ISteamApps")) ifaces.Add("Apps");
        }

        // ------------------------------------------------------ strings scan
        class Kw
        {
            public string Cat; public string Token; public string Label;
            public Kw(string cat, string token, string label) { Cat = cat; Token = token; Label = label; }
        }

        static readonly Kw[] Keywords = new Kw[] {
            // engine / DRM
            new Kw("engine", "Godot Engine", "Godot"),
            new Kw("engine", "UnityPlayer", "Unity"),
            new Kw("engine", "UnrealEngine", "Unreal Engine"),
            new Kw("drm", "SteamStub", "SteamStub"),
            // Steam interfaces (C++ interface version names + flat API names)
            new Kw("iface", "ISteamMatchmaking_", "Matchmaking"),
            new Kw("iface", "SteamMatchMaking0", "Matchmaking"),
            new Kw("iface", "SteamAPI_ISteamMatchmaking_", "Matchmaking"),
            new Kw("iface", "ISteamMatchmakingServers", "MatchmakingServers"),
            new Kw("iface", "SteamMatchMakingServers", "MatchmakingServers"),
            new Kw("iface", "SteamAPI_ISteamMatchmakingServers_", "MatchmakingServers"),
            new Kw("iface", "ISteamNetworkingSockets", "NetworkingSockets"),
            new Kw("iface", "SteamNetworkingSockets0", "NetworkingSockets"),
            new Kw("iface", "SteamAPI_ISteamNetworkingSockets_", "NetworkingSockets"),
            new Kw("iface", "ISteamNetworkingMessages", "NetworkingMessages"),
            new Kw("iface", "SteamNetworkingMessages0", "NetworkingMessages"),
            new Kw("iface", "SteamNetworking0", "Networking (legacy)"),
            new Kw("iface", "ISteamNetworking_", "Networking (legacy)"),
            new Kw("iface", "SteamAPI_ISteamNetworking_", "Networking (legacy)"),
            new Kw("iface", "SteamNetworkingUtils", "NetworkingUtils"),
            new Kw("iface", "ISteamGameServer", "GameServer"),
            new Kw("iface", "SteamInternal_GameServer_Init", "GameServer"),
            new Kw("iface", "ISteamFriends", "Friends"),
            new Kw("iface", "SteamFriends0", "Friends"),
            new Kw("iface", "ISteamUGC", "UGC"),
            new Kw("iface", "STEAMUGC_INTERFACE", "UGC"),
            new Kw("iface", "ISteamUserStats", "UserStats"),
            new Kw("iface", "STEAMUSERSTATS_INTERFACE", "UserStats"),
            new Kw("iface", "ISteamRemoteStorage", "RemoteStorage"),
            new Kw("iface", "STEAMREMOTESTORAGE_INTERFACE", "RemoteStorage"),
            new Kw("iface", "ISteamApps", "Apps"),
            new Kw("iface", "STEAMAPPS_INTERFACE", "Apps"),
            // SNS / P2P / IP markers
            new Kw("marker", "ConnectP2P", "ConnectP2P"),
            new Kw("marker", "CreateListenSocketP2P", "CreateListenSocketP2P"),
            new Kw("marker", "ConnectByIPAddress", "ConnectByIPAddress"),
            new Kw("marker", "CreateListenSocketIP", "CreateListenSocketIP"),
            new Kw("marker", "ConnectToSteamServer", "ConnectToSteamServer"),
            new Kw("marker", "ZNetServerBrowser", "Steam Server Browser"),
            new Kw("marker", "SteamServerQuery", "Steam Server Browser"),
            new Kw("marker", "-nosteam", "NoSteam"),
            // EOS
            new Kw("eos", "EOS_Lobby", "EOS Lobby"),
            new Kw("eos", "EOS_Sessions", "EOS Sessions"),
            new Kw("eos", "EOS_P2P", "EOS P2P"),
            new Kw("eos", "EOS_Connect", "EOS Connect"),
            new Kw("eos", "EOS_Platform_Create", "EOS Platform"),
            new Kw("eos", "EOS_AntiCheat", "EOS AntiCheat"),
            // third-party libs
            new Kw("lib", "PhotonNetwork", "Photon"),
            new Kw("lib", "Photon.Realtime", "Photon"),
            new Kw("lib", "PhotonServerSettings", "Photon"),
            new Kw("lib", "Mirror.NetworkManager", "Mirror"),
            new Kw("lib", "Mirror.Discovery", "Mirror"),
            new Kw("lib", "FishNet.Managing", "FishNet"),
            new Kw("lib", "Unity.Netcode", "Netcode for GameObjects"),
            new Kw("lib", "Facepunch.Steamworks", "Facepunch.Steamworks"),
            new Kw("lib", "Lidgren.Network", "Lidgren"),
            new Kw("lib", "RakPeerInterface", "RakNet"),
            new Kw("lib", "enet_host_create", "ENet"),
            new Kw("lib", "ENetHost", "ENet"),
            new Kw("lib", "LiteNetLib", "LiteNetLib"),
            new Kw("lib", "kcp2k", "KCP"),
            new Kw("lib", "Telepathy", "Telepathy"),
            // anti-cheat strings
            new Kw("ac", "EasyAntiCheat", "EasyAntiCheat"),
            new Kw("ac", "BattlEye", "BattlEye"),
            new Kw("ac", "BEDaisy", "BattlEye"),
            new Kw("ac", "BEService", "BattlEye")
        };

        static void ScanStrings(GameAnalysis a, List<FEntry> pes, Dictionary<string, PeInfo> peMap, HashSet<string> ifaces, HashSet<string> markers)
        {
            Dictionary<string, string> hits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // rough fingerprint of the game's steam_api64.dll itself (task: does the
            // DLL's own export/string table mention Matchmaking / NetworkingSockets /
            // Networking?).  Informational only — not counted as game usage.
            foreach (FEntry sf in pes)
            {
                if (sf.Name != "steam_api64.dll" && sf.Name != "steam_api.dll") continue;
                string st = ExtractText(sf.Full, 8 * 1024 * 1024);
                if (st == null) continue;
                List<string> found = new List<string>();
                foreach (string tok in new string[] { "Matchmaking", "NetworkingSockets", "Networking", "GameServer" })
                    if (st.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(tok);
                a.Evidence.Add(sf.Rel + " 自身字符串/导出含：" + (found.Count > 0 ? string.Join("、", found.ToArray()) : "无 Matchmaking/Networking") + "（Valve 官方导出表均有，仅作存在性参考）");
                break;
            }
            // files that ARE a Steam API implementation / emulator/proxy rather than game
            // code: their export/string tables list every Steam interface (Matchmaking,
            // ConnectP2P …), which says nothing about what the game actually uses.
            HashSet<string> skipFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] proxyNames = new string[] {
                "version.dll", "winmm.dll", "dinput8.dll", "dsound.dll", "winhttp.dll",
                "dbghelp.dll", "iphlpapi.dll", "opengl32.dll", "d3d9.dll", "xinput1_3.dll",
                "juij_steam.dll", "steam_api64.dll", "steam_api.dll", "steamclient.dll",
                "goldberg.dll", "onlinefix64.dll", "cream_api.ini"
            };
            foreach (KeyValuePair<string, PeInfo> kv in peMap)
            {
                PeInfo pi = kv.Value;
                int n = 0;
                foreach (string e in pi.Exports)
                    if (e.StartsWith("SteamAPI_") || e.StartsWith("SteamInternal_")) n++;
                if (n >= 20) skipFiles.Add(kv.Key);
            }
            long budget = 450L * 1024 * 1024; // total bytes read for string scanning
            int scanned = 0;
            foreach (FEntry f in pes)
            {
                if (f.Name == "steam_api64.dll" || f.Name == "steam_api.dll") continue;
                if (skipFiles.Contains(f.Rel)) continue;
                bool proxyName = false;
                foreach (string pn in proxyNames) if (f.Name == pn) { proxyName = true; break; }
                if (proxyName) continue;
                if (f.Name.Contains("steam_api") || f.Name.Contains("steamclient") || f.Name.Contains("goldberg") ||
                    f.Name.Contains("onlinefix") || f.Name.Contains("cream_api") || f.Name.Contains("juij") ||
                    f.Name.Contains("facepunch.steamworks") || f.Name.Contains("steamworks.net") ||
                    f.Name.StartsWith("com.rlabrecque")) continue;
                if (budget <= 0) break;
                if (scanned >= 300 && !IsRootFile(f.Rel)) continue;
                if (f.Size <= 0) continue;
                bool managed = f.Name.StartsWith("assembly-csharp") || f.Rel.ToLowerInvariant().Contains("/managed/");
                if (f.Size > 12L * 1024 * 1024 && !IsRootFile(f.Rel) && !managed && !f.Name.EndsWith(".exe")) continue;
                long scanLen = Math.Min(f.Size, budget);
                if (scanLen > 450L * 1024 * 1024) scanLen = 450L * 1024 * 1024;
                bool skipFile = false;
                long pos = 0;
                while (pos < scanLen && !skipFile)
                {
                    int want = (int)Math.Min(16L * 1024 * 1024 + 64, scanLen - pos);
                    byte[] buf = ReadBytesSafeAt(f.Full, pos, want);
                    if (buf == null || buf.Length == 0) break;
                    string text = ExtractTextFromBytes(buf);
                    foreach (Kw kw in Keywords)
                    {
                        if (kw.Cat == "iface" && kw.Label.Length == 0) continue;
                        // Unity managed assemblies (Steamworks.NET NativeMethods etc.) declare the
                        // whole Steam flat API table even if the game never calls matchmaking:
                        // don't take interface/marker/anti-cheat strings from them as usage.
                        if (managed && (kw.Cat == "iface" || kw.Cat == "marker" || kw.Cat == "ac")) continue;
                        if (kw.Cat == "ac" && !(f.Name.EndsWith(".exe") || f.Name.Contains("battleye") ||
                                                f.Name.Contains("easyanticheat") || f.Name.Contains("eac") ||
                                                f.Name.Contains("xigncode") || f.Name.Contains("gameguard"))) continue;
                        if (kw.Token.Length < 6) continue;
                        if (text.IndexOf(kw.Token, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string key = kw.Cat + "|" + kw.Label;
                        if (!hits.ContainsKey(key)) hits[key] = f.Rel;
                    }
                    if (text.IndexOf("mscoree.dll", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        f.Rel.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !hits.ContainsKey("engine|.NET"))
                        hits["engine|.NET"] = f.Rel;
                    if (pos + 16L * 1024 * 1024 >= scanLen) break;
                    pos += 16L * 1024 * 1024 - 64; // 64-byte overlap
                }
                budget -= Math.Min(f.Size, scanLen);
                if (!skipFile) scanned++;
            }
            foreach (KeyValuePair<string, string> kv in hits)
            {
                string[] p = kv.Key.Split('|');
                string cat = p[0], label = p[1];
                if (cat == "iface") ifaces.Add(label);
                else if (cat == "marker") markers.Add(label);
                else if (cat == "eos")
                {
                    a.EosPresent = true;
                    a.Evidence.Add("EOS 字符串：" + label + " ← " + kv.Value);
                }
                else if (cat == "lib")
                {
                    if (!a.Libs.Contains(label)) a.Libs.Add(label);
                    a.Evidence.Add("网络库字符串：" + label + " ← " + kv.Value);
                }
                else if (cat == "engine")
                {
                    if (label == "Godot" && !a.Engines.Contains("Godot"))
                    {
                        a.Engines.Add("Godot");
                        if (a.Engine == "Unknown" || a.Engine == "Native") a.Engine = "Godot";
                        a.Evidence.Add("引擎 Godot：\"Godot Engine\" 字符串 ← " + kv.Value);
                    }
                    else if (label == "Unreal Engine" && !a.Engines.Contains("Unreal Engine"))
                    {
                        a.Engines.Add("Unreal Engine");
                        if (a.Engine == "Unknown" || a.Engine == "Native") a.Engine = "Unreal Engine";
                        a.Evidence.Add("引擎 Unreal Engine：字符串 ← " + kv.Value);
                    }
                    else if (label == ".NET" && !a.Engines.Contains(".NET") && a.Engine == "Unknown")
                    {
                        a.Engines.Add(".NET");
                        a.Engine = ".NET";
                        a.Evidence.Add("引擎 .NET：mscoree.dll ← " + kv.Value);
                    }
                }
                else if (cat == "drm")
                {
                    AddFlag(a, "SteamStub DRM：" + kv.Value);
                }
                else if (cat == "ac")
                {
                    string desc = label + "（字符串 " + kv.Value + "）";
                    if (!a.Anticheat.Contains(desc)) a.Anticheat.Add(desc);
                    a.Evidence.Add("反作弊字符串：" + label + " ← " + kv.Value);
                }
            }
            // string-detected libs also imply the flag
            if (a.Libs.Contains("NoSteam")) a.NativeNoSteam = true;
        }

        static void AddFlag(GameAnalysis a, string flag)
        {
            if (a.Flags.Length == 0) a.Flags = flag;
            else if (!a.Flags.Contains(flag)) a.Flags += "; " + flag;
            if (!a.Evidence.Contains("DRM：" + flag)) a.Evidence.Add("DRM：" + flag);
        }

        static void AddUnique(List<string> list, string s)
        {
            if (!list.Contains(s)) list.Add(s);
        }

        // Stream-search a (large) file for a handful of ASCII markers.
        static List<string> FindAsciiTokens(string path, string[] tokens)
        {
            List<string> found = new List<string>();
            try
            {
                byte[][] pats = new byte[tokens.Length][];
                bool[] hit = new bool[tokens.Length];
                int remaining = tokens.Length;
                for (int k = 0; k < tokens.Length; k++) pats[k] = Encoding.ASCII.GetBytes(tokens[k]);
                const int chunk = 4 * 1024 * 1024;
                const int overlap = 64;
                byte[] buf = new byte[chunk + overlap];
                int carry = 0;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (remaining > 0)
                    {
                        int r = fs.Read(buf, carry, chunk);
                        if (r <= 0) break;
                        int len = carry + r;
                        for (int k = 0; k < tokens.Length; k++)
                        {
                            if (hit[k]) continue;
                            byte[] p = pats[k];
                            byte first = p[0];
                            int lim = len - p.Length;
                            for (int i = 0; i <= lim; i++)
                            {
                                if (buf[i] != first) continue;
                                int j = 1;
                                while (j < p.Length && buf[i + j] == p[j]) j++;
                                if (j == p.Length) { hit[k] = true; found.Add(tokens[k]); remaining--; break; }
                            }
                        }
                        if (len < overlap) break;
                        Array.Copy(buf, len - overlap, buf, 0, overlap);
                        carry = overlap;
                    }
                }
            }
            catch { }
            return found;
        }

        // Extract ASCII (>=4) and UTF-16LE (>=4) runs from a file into one string.
        static string ExtractText(string path, int maxBytes)
        {
            return ExtractText(path, 0, maxBytes);
        }

        static string ExtractText(string path, long start, int maxBytes)
        {
            byte[] d = ReadBytesSafeAt(path, start, maxBytes);
            if (d == null) return null;
            return ExtractTextFromBytes(d);
        }

        static string ExtractTextFromBytes(byte[] d)
        {
            StringBuilder sb = new StringBuilder(Math.Min(d.Length, 1 << 20));
            int i = 0, n = d.Length;
            while (i < n)
            {
                byte b = d[i];
                if (b >= 0x20 && b <= 0x7e)
                {
                    int s = i;
                    while (i < n && d[i] >= 0x20 && d[i] <= 0x7e) i++;
                    if (i - s >= 4) sb.Append(Encoding.ASCII.GetString(d, s, i - s)).Append('\n');
                }
                else if (b >= 0x20 && b <= 0x7e && i + 1 < n && d[i + 1] == 0)
                {
                    i++;
                }
                else
                {
                    // UTF-16LE run: printable, 0
                    if (i + 1 < n && d[i + 1] == 0 && b >= 0x20 && b <= 0x7e)
                    {
                        int s = i;
                        while (i + 1 < n && d[i + 1] == 0 && d[i] >= 0x20 && d[i] <= 0x7e) i += 2;
                        int len = (i - s) / 2;
                        if (len >= 4) sb.Append(Encoding.Unicode.GetString(d, s, len * 2)).Append('\n');
                    }
                    else i++;
                }
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------- store
        public static string StoreCacheDir()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamLAN"), "store_cache");
        }

        static void FetchStore(GameAnalysis a, string appid)
        {
            try
            {
                string cacheDir = StoreCacheDir();
                string cacheFile = Path.Combine(cacheDir, appid + ".json");
                string json = null;
                if (File.Exists(cacheFile))
                {
                    try
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(cacheFile);
                        if ((DateTime.UtcNow - wt).TotalDays < 7)
                        {
                            json = File.ReadAllText(cacheFile, Encoding.UTF8);
                            a.StoreNote = "cache";
                        }
                    }
                    catch { json = null; }
                }
                if (json == null)
                {
                    string url = "https://store.steampowered.com/api/appdetails?appids=" + Uri.EscapeDataString(appid) + "&l=english&cc=us";
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Timeout = 6000;
                    req.ReadWriteTimeout = 6000;
                    req.UserAgent = "SteamLAN-Manager/" + Core.Version;
                    try { PresetClient.ApplyProxy(req); } catch { }
                    try
                    {
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                            json = sr.ReadToEnd();
                        try { Directory.CreateDirectory(cacheDir); File.WriteAllText(cacheFile, json, new UTF8Encoding(false)); } catch { }
                        a.StoreNote = "fetched";
                    }
                    catch (Exception ex)
                    {
                        a.StoreNote = "Steam 商店 API 不可用（" + ShortErr(ex.Message, 60) + "），已跳过";
                        return;
                    }
                }
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) { a.StoreNote = "store JSON 解析失败"; return; }
                Dictionary<string, object> entry = null;
                foreach (KeyValuePair<string, object> kv in root) { entry = kv.Value as Dictionary<string, object>; break; }
                if (entry == null) { a.StoreNote += "（无数据）"; return; }
                object okv;
                if (entry.TryGetValue("success", out okv) && okv != null && okv.ToString().ToLowerInvariant() != "true")
                {
                    a.StoreNote += "（appdetails success=false）";
                    return;
                }
                Dictionary<string, object> data = JsonHelp.DictAt(entry, "data");
                if (data == null) { a.StoreNote += "（无 data）"; return; }
                a.StoreName = JsonHelp.Str(data, "name") ?? "";
                foreach (object o in JsonHelp.ListAt(data, "categories"))
                {
                    Dictionary<string, object> c = o as Dictionary<string, object>;
                    if (c == null) continue;
                    string desc = JsonHelp.Str(c, "description");
                    if (!string.IsNullOrEmpty(desc)) a.StoreCategories.Add(desc);
                }
                foreach (object o in JsonHelp.ListAt(data, "genres"))
                {
                    Dictionary<string, object> c = o as Dictionary<string, object>;
                    if (c == null) continue;
                    string desc = JsonHelp.Str(c, "description");
                    if (!string.IsNullOrEmpty(desc)) a.StoreGenres.Add(desc);
                }
            }
            catch (Exception ex)
            {
                a.StoreNote = "Steam 商店 API 跳过：" + ShortErr(ex.Message, 60);
            }
        }

        static string ShortErr(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            if (s.Length > max) s = s.Substring(0, max - 1) + "…";
            return s;
        }

        // ------------------------------------------------------------ paths (v1.9)
        static string DirOfRel(string rel)
        {
            int k = (rel ?? "").LastIndexOf('/');
            return k > 0 ? rel.Substring(0, k) : "";
        }

        static void DetectPaths(GameAnalysis a, List<FEntry> files)
        {
            // directory of the game's Steam DLL (where the base component goes)
            string api = null, eos = null;
            foreach (FEntry f in files)
            {
                if (api == null && (f.Name == "steam_api64.dll" || f.Name == "steam_api.dll")) api = f.Rel;
                if (eos == null && f.Name.StartsWith("eossdk") && f.Name.EndsWith(".dll")) eos = f.Rel;
            }
            if (api != null) a.SteamApiDir = DirOfRel(api);
            if (eos != null) a.EosDir = DirOfRel(eos);
            // main exe: prefer a root-level non-helper exe, then *-Win64-Shipping.exe,
            // then the largest exe that is not a crash/helper executable.
            FEntry best = null; int bestScore = -1;
            foreach (FEntry f in files)
            {
                if (!f.Name.EndsWith(".exe")) continue;
                if (IsHelperExe(f.Name)) continue;
                if (f.Name.StartsWith("unitycrashhandler") || f.Name.StartsWith("crashreport")) continue;
                int score = 1;
                if (IsRootFile(f.Rel)) score += 50;
                if (f.Name.EndsWith("-win64-shipping.exe")) score += 40;
                if (f.Name.Contains("crash") || f.Name.Contains("setup") || f.Name.Contains("report")) score -= 60;
                if (score > bestScore || (score == bestScore && best != null && f.Size > best.Size)) { best = f; bestScore = score; }
            }
            if (best != null) a.MainExe = best.Rel;
        }

        // ------------------------------------------------------ recommendation (v1.9)
        static void Recommend(GameAnalysis a)
        {
            string m = a.Method ?? "S7";
            if (m == "S1" || m == "S2" || m == "S3")
            {
                a.Recommend = "steam";
                a.RecommendText = "推荐：通用基座 steam-base（离线身份 + gbe_fork 局域网大厅/P2P）。备选：仅离线。";
            }
            else if (m == "S4")
            {
                a.Recommend = "eos";
                a.RecommendText = "推荐：EOS 基座（EOS-Reimagined 分叉，EOSSDK-Win64-Shipping.dll 替换）；可另加 Steam 离线基座。";
            }
            else if (m == "S6")
            {
                a.Recommend = "offline";
                a.RecommendText = "推荐：仅离线（通用基座做离线 Steam 身份）；游戏原生 LAN/IP 直连可直接用，不需要网络补丁。";
            }
            else if (m == "S5")
            {
                a.Recommend = "none";
                a.RecommendText = "不建议：检测到第三方/厂商中继（S5）或服务器依赖，不在局域网改造范围。";
            }
            else
            {
                a.Recommend = "none";
                a.RecommendText = "不建议：判为 S7（反作弊 / 单机无多人 / 无联机证据）。";
            }
        }

        // ---------------------------------------------------------- classify
        static void Classify(GameAnalysis a, HashSet<string> ifaces, HashSet<string> markers, Dictionary<string, PeInfo> peMap)
        {
            bool steam = a.SteamApiPresent;
            bool eos = a.EosPresent;
            bool eosNet = a.Evidence.Contains("EOS 字符串：EOS Lobby") || ContainsToken(a.Markers, "EOS Lobby") ||
                          HasEvidenceSub(a, "EOS_Lobby") || HasEvidenceSub(a, "EOS_Sessions") || HasEvidenceSub(a, "EOS_P2P") ||
                          HasEvidenceSub(a, "EOS P2P") || HasEvidenceSub(a, "EOS Lobby") || HasEvidenceSub(a, "EOS Sessions");
            bool mm = ifaces.Contains("Matchmaking");
            bool mmServers = ifaces.Contains("MatchmakingServers");
            bool sns = ifaces.Contains("NetworkingSockets");
            bool snsIp = markers.Contains("ConnectByIPAddress") || markers.Contains("CreateListenSocketIP");
            bool snsP2P = markers.Contains("ConnectP2P") || markers.Contains("CreateListenSocketP2P");
            bool legNet = ifaces.Contains("Networking (legacy)") || ifaces.Contains("NetworkingMessages");
            bool gameServer = ifaces.Contains("GameServer");
            bool photon = a.Libs.Contains("Photon");
            bool gameNet = HasAnyLib(a, new string[] { "RakNet", "ENet", "Lidgren", "Mirror", "Facepunch.Steamworks",
                                                       "FishNet", "Netcode for GameObjects", "LiteNetLib", "KCP", "Telepathy" });
            bool storeLoaded = a.StoreCategories.Count > 0 || a.StoreGenres.Count > 0;
            string cats = string.Join(" | ", a.StoreCategories.ToArray()).ToLowerInvariant();
            bool lanCat = cats.Contains("lan");
            bool onlineMulti = cats.Contains("multi-player") || cats.Contains("online co-op") || cats.Contains("online pvp") ||
                               cats.Contains("mmo") || cats.Contains("cross-platform multiplayer");
            bool coop = cats.Contains("co-op");
            bool singleOnly = cats.Length > 0 && !onlineMulti && !coop && cats.Contains("single-player");
            bool noSteamNative = a.NativeNoSteam;

            a.Candidates.Clear();
            if (a.Anticheat.Count > 0)
            {
                Verdict(a, "S7", 92, "检测到反作弊组件（" + string.Join("、", FirstN(a.Anticheat, 3).ToArray()) + "）→ 不改动");
                return;
            }
            if (eos && (eosNet || !steam || a.Evidence.Exists(delegate(string s) { return s.Contains("EOS"); })))
            {
                // EOS SDK present in the game dir (DLL or imports) -> EOS-Reimagined path
                if (a.SteamApiPresent)
                    a.Candidates.Add("S1（若 Steam 侧也有大厅/P2P）");
                Verdict(a, "S4", eosNet ? 82 : 62,
                    "游戏带 EOSSDK（" + (eosNet ? "有 EOS Lobby/Sessions/P2P 标记" : "未找到 EOS 联机标记，但 EOSSDK 在位") + "）→ 基座 B（EOS-Reimagined）");
                return;
            }
            if (photon)
            {
                Verdict(a, "S5", 84, "使用 Photon 第三方中继/云服务 → 一般放弃（除非游戏另有 IP 直连模式）");
                return;
            }
            if (steam)
            {
                bool p2p = snsP2P;
                bool ip = snsIp;
                if (sns && p2p)
                {
                    Verdict(a, "S1", 86, "Steam 大厅 + ISteamNetworkingSockets P2P → 基座 A（gbe_fork 局域网大厅/P2P）");
                    if (snsIp) AddCand(a, "S2（也调用 ConnectByIPAddress）", 50);
                    return;
                }
                if (sns && ip)
                {
                    Verdict(a, "S2", 80, "Steam 大厅 + ISteamNetworkingSockets IP 直连 → 基座 A（大厅走 gbe_fork，数据面本来就是 IP）");
                    return;
                }
                if ((mm || mmServers) && gameNet)
                {
                    // lobby / server list on Steam, transport is game-owned (S3)
                    if (noSteamNative || lanCat)
                    {
                        AddCand(a, "S3（Steam 服务器列表 + 自有传输，可用大厅 shim）", 72);
                        Verdict(a, "S6", 72,
                            "原生 IP 直连/无 Steam 模式（" + (noSteamNative ? "-nosteam / NoSteam 模块" : "商店 LAN 标签") +
                            "）+ 游戏自有传输库 → 只需离线身份（基座 A 的离线部分）；Steam 服务器列表属 S3 备选");
                    }
                    else
                    {
                        Verdict(a, "S3", 74, "Steam 大厅/服务器列表只用来发现，数据面是游戏自有传输库（" + JoinLibs(a) +
                              "）→ 需要大厅 shim（S3）；若游戏有原生 IP 直连可退到 S6");
                        if (a.Libs.Contains("RakNet") || a.Libs.Contains("ENet") || a.Libs.Contains("Lidgren"))
                            AddCand(a, "S6（若支持直接输 IP）", 45);
                    }
                    return;
                }
                if ((mm || mmServers || sns || legNet) && !gameNet)
                {
                    if (sns || legNet)
                    {
                        Verdict(a, "S1", 66, "Steam 大厅 + Steam 网络接口（未找到显式 P2P/IP 标记）→ 基座 A（gbe_fork）");
                    }
                    else
                    {
                        Verdict(a, "S3", 62, "有 Steam 多人接口（Matchmaking / 服务器列表）但未发现数据面传输库 → 可能大厅只做发现（S3）");
                        if (noSteamNative) AddCand(a, "S6（-nosteam 原生直连）", 55);
                    }
                    return;
                }
                if (gameNet)
                {
                    Verdict(a, "S6", 64, "Steam 仅作初始化/所有权，联机用游戏自有传输库（" + JoinLibs(a) + "）→ 原生联机/IP 直连，只需离线身份");
                    return;
                }
                // Steam present, no networking interfaces / libs found
                if (singleOnly)
                {
                    Verdict(a, "S7", 60, "Steam 只用于所有权/初始化；商店仅单人，未发现联网证据 → 单机（无需联机补丁）");
                    return;
                }
                if (onlineMulti || coop)
                {
                    Verdict(a, "S3", 42, "商店有多人/合作标签，但未发现 Steam 联机接口或常见传输库（可能引擎内置/动态加载）→ 需动态侦察确认");
                    return;
                }
                Verdict(a, "S7", 42, "只发现 steam_api64.dll（所有权/初始化），未发现 Steam 联机接口、网络库或多人标签 → 疑似单机，需动态确认");
                return;
            }
            if (gameNet)
            {
                Verdict(a, "S6", 60, "未发现 Steam/EOS/Photon，自带网络库（" + JoinLibs(a) + "）→ 原生联机/IP 直连（无需联机补丁）");
                if (onlineMulti) AddCand(a, "S5（若为厂商服务器/中继）", 35);
                return;
            }
            if (onlineMulti && !lanCat)
            {
                Verdict(a, "S5", 45, "有多人在线标签但未发现常见联机库 → 可能服务器权威/厂商中继（S5）");
                return;
            }
            Verdict(a, "S7", 52, "未发现联网库或多人证据 → 疑似单机 / 服务器权威在线（S7）");
        }

        static List<string> FirstN(List<string> l, int n)
        {
            List<string> r = new List<string>();
            for (int i = 0; i < l.Count && i < n; i++) r.Add(l[i]);
            return r;
        }

        static bool HasAnyLib(GameAnalysis a, string[] names)
        {
            foreach (string n in names) if (a.Libs.Contains(n)) return true;
            return false;
        }

        static string JoinLibs(GameAnalysis a)
        {
            List<string> g = new List<string>();
            foreach (string n in new string[] { "RakNet", "ENet", "Lidgren", "Mirror", "Facepunch.Steamworks", "FishNet",
                                                "Netcode for GameObjects", "LiteNetLib", "KCP", "Telepathy" })
                if (a.Libs.Contains(n)) g.Add(n);
            return g.Count > 0 ? string.Join("、", g.ToArray()) : "?";
        }

        static bool ContainsToken(List<string> l, string s) { return l.Contains(s); }

        static bool HasEvidenceSub(GameAnalysis a, string sub)
        {
            foreach (string s in a.Evidence) if (s.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static void AddCand(GameAnalysis a, string desc, int conf)
        {
            a.Candidates.Add(desc + " " + conf + "%");
        }

        static void Verdict(GameAnalysis a, string method, int conf, string reason)
        {
            a.Method = method;
            a.Confidence = conf;
            a.Reason = reason;
            if (a.Candidates.Count == 0 || !a.Candidates[0].StartsWith(method + " "))
                a.Candidates.Insert(0, method + " " + conf + "%");
            List<string> ev = new List<string>();
            if (a.SteamInterfaces.Count > 0) ev.Add("Steam 接口：" + string.Join(", ", a.SteamInterfaces.ToArray()));
            if (a.Markers.Count > 0) ev.Add("标记：" + string.Join(", ", a.Markers.ToArray()));
            if (a.Libs.Count > 0) ev.Add("网络库：" + string.Join(", ", a.Libs.ToArray()));
            if (a.StoreCategories.Count > 0) ev.Add("商店类别：" + string.Join(", ", a.StoreCategories.ToArray()));
            if (a.StoreGenres.Count > 0) ev.Add("商店类型：" + string.Join(", ", a.StoreGenres.ToArray()));
            // put classification-relevant evidence at the front
            foreach (string s in a.Evidence) if (!ev.Contains(s)) ev.Add(s);
            a.Evidence = ev;
        }
    }
}
