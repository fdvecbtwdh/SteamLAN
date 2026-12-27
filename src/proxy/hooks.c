/*
 * SteamLAN M0 argument-level hooks: log arguments / return values for the
 * Matchmaking (lobby) API and the connection-creating NetworkingSockets API.
 * Every hook calls the original (resolved from steam_api64_orig.dll).
 */
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "gen/proxy_names.h"

extern void note(const char* fmt, ...);

typedef uint64_t u64;

#define DEF_ORIG(ret, name, args) static ret (*p_##name) args = NULL;

/* ---- ISteamMatchmaking ---- */
DEF_ORIG(unsigned char, AddRequestLobbyListStringFilter, (void*, const char*, const char*, int))
DEF_ORIG(unsigned char, AddRequestLobbyListNumericalFilter, (void*, const char*, int, int))
DEF_ORIG(unsigned char, AddRequestLobbyListNearValueFilter, (void*, const char*, int))
DEF_ORIG(unsigned char, AddRequestLobbyListFilterSlotsAvailable, (void*, int))
DEF_ORIG(unsigned char, AddRequestLobbyListDistanceFilter, (void*, int))
DEF_ORIG(unsigned char, AddRequestLobbyListResultCountFilter, (void*, int))
DEF_ORIG(u64, RequestLobbyList, (void*))
DEF_ORIG(u64, GetLobbyByIndex, (void*, int))
DEF_ORIG(u64, CreateLobby, (void*, int, int))
DEF_ORIG(u64, JoinLobby, (void*, u64))
DEF_ORIG(void, LeaveLobby, (void*, u64))
DEF_ORIG(int, GetNumLobbyMembers, (void*, u64))
DEF_ORIG(u64, GetLobbyMemberByIndex, (void*, u64, int))
DEF_ORIG(const char*, GetLobbyData, (void*, u64, const char*))
DEF_ORIG(unsigned char, SetLobbyData, (void*, u64, const char*, const char*))
DEF_ORIG(int, GetLobbyDataCount, (void*, u64))
DEF_ORIG(unsigned char, GetLobbyDataByIndex, (void*, u64, int, char*, int, char*, int))
DEF_ORIG(unsigned char, DeleteLobbyData, (void*, u64, const char*))
DEF_ORIG(const char*, GetLobbyMemberData, (void*, u64, u64, const char*))
DEF_ORIG(void, SetLobbyMemberData, (void*, u64, const char*, const char*))
DEF_ORIG(unsigned char, SendLobbyChatMsg, (void*, u64, const void*, int))
DEF_ORIG(int, GetLobbyChatEntry, (void*, u64, int, u64*, void*, int, int*))
DEF_ORIG(unsigned char, RequestLobbyData, (void*, u64))
DEF_ORIG(unsigned char, SetLobbyGameServer, (void*, u64, unsigned int, unsigned short, const void*))
DEF_ORIG(unsigned char, GetLobbyGameServer, (void*, u64, unsigned int*, unsigned short*, void*))
DEF_ORIG(unsigned char, SetLobbyMemberLimit, (void*, u64, int))
DEF_ORIG(int, GetLobbyMemberLimit, (void*, u64))
DEF_ORIG(unsigned char, SetLobbyType, (void*, u64, int))
DEF_ORIG(unsigned char, SetLobbyJoinable, (void*, u64, unsigned char))
DEF_ORIG(u64, GetLobbyOwner, (void*, u64))
DEF_ORIG(unsigned char, SetLobbyOwner, (void*, u64, u64))
DEF_ORIG(unsigned char, InviteUserToLobby, (void*, u64, u64))

/* ---- ISteamNetworkingSockets (connection creation only) ---- */
DEF_ORIG(unsigned int, CreateListenSocketIP, (void*, const void*, int, const void*))
DEF_ORIG(unsigned int, CreateListenSocketP2P, (void*, int, int, const void*))
DEF_ORIG(unsigned int, ConnectByIPAddress, (void*, const void*, int, const void*))
DEF_ORIG(unsigned int, ConnectP2P, (void*, const void*, int, int, const void*))
DEF_ORIG(unsigned char, CloseConnection, (void*, unsigned int, int, const char*, unsigned char))
DEF_ORIG(unsigned int, CreatePollGroup, (void*))
DEF_ORIG(unsigned char, AcceptConnection, (void*, unsigned int))
DEF_ORIG(unsigned char, SendMessageToConnection, (void*, unsigned int, const void*, unsigned int, int, int64_t*))
DEF_ORIG(int, ReceiveMessagesOnPollGroup, (void*, unsigned int, void**, int))

/* ---- ISteamNetworkingUtils config ---- */
DEF_ORIG(int, SetGlobalConfigValueInt32, (void*, int, int))
DEF_ORIG(int, GetConfigValue, (void*, int, int, void*, int*))
DEF_ORIG(float, GetLocalPingLocation, (void*, void*))
DEF_ORIG(void, ConvertPingLocationToString, (void*, const void*, char*, int))

static char g_seen_keys[512][40];
static int g_seen_count = 0;

static int key_seen(const char* k)
{
    int i;
    for (i = 0; i < g_seen_count; i++) if (strcmp(g_seen_keys[i], k) == 0) return 1;
    if (g_seen_count < 512) { strncpy(g_seen_keys[g_seen_count], k, 39); g_seen_keys[g_seen_count][39] = 0; g_seen_count++; }
    return 0;
}

static void ip_to_str(const unsigned char* a, char* out, int cap)
{
    /* SteamNetworkingIPAddr: 16 bytes ipv6 (ipv4 in first 4), uint16 port at offset 16 */
    unsigned short port;
    memcpy(&port, a + 16, 2);
    if (a[0] == 0 && a[1] == 0 && a[2] == 0 && a[3] == 0 && a[4] == 0 && a[5] == 0 && a[6] == 0 && a[7] == 0 &&
        a[8] == 0 && a[9] == 0 && a[10] == 0 && a[11] == 0 && a[12] == 0 && a[13] == 0 && a[14] == 0 && a[15] == 0)
        _snprintf(out, cap, "0.0.0.0:%u", port);
    else if (a[10] == 0xff && a[11] == 0xff)
        _snprintf(out, cap, "%u.%u.%u.%u:%u", a[12], a[13], a[14], a[15], port);
    else
        _snprintf(out, cap, "%u.%u.%u.%u:%u", a[0], a[1], a[2], a[3], port);
}

/* ---------- Matchmaking hooks ---------- */
static unsigned char h_AddRequestLobbyListStringFilter(void* s, const char* k, const char* v, int cmp)
{
    unsigned char r = p_AddRequestLobbyListStringFilter(s, k, v, cmp);
    note("mm\tAddRequestLobbyListStringFilter(key=\"%s\", val=\"%s\", cmp=%d) -> %u", k ? k : "?", v ? v : "?", cmp, r);
    return r;
}
static unsigned char h_AddRequestLobbyListNumericalFilter(void* s, const char* k, int v, int cmp)
{
    unsigned char r = p_AddRequestLobbyListNumericalFilter(s, k, v, cmp);
    note("mm\tAddRequestLobbyListNumericalFilter(key=\"%s\", val=%d, cmp=%d) -> %u", k ? k : "?", v, cmp, r);
    return r;
}
static unsigned char h_AddRequestLobbyListNearValueFilter(void* s, const char* k, int v)
{
    unsigned char r = p_AddRequestLobbyListNearValueFilter(s, k, v);
    note("mm\tAddRequestLobbyListNearValueFilter(key=\"%s\", val=%d) -> %u", k ? k : "?", v, r);
    return r;
}
static unsigned char h_AddRequestLobbyListFilterSlotsAvailable(void* s, int n)
{
    unsigned char r = p_AddRequestLobbyListFilterSlotsAvailable(s, n);
    note("mm\tAddRequestLobbyListFilterSlotsAvailable(%d) -> %u", n, r);
    return r;
}
static unsigned char h_AddRequestLobbyListDistanceFilter(void* s, int d)
{
    unsigned char r = p_AddRequestLobbyListDistanceFilter(s, d);
    note("mm\tAddRequestLobbyListDistanceFilter(%d) -> %u", d, r);
    return r;
}
static unsigned char h_AddRequestLobbyListResultCountFilter(void* s, int n)
{
    unsigned char r = p_AddRequestLobbyListResultCountFilter(s, n);
    note("mm\tAddRequestLobbyListResultCountFilter(%d) -> %u", n, r);
    return r;
}
static u64 h_RequestLobbyList(void* s)
{
    u64 r = p_RequestLobbyList(s);
    note("mm\tRequestLobbyList() -> call %llu", (unsigned long long)r);
    return r;
}
static u64 h_GetLobbyByIndex(void* s, int i)
{
    return p_GetLobbyByIndex(s, i);
}
static u64 h_CreateLobby(void* s, int type, int max)
{
    u64 r = p_CreateLobby(s, type, max);
    note("mm\tCreateLobby(type=%d, maxMembers=%d) -> call %llu", type, max, (unsigned long long)r);
    return r;
}
static u64 h_JoinLobby(void* s, u64 lobby)
{
    u64 r = p_JoinLobby(s, lobby);
    note("mm\tJoinLobby(%llu) -> call %llu", (unsigned long long)lobby, (unsigned long long)r);
    return r;
}
static void h_LeaveLobby(void* s, u64 lobby)
{
    note("mm\tLeaveLobby(%llu)", (unsigned long long)lobby);
    p_LeaveLobby(s, lobby);
}
static int h_GetNumLobbyMembers(void* s, u64 lobby) { return p_GetNumLobbyMembers(s, lobby); }
static u64 h_GetLobbyMemberByIndex(void* s, u64 lobby, int i) { return p_GetLobbyMemberByIndex(s, lobby, i); }
static const char* h_GetLobbyData(void* s, u64 lobby, const char* key)
{
    const char* r = p_GetLobbyData(s, lobby, key);
    if (key && (!key_seen(key) || (r && r[0])))
        note("mm\tGetLobbyData(lobby=%llu, key=\"%s\") -> \"%s\"", (unsigned long long)lobby, key, r ? r : "(null)");
    return r;
}
static unsigned char h_SetLobbyData(void* s, u64 lobby, const char* key, const char* val)
{
    unsigned char r = p_SetLobbyData(s, lobby, key, val);
    note("mm\tSetLobbyData(lobby=%llu, key=\"%s\", val=\"%s\") -> %u", (unsigned long long)lobby, key ? key : "?", val ? val : "(null)", r);
    return r;
}
static int h_GetLobbyDataCount(void* s, u64 lobby)
{
    int r = p_GetLobbyDataCount(s, lobby);
    note("mm\tGetLobbyDataCount(%llu) -> %d", (unsigned long long)lobby, r);
    return r;
}
static unsigned char h_GetLobbyDataByIndex(void* s, u64 lobby, int i, char* k, int kc, char* v, int vc)
{
    unsigned char r = p_GetLobbyDataByIndex(s, lobby, i, k, kc, v, vc);
    note("mm\tGetLobbyDataByIndex(%llu, %d) -> %u \"%s\"=\"%s\"", (unsigned long long)lobby, i, r, r && k ? k : "", r && v ? v : "");
    return r;
}
static unsigned char h_DeleteLobbyData(void* s, u64 lobby, const char* key)
{
    unsigned char r = p_DeleteLobbyData(s, lobby, key);
    note("mm\tDeleteLobbyData(%llu, \"%s\") -> %u", (unsigned long long)lobby, key ? key : "?", r);
    return r;
}
static const char* h_GetLobbyMemberData(void* s, u64 lobby, u64 user, const char* key)
{
    const char* r = p_GetLobbyMemberData(s, lobby, user, key);
    if (r && r[0]) note("mm\tGetLobbyMemberData(%llu, %llu, \"%s\") -> \"%s\"", (unsigned long long)lobby, (unsigned long long)user, key ? key : "?", r);
    return r;
}
static void h_SetLobbyMemberData(void* s, u64 lobby, const char* key, const char* val)
{
    note("mm\tSetLobbyMemberData(%llu, \"%s\", \"%s\")", (unsigned long long)lobby, key ? key : "?", val ? val : "(null)");
    p_SetLobbyMemberData(s, lobby, key, val);
}
static unsigned char h_SendLobbyChatMsg(void* s, u64 lobby, const void* body, int cb)
{
    unsigned char r = p_SendLobbyChatMsg(s, lobby, body, cb);
    note("mm\tSendLobbyChatMsg(%llu, %d bytes) -> %u", (unsigned long long)lobby, cb, r);
    return r;
}
static int h_GetLobbyChatEntry(void* s, u64 lobby, int id, u64* user, void* data, int cb, int* type)
{
    int r = p_GetLobbyChatEntry(s, lobby, id, user, data, cb, type);
    if (r > 0) note("mm\tGetLobbyChatEntry(%llu, %d) -> %d bytes from %llu", (unsigned long long)lobby, id, r, user ? (unsigned long long)*user : 0ULL);
    return r;
}
static unsigned char h_RequestLobbyData(void* s, u64 lobby)
{
    unsigned char r = p_RequestLobbyData(s, lobby);
    note("mm\tRequestLobbyData(%llu) -> %u", (unsigned long long)lobby, r);
    return r;
}
static unsigned char h_SetLobbyGameServer(void* s, u64 lobby, unsigned int ip, unsigned short port, const void* addr)
{
    unsigned char r = p_SetLobbyGameServer(s, lobby, ip, port, addr);
    note("mm\tSetLobbyGameServer(%llu, ip=%08x port=%u) -> %u", (unsigned long long)lobby, ip, port, r);
    return r;
}
static unsigned char h_GetLobbyGameServer(void* s, u64 lobby, unsigned int* ip, unsigned short* port, void* addr)
{
    unsigned char r = p_GetLobbyGameServer(s, lobby, ip, port, addr);
    note("mm\tGetLobbyGameServer(%llu) -> %u ip=%08x port=%u", (unsigned long long)lobby, r, ip ? *ip : 0, port ? *port : 0);
    return r;
}
static unsigned char h_SetLobbyMemberLimit(void* s, u64 lobby, int n)
{
    unsigned char r = p_SetLobbyMemberLimit(s, lobby, n);
    note("mm\tSetLobbyMemberLimit(%llu, %d) -> %u", (unsigned long long)lobby, n, r);
    return r;
}
static int h_GetLobbyMemberLimit(void* s, u64 lobby) { return p_GetLobbyMemberLimit(s, lobby); }
static unsigned char h_SetLobbyType(void* s, u64 lobby, int t)
{
    unsigned char r = p_SetLobbyType(s, lobby, t);
    note("mm\tSetLobbyType(%llu, %d) -> %u", (unsigned long long)lobby, t, r);
    return r;
}
static unsigned char h_SetLobbyJoinable(void* s, u64 lobby, unsigned char j)
{
    unsigned char r = p_SetLobbyJoinable(s, lobby, j);
    note("mm\tSetLobbyJoinable(%llu, %u) -> %u", (unsigned long long)lobby, j, r);
    return r;
}
static u64 h_GetLobbyOwner(void* s, u64 lobby) { return p_GetLobbyOwner(s, lobby); }
static unsigned char h_SetLobbyOwner(void* s, u64 lobby, u64 owner)
{
    unsigned char r = p_SetLobbyOwner(s, lobby, owner);
    note("mm\tSetLobbyOwner(%llu, %llu) -> %u", (unsigned long long)lobby, (unsigned long long)owner, r);
    return r;
}
static unsigned char h_InviteUserToLobby(void* s, u64 lobby, u64 user)
{
    unsigned char r = p_InviteUserToLobby(s, lobby, user);
    note("mm\tInviteUserToLobby(%llu, %llu) -> %u", (unsigned long long)lobby, (unsigned long long)user, r);
    return r;
}

/* ---------- NetworkingSockets hooks ---------- */
static unsigned int h_CreateListenSocketIP(void* s, const void* addr, int nopt, const void* opt)
{
    char b[64]; ip_to_str((const unsigned char*)addr, b, sizeof b);
    unsigned int r = p_CreateListenSocketIP(s, addr, nopt, opt);
    note("ns\tCreateListenSocketIP(%s, nopt=%d) -> socket %u", b, nopt, r);
    return r;
}
static unsigned int h_CreateListenSocketP2P(void* s, int port, int nopt, const void* opt)
{
    unsigned int r = p_CreateListenSocketP2P(s, port, nopt, opt);
    note("ns\tCreateListenSocketP2P(vport=%d, nopt=%d) -> socket %u", port, nopt, r);
    return r;
}
static unsigned int h_ConnectByIPAddress(void* s, const void* addr, int nopt, const void* opt)
{
    char b[64]; ip_to_str((const unsigned char*)addr, b, sizeof b);
    unsigned int r = p_ConnectByIPAddress(s, addr, nopt, opt);
    note("ns\tConnectByIPAddress(%s, nopt=%d) -> conn %u", b, nopt, r);
    return r;
}
static unsigned int h_ConnectP2P(void* s, const void* ident, int vport, int nopt, const void* opt)
{
    unsigned int r = p_ConnectP2P(s, ident, vport, nopt, opt);
    note("ns\tConnectP2P(identity kind=%d id=%llu, vport=%d, nopt=%d) -> conn %u",
         ident ? *(const int*)ident : -1, ident ? (unsigned long long)*(const uint64_t*)((const char*)ident + 8) : 0ULL, vport, nopt, r);
    return r;
}
static unsigned char h_AcceptConnection(void* s, unsigned int conn)
{
    unsigned char r = p_AcceptConnection(s, conn);
    note("ns\tAcceptConnection(%u) -> %u", conn, r);
    return r;
}
static unsigned char h_CloseConnection(void* s, unsigned int conn, int reason, const char* dbg, unsigned char linger)
{
    note("ns\tCloseConnection(%u, reason=%d, \"%s\", linger=%u)", conn, reason, dbg ? dbg : "", linger);
    return p_CloseConnection(s, conn, reason, dbg, linger);
}
static unsigned int h_CreatePollGroup(void* s)
{
    unsigned int r = p_CreatePollGroup(s);
    note("ns\tCreatePollGroup() -> %u", r);
    return r;
}
static unsigned char h_SendMessageToConnection(void* s, unsigned int conn, const void* data, unsigned int cb, int flags, int64_t* out)
{
    static int sent = 0;
    unsigned char r = p_SendMessageToConnection(s, conn, data, cb, flags, out);
    if (sent < 20) { sent++; note("ns\tSendMessageToConnection(%u, %u bytes, flags=%d) -> %u", conn, cb, flags, r); }
    return r;
}
static int h_ReceiveMessagesOnPollGroup(void* s, unsigned int pg, void** msgs, int n)
{
    return p_ReceiveMessagesOnPollGroup(s, pg, msgs, n);
}
static int h_SetGlobalConfigValueInt32(void* s, int val, int n)
{
    int r = p_SetGlobalConfigValueInt32(s, val, n);
    note("nu\tSetGlobalConfigValueInt32(value=%d, data=%d) -> %d", val, n, r);
    return r;
}
static int h_GetConfigValue(void* s, int val, int scope, void* out, int* sz)
{
    int r = p_GetConfigValue(s, val, scope, out, sz);
    return r;
}
/* --- ping-location experiment helpers ---
 * STEAMLAN_PING_LOG_HEX=1   log the 512-byte SteamNetworkPingLocation_t result as hex
 * STEAMLAN_PING_RAW=<file>  replace GetLocalPingLocation output with the 512 raw bytes in <file>
 *                            (used to feed gbe_fork real-Steam ping location data)
 * STEAMLAN_PING_AGE=<f>     age returned when STEAMLAN_PING_RAW is used (default 0.05)
 * STEAMLAN_PING_STR=<file>  replace ConvertPingLocationToString output with the text in <file>
 */
static int g_ping_log_hex = -1;
static int g_ping_log_hex_on(void)
{
    if (g_ping_log_hex < 0) {
        const char* e = getenv("STEAMLAN_PING_LOG_HEX");
        g_ping_log_hex = (e && *e && strcmp(e, "0") != 0) ? 1 : 0;
    }
    return g_ping_log_hex;
}

static int load_file_into(const char* env, void* dst, size_t cap)
{
    const char* path = getenv(env);
    FILE* f;
    size_t got;
    if (!path || !*path) return 0;
    f = fopen(path, "rb");
    if (!f) return 0;
    got = fread(dst, 1, cap, f);
    fclose(f);
    return got > 0 ? (int)got : 0;
}

static void log_hex_block(const char* tag, const unsigned char* p, int len)
{
    int off;
    for (off = 0; off < len; off += 120) {
        char line[300];
        int i, n = len - off; if (n > 120) n = 120;
        int pos = _snprintf(line, sizeof(line), "nu\t%s[%03d] ", tag, off);
        for (i = 0; i < n && pos < (int)sizeof(line) - 3; i++)
            pos += _snprintf(line + pos, sizeof(line) - pos, "%02x", p[off + i]);
        note("%s", line);
    }
}

static float h_GetLocalPingLocation(void* s, void* result)
{
    float r;
    r = p_GetLocalPingLocation(s, result);
    note("nu\tGetLocalPingLocation(self=%p, result=%p) -> %f", s, result, r);
    if (g_ping_log_hex_on() && result)
        log_hex_block("pingloc", (const unsigned char*)result, 512);
    if (result) {
        unsigned char raw[512];
        int got = load_file_into("STEAMLAN_PING_RAW", raw, 512);
        if (got == 512) {
            const char* a = getenv("STEAMLAN_PING_AGE");
            float age = (a && *a) ? (float)atof(a) : 0.05f;
            memcpy(result, raw, 512);
            note("nu\tGetLocalPingLocation -> replaced with STEAMLAN_PING_RAW (age=%f)", age);
            return age;
        }
    }
    return r;
}
static void h_ConvertPingLocationToString(void* s, const void* loc, char* buf, int size)
{
    /*
     * gbe_fork (release-2026_09_27) implements this as
     *     strncpy(pszBuf, "fra=10+2", cchBufSize);
     * true to strncpy semantics that NUL-pads up to cchBufSize (1024), but the
     * GodotSteam caller only owns `char buffer[512 + 1]` and passes
     * k_cchMaxSteamNetworkingPingLocationString (1024) as the count.  The
     * 1024-byte pad smashes ~511 bytes of the caller's stack, wiping the
     * return addresses of GodotSteam's MethodBindTR::call and
     * MethodBind::bind_call -> `ret` jumps to 0 -> 0xc0000005.
     * Fix here: write only the string plus its terminating NUL (no padding),
     * and never call the gbe version.
     */
    char emu[1024];
    int got;
    static int step_armed = 0;
    const char* out = "fra=10+2";
    size_t n;
    got = load_file_into("STEAMLAN_PING_STR", emu, sizeof(emu) - 1);
    if (got > 0) { emu[got] = 0; out = emu; }
    n = strlen(out);
    if (buf && size > 0) {
        if (n > (size_t)size - 1) n = (size_t)size - 1;
        memcpy(buf, out, n);
        buf[n] = 0;
    }
    note("nu\tConvertPingLocationToString(self=%p, loc=%p, buf=%p, size=%d) -> \"%s\" (len=%u, no NUL padding)",
         s, loc, buf, size, buf ? buf : "", (unsigned)n);
    (void)p_ConvertPingLocationToString;
    if (g_ping_log_hex_on() && loc)
        log_hex_block("pingloc_loc", (const unsigned char*)loc, 512);
    if (!step_armed) {
        const char* e = getenv("STEAMLAN_STEP");
        if (e && *e && strcmp(e, "0") != 0) {
            extern void crashlog_arm_step(void);
            step_armed = 1;
            note("nu\tarming single-step trace");
            crashlog_arm_step();
        }
    }
}

void install_hooks(void** ptrs)
{
    /* capture originals FIRST (before ptrs[] is overwritten with hooks) */
    p_AddRequestLobbyListStringFilter = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter];
    p_AddRequestLobbyListNumericalFilter = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListNumericalFilter];
    p_AddRequestLobbyListNearValueFilter = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListNearValueFilter];
    p_AddRequestLobbyListFilterSlotsAvailable = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable];
    p_AddRequestLobbyListDistanceFilter = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter];
    p_AddRequestLobbyListResultCountFilter = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter];
    p_RequestLobbyList = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_RequestLobbyList];
    p_GetLobbyByIndex = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyByIndex];
    p_CreateLobby = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_CreateLobby];
    p_JoinLobby = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_JoinLobby];
    p_LeaveLobby = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_LeaveLobby];
    p_GetNumLobbyMembers = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetNumLobbyMembers];
    p_GetLobbyMemberByIndex = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex];
    p_GetLobbyData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyData];
    p_SetLobbyData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyData];
    p_GetLobbyDataCount = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyDataCount];
    p_GetLobbyDataByIndex = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyDataByIndex];
    p_DeleteLobbyData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_DeleteLobbyData];
    p_GetLobbyMemberData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberData];
    p_SetLobbyMemberData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyMemberData];
    p_SendLobbyChatMsg = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SendLobbyChatMsg];
    p_GetLobbyChatEntry = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyChatEntry];
    p_RequestLobbyData = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_RequestLobbyData];
    p_SetLobbyGameServer = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyGameServer];
    p_GetLobbyGameServer = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyGameServer];
    p_SetLobbyMemberLimit = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyMemberLimit];
    p_GetLobbyMemberLimit = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberLimit];
    p_SetLobbyType = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyType];
    p_SetLobbyJoinable = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyJoinable];
    p_GetLobbyOwner = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyOwner];
    p_SetLobbyOwner = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyOwner];
    p_InviteUserToLobby = (void*)ptrs[IDX_SteamAPI_ISteamMatchmaking_InviteUserToLobby];
    /* matchmaking */
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter] = (void*)&h_AddRequestLobbyListStringFilter;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListNumericalFilter] = (void*)&h_AddRequestLobbyListNumericalFilter;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListNearValueFilter] = (void*)&h_AddRequestLobbyListNearValueFilter;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable] = (void*)&h_AddRequestLobbyListFilterSlotsAvailable;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter] = (void*)&h_AddRequestLobbyListDistanceFilter;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter] = (void*)&h_AddRequestLobbyListResultCountFilter;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_RequestLobbyList] = (void*)&h_RequestLobbyList;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyByIndex] = (void*)&h_GetLobbyByIndex;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_CreateLobby] = (void*)&h_CreateLobby;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_JoinLobby] = (void*)&h_JoinLobby;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_LeaveLobby] = (void*)&h_LeaveLobby;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetNumLobbyMembers] = (void*)&h_GetNumLobbyMembers;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex] = (void*)&h_GetLobbyMemberByIndex;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyData] = (void*)&h_GetLobbyData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyData] = (void*)&h_SetLobbyData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyDataCount] = (void*)&h_GetLobbyDataCount;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyDataByIndex] = (void*)&h_GetLobbyDataByIndex;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_DeleteLobbyData] = (void*)&h_DeleteLobbyData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberData] = (void*)&h_GetLobbyMemberData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyMemberData] = (void*)&h_SetLobbyMemberData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SendLobbyChatMsg] = (void*)&h_SendLobbyChatMsg;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyChatEntry] = (void*)&h_GetLobbyChatEntry;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_RequestLobbyData] = (void*)&h_RequestLobbyData;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyGameServer] = (void*)&h_SetLobbyGameServer;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyGameServer] = (void*)&h_GetLobbyGameServer;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyMemberLimit] = (void*)&h_SetLobbyMemberLimit;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyMemberLimit] = (void*)&h_GetLobbyMemberLimit;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyType] = (void*)&h_SetLobbyType;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyJoinable] = (void*)&h_SetLobbyJoinable;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_GetLobbyOwner] = (void*)&h_GetLobbyOwner;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_SetLobbyOwner] = (void*)&h_SetLobbyOwner;
    ptrs[IDX_SteamAPI_ISteamMatchmaking_InviteUserToLobby] = (void*)&h_InviteUserToLobby;
    /* networking sockets */
    p_CreateListenSocketIP = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreateListenSocketIP];
    p_CreateListenSocketP2P = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreateListenSocketP2P];
    p_ConnectByIPAddress = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ConnectByIPAddress];
    p_ConnectP2P = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ConnectP2P];
    p_CloseConnection = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CloseConnection];
    p_AcceptConnection = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_AcceptConnection];
    p_CreatePollGroup = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreatePollGroup];
    p_SendMessageToConnection = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_SendMessageToConnection];
    p_ReceiveMessagesOnPollGroup = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ReceiveMessagesOnPollGroup];
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreateListenSocketIP] = (void*)&h_CreateListenSocketIP;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreateListenSocketP2P] = (void*)&h_CreateListenSocketP2P;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ConnectByIPAddress] = (void*)&h_ConnectByIPAddress;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ConnectP2P] = (void*)&h_ConnectP2P;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CloseConnection] = (void*)&h_CloseConnection;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_AcceptConnection] = (void*)&h_AcceptConnection;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_CreatePollGroup] = (void*)&h_CreatePollGroup;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_SendMessageToConnection] = (void*)&h_SendMessageToConnection;
    ptrs[IDX_SteamAPI_ISteamNetworkingSockets_ReceiveMessagesOnPollGroup] = (void*)&h_ReceiveMessagesOnPollGroup;
    /* networking utils */
    p_SetGlobalConfigValueInt32 = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingUtils_SetGlobalConfigValueInt32];
    p_GetConfigValue = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingUtils_GetConfigValue];
    p_GetLocalPingLocation = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingUtils_GetLocalPingLocation];
    p_ConvertPingLocationToString = (void*)ptrs[IDX_SteamAPI_ISteamNetworkingUtils_ConvertPingLocationToString];
    ptrs[IDX_SteamAPI_ISteamNetworkingUtils_SetGlobalConfigValueInt32] = (void*)&h_SetGlobalConfigValueInt32;
    ptrs[IDX_SteamAPI_ISteamNetworkingUtils_GetConfigValue] = (void*)&h_GetConfigValue;
    ptrs[IDX_SteamAPI_ISteamNetworkingUtils_GetLocalPingLocation] = (void*)&h_GetLocalPingLocation;
    ptrs[IDX_SteamAPI_ISteamNetworkingUtils_ConvertPingLocationToString] = (void*)&h_ConvertPingLocationToString;
    note("=== hooks installed");
}
