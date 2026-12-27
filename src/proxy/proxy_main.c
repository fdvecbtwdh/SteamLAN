/*
 * SteamLAN trace proxy  (M0)
 * ------------------------------------------------------------------
 * Drop-in replacement for steam_api64.dll.  Every export is a MASM
 * thunk (gen/proxy_asm.asm) that calls trace_log(idx) and then jumps
 * through g_ptrs[idx].  By default g_ptrs[idx] is the function of the
 * original valve dll (expected as "steam_api64_orig.dll" next to us,
 * or path given by STEAMLAN_ORIG).
 *
 * Env:
 *   STEAMLAN_TRACE_MODE     "off" | "all" (default "all")
 *   STEAMLAN_TRACE_PER_FUNC max logged calls per export (default 200)
 *   STEAMLAN_TRACE_FILE     default %TEMP%\steamlan_trace_<pid>.log
 *   STEAMLAN_TRACE_SKIP     comma separated substrings of export names to skip
 *   STEAMLAN_ORIG           full path of the original steam_api64 dll
 */
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include "gen/proxy_names.h"

extern void* g_ptrs[];
extern void** g_get_ptrs(void);

static CRITICAL_SECTION g_cs;
static HANDLE g_log = INVALID_HANDLE_VALUE;
static int g_on = 0;
static int g_per_func = 200;
static DWORD g_pid = 0;
static HMODULE g_orig = NULL;
static unsigned char g_flag[PROXY_EXPORT_COUNT];
static LONG g_count[PROXY_EXPORT_COUNT];

static void write_raw(const char* s, int len)
{
    DWORD w = 0;
    if (g_log != INVALID_HANDLE_VALUE && len > 0) WriteFile(g_log, s, (DWORD)len, &w, NULL);
}

static void log_line(const char* text)
{
    char buf[512];
    int len;
    EnterCriticalSection(&g_cs);
    len = _snprintf(buf, sizeof(buf) - 2, "%lu\t%lu\t%s\r\n",
                    (unsigned long)GetTickCount(), (unsigned long)GetCurrentThreadId(), text);
    if (len > 0) write_raw(buf, len);
    LeaveCriticalSection(&g_cs);
}

void note(const char* fmt, ...)
{
    char t[400];
    va_list ap;
    va_start(ap, fmt);
    _vsnprintf(t, sizeof(t) - 1, fmt, ap);
    t[sizeof(t) - 1] = 0;
    va_end(ap);
    log_line(t);
}

/* called from every generated asm thunk */
void __cdecl trace_log(int idx)
{
    char buf[128];
    int len;
    if (!g_on || idx < 0 || idx >= PROXY_EXPORT_COUNT || !g_flag[idx]) return;
    if (g_count[idx] >= g_per_func) return;
    g_count[idx]++;
    len = _snprintf(buf, sizeof(buf), "call\t%d\t%s", idx, k_names[idx]);
    if (len > 0) log_line(buf);
}

/* used when an export is absent from the original dll */
static uintptr_t __cdecl missing_fn(void)
{
    return 0;
}

static void wide_from_utf8(const char* s, wchar_t* out, int cap)
{
    if (!MultiByteToWideChar(CP_UTF8, 0, s, -1, out, cap)) out[0] = 0;
}

static void init_trace(void)
{
    const char* mode = getenv("STEAMLAN_TRACE_MODE");
    const char* per = getenv("STEAMLAN_TRACE_PER_FUNC");
    const char* file = getenv("STEAMLAN_TRACE_FILE");
    const char* skip = getenv("STEAMLAN_TRACE_SKIP");
    char path[MAX_PATH * 3];
    wchar_t wpath[MAX_PATH * 3];

    if (per) g_per_func = atoi(per);
    if (g_per_func <= 0) g_per_func = 200;

    if (!mode || _stricmp(mode, "off") != 0) {
        memset(g_flag, 1, sizeof(g_flag));
        g_on = 1;
    }
    if (skip && *skip) {
        char copy[512];
        char* tok;
        strncpy(copy, skip, sizeof(copy) - 1);
        copy[sizeof(copy) - 1] = 0;
        for (tok = strtok(copy, ","); tok; tok = strtok(NULL, ",")) {
            int i;
            for (i = 0; i < PROXY_EXPORT_COUNT; i++)
                if (strstr(k_names[i], tok)) g_flag[i] = 0;
        }
    }
    if (!file || !*file) {
        char tmp[MAX_PATH];
        if (!GetEnvironmentVariableA("TEMP", tmp, sizeof(tmp))) strcpy(tmp, ".");
        _snprintf(path, sizeof(path) - 1, "%s\\steamlan_trace_%lu.log", tmp, (unsigned long)GetCurrentProcessId());
        path[sizeof(path) - 1] = 0;
        file = path;
    }
    wide_from_utf8(file, wpath, MAX_PATH * 3);
    g_log = CreateFileW(wpath, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL,
                        OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (g_log != INVALID_HANDLE_VALUE) SetFilePointer(g_log, 0, NULL, FILE_END);
}

/* ---- a couple of M0 intercepts (log + change behaviour) ---- */
typedef unsigned char (*restart_fn)(unsigned int);
static restart_fn g_restart_orig = NULL;

static unsigned char __cdecl hook_restart(unsigned int appid)
{
    unsigned char r = g_restart_orig ? g_restart_orig(appid) : 0;
    note("hook\tSteamAPI_RestartAppIfNecessary(%u) -> orig %u, forced 0", appid, (unsigned)r);
    return 0; /* never let Steam relaunch us outside this folder */
}

static void init_orig(HMODULE self)
{
    wchar_t me[MAX_PATH], dir[MAX_PATH], cand[MAX_PATH * 2];
    const char* env;
    int i, got = 0;
    void** ptrs = g_get_ptrs();

    GetModuleFileNameW(self, me, MAX_PATH);
    wcscpy(dir, me);
    {
        wchar_t* s = wcsrchr(dir, L'\\');
        if (s) s[1] = 0;
    }
    _snwprintf(cand, MAX_PATH * 2 - 1, L"%ssteam_api64_orig.dll", dir);
    cand[MAX_PATH * 2 - 1] = 0;
    g_orig = LoadLibraryW(cand);
    if (!g_orig && (env = getenv("STEAMLAN_ORIG")) != NULL && *env) {
        wchar_t w[MAX_PATH * 2];
        wide_from_utf8(env, w, MAX_PATH * 2);
        g_orig = LoadLibraryW(w);
    }
    for (i = 0; i < PROXY_EXPORT_COUNT; i++) {
        FARPROC p = g_orig ? GetProcAddress(g_orig, k_names[i]) : NULL;
        if (p) { ptrs[i] = (void*)p; got++; }
        else ptrs[i] = (void*)&missing_fn;
    }
    g_restart_orig = (restart_fn)ptrs[IDX_SteamAPI_RestartAppIfNecessary];
    ptrs[IDX_SteamAPI_RestartAppIfNecessary] = (void*)&hook_restart;
    {
        extern void install_hooks(void** ptrs);
        /* Debug-only instrumentation (crash VEH + single-step tracer + call_func
         * probe that int3-patches Defilade.exe). Off by default; enable with
         * STEAMLAN_DEBUG=1 when investigating a crash. */
        {
            const char* dbg = getenv("STEAMLAN_DEBUG");
            if (dbg && *dbg) {
                extern void install_crashlog(void);
                extern void install_probe(void);
                install_crashlog();
                install_probe();
            }
        }
        install_hooks(ptrs);
    }
    note("=== steamlan proxy init pid=%lu orig_loaded=%d resolved=%d/%d",
         (unsigned long)GetCurrentProcessId(), g_orig ? 1 : 0, got, PROXY_EXPORT_COUNT);
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        (void)hinst;
        DisableThreadLibraryCalls(hinst);
        InitializeCriticalSection(&g_cs);
        g_pid = GetCurrentProcessId();
        init_trace();
        init_orig(hinst);
    } else if (reason == DLL_PROCESS_DETACH) {
        if (g_log != INVALID_HANDLE_VALUE) { note("=== steamlan proxy detach"); CloseHandle(g_log); g_log = INVALID_HANDLE_VALUE; }
    }
    return TRUE;
}
