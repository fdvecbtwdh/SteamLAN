/*
 * Call probe: patch Defilade.exe 0xcecec78 `call qword ptr [rax+0x48]`
 * (GDExtensionMethodBind::call -> call_func) with `int3; nop; nop` and
 * emulate the call in the VEH after logging the target address.
 * Gives us the exact GDExtension method call trampoline address in
 * libgodotsteam.dll without a debugger.
 */
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <string.h>

extern void note(const char* fmt, ...);

#define PROBE_RVA 0xcecec78ULL
static unsigned char* g_probe_site = NULL;
static int g_probe_hits = 0;

/* shared with crashlog.c */
void crashlog_mod_of(const void* addr, char* out, int cap);

static void log_bits(unsigned long long v)
{
    char t[160];
    crashlog_mod_of((const void*)v, t, sizeof(t));
    note("probe\t  %016llx %s", v, t);
}

static LONG CALLBACK probe_veh(PEXCEPTION_POINTERS ep)
{
    CONTEXT* c = ep->ContextRecord;
    static int veh_logs = 0;
    if (!g_probe_site) return EXCEPTION_CONTINUE_SEARCH;
    if (veh_logs < 100) { veh_logs++;
        note("probe\tveh code=%08lx rip=%p tid=%lu", (unsigned long)ep->ExceptionRecord->ExceptionCode, (void*)c->Rip, (unsigned long)GetCurrentThreadId());
    }
    if (ep->ExceptionRecord->ExceptionCode != EXCEPTION_BREAKPOINT) return EXCEPTION_CONTINUE_SEARCH;
    if ((unsigned char*)c->Rip != g_probe_site && (unsigned char*)c->Rip - 1 != g_probe_site) return EXCEPTION_CONTINUE_SEARCH;
    {
        uint64_t obj = c->Rax;
        uint64_t target = 0;
        __try {
            target = *(uint64_t*)(obj + 0x48);
        } __except (EXCEPTION_EXECUTE_HANDLER) { target = 0; }
        g_probe_hits++;
        if (g_probe_hits < 200) {
            note("probe\t#%d call_func site: obj=%016llx -> target=%016llx", g_probe_hits, (unsigned long long)obj, (unsigned long long)target);
            log_bits(target);
            log_bits(*(uint64_t*)(obj + 0x60)); /* method_userdata */
            log_bits(*(uint64_t*)(obj + 0x10)); /* ? */
            log_bits(*(uint64_t*)(obj + 0x38)); /* static flag area */
        }
        if (target == 0) {
            note("probe\t call_func NULL! letting crash");
            return EXCEPTION_CONTINUE_SEARCH;
        }
        /* emulate the 3-byte call: push return address, jump to target */
        c->Rsp -= 8;
        *(uint64_t*)c->Rsp = (uint64_t)(g_probe_site + 3);
        c->Rip = target;
        return EXCEPTION_CONTINUE_EXECUTION;
    }
}

void install_probe(void)
{
    unsigned char* base = (unsigned char*)GetModuleHandleA(NULL);
    DWORD old = 0;
    if (!base) return;
    g_probe_site = base + PROBE_RVA;
    if (!(g_probe_site[0] == 0xff && g_probe_site[1] == 0x50 && g_probe_site[2] == 0x48)) {
        note("probe\t NOT patched: bytes at %p = %02x %02x %02x", g_probe_site, g_probe_site[0], g_probe_site[1], g_probe_site[2]);
        g_probe_site = NULL;
        return;
    }
    AddVectoredExceptionHandler(1, probe_veh);
    VirtualProtect(g_probe_site, 3, PAGE_EXECUTE_READWRITE, &old);
    g_probe_site[0] = 0xCC;
    g_probe_site[1] = 0x90;
    g_probe_site[2] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), g_probe_site, 3);
    note("probe\t installed at %p (Defilade.exe+0x%llx)", g_probe_site, (unsigned long long)PROBE_RVA);
}
