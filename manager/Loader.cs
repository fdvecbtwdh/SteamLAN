// SteamLAN Manager v1.10 — 压缩加载壳（self-extracting stub）
// -----------------------------------------------------------------------------
// The published exe is this tiny WinForms loader with the icon + manifest +
// a raw-deflate compressed payload (the real manager: ManagerGui.cs +
// GameAnalyzer.cs + TryFlow.cs, compiled as inner.exe without icon/manifest).
//
//   stub (icon + app.manifest + payload.bin)
//     -> DeflateStream (raw deflate) -> Assembly.Load(byte[])
//     -> invoke inner EntryPoint(string[] args) -> return its int exit code
//
// Why this is safe for the rest of the manager:
//   * Core.ExePath() uses Process.GetCurrentProcess().MainModule.FileName,
//     which is the stub path (not Assembly.Location), so self-update replaces
//     the stub and icons still come from the exe on disk.
//   * Window / Explorer icons are extracted from the stub file, which carries
//     the original app.manifest + 7-size steamlan.ico.
//   * args and the [STAThread] apartment are forwarded to the inner Main.
//
// Built by manager/build_manager.py (two-stage csc + zlib raw deflate).
// -----------------------------------------------------------------------------
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

static class Loader
{
    [STAThread]
    static int Main(string[] args)
    {
        using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.bin"))
        {
            if (res == null)
            {
                try { Console.Error.WriteLine("[loader] payload.bin resource missing"); } catch { }
                return 1;
            }
            using (DeflateStream ds = new DeflateStream(res, CompressionMode.Decompress))
            using (MemoryStream ms = new MemoryStream())
            {
                ds.CopyTo(ms);
                Assembly asm = Assembly.Load(ms.ToArray());
                MethodInfo ep = asm.EntryPoint;
                if (ep == null)
                {
                    try { Console.Error.WriteLine("[loader] entry point missing"); } catch { }
                    return 1;
                }
                object[] a = (ep.GetParameters().Length == 0) ? null : new object[] { args };
                object r = ep.Invoke(null, a);
                return (r is int) ? (int)r : 0;
            }
        }
    }
}
