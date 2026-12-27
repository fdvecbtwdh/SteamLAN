/*
 * SteamLAN crash logger (VEH) + light RIP sampler.
 * - Logs exception code/address, registers, raw stack, resolved module offsets.
 * - A watchdog thread samples the main thread RIP continuously (ring buffer);
 *   on a crash the last samples are dumped, telling us which functions ran
 *   just before the null call.
 */
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include <intrin.h>

extern void note(const char* fmt, ...);

static int g_crash_depth = 0;
static volatile LONG g_step_on = 0;
static volatile LONG g_step_count = 0;
#define STEP_LIMIT 80000
static volatile LONG g_step_skip = 0;

static int g_crashlog_installed = 0;

void crashlog_arm_step(void)
{
    if (!g_crashlog_installed) return;
    if (g_step_on) return;
    g_step_count = 0;
    g_step_on = 1;
    g_step_skip = 1; /* ignore the instr that only sets TF */
    {
        unsigned long long f = __readeflags();
        f |= 0x100;
        __writeeflags(f);
    }
}

#define SAMPLE_RING 512
static void* g_samples[SAMPLE_RING];
static volatile LONG g_sample_idx = -1;
static DWORD g_main_tid = 0;

void crashlog_mod_of(const void* addr, char* out, int cap)
{
    HMODULE h = NULL;
    char path[MAX_PATH];
    if (!addr) { _snprintf(out, cap, "null"); out[cap - 1] = 0; return; }
    if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCSTR)addr, &h) && h) {
        DWORD n = GetModuleFileNameA(h, path, sizeof(path));
        if (n > 0) {
            const char* base = path;
            const char* s;
            for (s = path; *s; s++) if (*s == '\\') base = s + 1;
            _snprintf(out, cap, "%s+0x%llx", base, (unsigned long long)((const char*)addr - (const char*)h));
            out[cap - 1] = 0;
            return;
        }
    }
    _snprintf(out, cap, "0x%p (no module)", addr);
    out[cap - 1] = 0;
}

static DWORD WINAPI sampler_thread(LPVOID p)
{
    HANDLE th;
    (void)p;
    if (!g_main_tid) return 0;
    th = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT, FALSE, g_main_tid);
    if (!th) return 0;
    for (;;) {
        CONTEXT c;
        memset(&c, 0, sizeof(c));
        c.ContextFlags = CONTEXT_CONTROL;
        if (SuspendThread(th) != (DWORD)-1) {
            if (GetThreadContext(th, &c)) {
                LONG i = InterlockedIncrement(&g_sample_idx);
                g_samples[i % SAMPLE_RING] = (void*)c.Rip;
            }
            ResumeThread(th);
        }
        SwitchToThread();
        Sleep(1);
    }
    return 0;
}

static LONG CALLBACK crash_veh(PEXCEPTION_POINTERS ep)
{
    CONTEXT* c;
    DWORD code;
    void* eaddr;
    char b[400];
    if (g_crash_depth) return EXCEPTION_CONTINUE_SEARCH;
    c = ep->ContextRecord;
    code = ep->ExceptionRecord->ExceptionCode;
    if (code == 0x80000004 /* SINGLE_STEP */ && g_step_on) {
        LONG n = g_step_count;
        if (n < STEP_LIMIT) {
            g_step_count = n + 1;
            if (g_step_skip) { g_step_skip = 0; }
            else {
                note("st %ld rip=%llx rax=%llx rbx=%llx rcx=%llx rdx=%llx r8=%llx r9=%llx r10=%llx r11=%llx rsp=%llx rbp=%llx rsi=%llx rdi=%llx",
                     n, (unsigned long long)c->Rip, (unsigned long long)c->Rax, (unsigned long long)c->Rbx,
                     (unsigned long long)c->Rcx, (unsigned long long)c->Rdx, (unsigned long long)c->R8,
                     (unsigned long long)c->R9, (unsigned long long)c->R10, (unsigned long long)c->R11,
                     (unsigned long long)c->Rsp, (unsigned long long)c->Rbp, (unsigned long long)c->Rsi,
                     (unsigned long long)c->Rdi);
            }
            c->EFlags |= 0x100;
            return EXCEPTION_CONTINUE_EXECUTION;
        }
        g_step_on = 0;
        return EXCEPTION_CONTINUE_SEARCH;
    }
    if (g_step_on) { g_step_on = 0; note("st stopped at code=%08lx rip=%llx (steps=%ld)", (unsigned long)code, (unsigned long long)ep->ContextRecord->Rip, (long)g_step_count); }
    if (code != 0xC0000005 && code != 0xC000001D && code != 0xC0000094 && code != 0xC0000095 && code != 0xC0000409)
        return EXCEPTION_CONTINUE_SEARCH;
    g_crash_depth = 1;
    c = ep->ContextRecord;
    eaddr = (void*)ep->ExceptionRecord->ExceptionAddress;
    crashlog_mod_of(eaddr, b, sizeof(b));
    note("!!! crash code=0x%08lx at %p (%s) params=%llx,%llx tid=%lu",
         (unsigned long)code, eaddr, b,
         (unsigned long long)ep->ExceptionRecord->ExceptionInformation[0],
         (unsigned long long)ep->ExceptionRecord->ExceptionInformation[1],
         (unsigned long)GetCurrentThreadId());
#define REGF(n) { char t[160]; crashlog_mod_of((const void*)c->n, t, sizeof(t)); \
    note("!!!   %-4s = %016llx  %s", #n, (unsigned long long)c->n, t); }
    REGF(Rax) REGF(Rbx) REGF(Rcx) REGF(Rdx) REGF(Rsi) REGF(Rdi)
    REGF(Rbp) REGF(Rsp) REGF(R8) REGF(R9) REGF(R10) REGF(R11)
    REGF(R12) REGF(R13) REGF(R14) REGF(R15) REGF(Rip)
#undef REGF
    {
        uint64_t sp = c->Rsp;
        uint64_t* p = (uint64_t*)sp;
        int i;
        for (i = -8; i < 80; i++) {
            char t[160];
            uint64_t v = 0;
            int ok = 1;
            __try { v = p[i]; } __except (EXCEPTION_EXECUTE_HANDLER) { ok = 0; }
            if (!ok) { if (i >= 0) note("!!!   [rsp+0x%03x] <unreadable>", i * 8); continue; }
            if (v == 0) continue;
            crashlog_mod_of((const void*)v, t, sizeof(t));
            note("!!!   [rsp%+04x] %016llx  %s", i * 8, (unsigned long long)v, t);
        }
    }
    {
        LONG last = g_sample_idx;
        LONG i;
        if (last > 300) {
            LONG start = last - 100;
            for (i = start; i <= last; i++) {
                char t[160];
                crashlog_mod_of(g_samples[i % SAMPLE_RING], t, sizeof(t));
                note("!!! sample %ld %s", (long)i, t);
            }
        }
    }
    g_crash_depth = 0;
    return EXCEPTION_CONTINUE_SEARCH;
}

void install_crashlog(void)
{
    static int done = 0;
    if (!done) {
        done = 1;
        g_main_tid = GetCurrentThreadId();
        g_crashlog_installed = 1;
        AddVectoredExceptionHandler(1, crash_veh);
        CreateThread(NULL, 0, sampler_thread, NULL, 0, NULL);
    }
}
