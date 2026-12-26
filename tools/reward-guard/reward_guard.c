/* LuaJIT 5.1 ABI for the ToLua libraries shipped with this Demo.
 * The protected frame, allocator and count hook all stay native. Lua errors
 * must never unwind through an IL2CPP/Mono callback. No libraries are opened. */
#include <stddef.h>
#include <stdint.h>
#ifdef _WIN32
#include <windows.h>
#define API __declspec(dllexport)
static uint64_t now_ms(void) { return GetTickCount64(); }
#else
#include <time.h>
#define API __attribute__((visibility("default")))
static uint64_t now_ms(void) {
    struct timespec ts;
    if (clock_gettime(CLOCK_MONOTONIC, &ts)) return UINT64_MAX;
    return (uint64_t)ts.tv_sec * 1000 + (uint64_t)ts.tv_nsec / 1000000;
}
#endif

typedef struct lua_State State;
typedef void *(*Alloc)(void *, void *, size_t, size_t);
extern State *luaL_newstate(void);
extern void lua_close(State *);
extern int luaJIT_setmode(State *, int, int);
extern int lua_cpcall(State *, int (*)(State *), void *);
extern int luaL_loadbuffer(State *, const char *, size_t, const char *);
extern int luaL_error(State *, const char *, ...);
extern void *lua_touserdata(State *, int);
extern void lua_getfield(State *, int, const char *);
extern int lua_type(State *, int);
extern void lua_pushnumber(State *, double);
extern double lua_tonumber(State *, int);
extern void lua_call(State *, int, int);
extern void lua_settop(State *, int);
extern int lua_gc(State *, int, int);
extern Alloc lua_getallocf(State *, void **);
extern void lua_setallocf(State *, Alloc, void *);
extern int lua_sethook(State *, void (*)(State *, void *), int, int);

enum { OK, INVALID, INSTRUCTIONS, TIME, MEMORY, MISSING, BAD_RESULT };
enum { INTERVAL = 1000, MASK_COUNT = 8, GLOBALS = -10002, TABLE = 5, FUNCTION = 6, NUMBER = 3 };
typedef struct {
    Alloc alloc;
    void *owner;
    size_t used, limit;
    int left, failure;
    uint64_t until;
    const char *source, *module, *method;
    int size;
    double arg, *result;
} Budget;

static void *bounded_alloc(void *ud, void *ptr, size_t old, size_t size) {
    Budget *b = (Budget *)ud;
    if (!ptr) old = 0;
    if (size > old && (b->used >= b->limit || size - old > b->limit - b->used)) {
        b->failure = MEMORY;
        return NULL;
    }
    void *next = b->alloc(b->owner, ptr, old, size);
    if (next || !size) b->used = (b->used >= old ? b->used - old : 0) + size;
    return next;
}

static void count_hook(State *L, void *debug) {
    (void)debug;
    void *ud;
    lua_getallocf(L, &ud);
    Budget *b = (Budget *)ud;
    b->left -= INTERVAL;
    if (b->left <= 0) b->failure = INSTRUCTIONS;
    else if (now_ms() >= b->until) b->failure = TIME;
    if (b->failure) luaL_error(L, "reward budget exceeded");
}

static int execute(State *L) {
    Budget *b = (Budget *)lua_touserdata(L, 1);
    if (b->source) {
        if (luaL_loadbuffer(L, b->source, (size_t)b->size, "@Reward") != 0) {
            if (!b->failure) b->failure = INVALID;
            return 0;
        }
        lua_call(L, 0, 0);
        return 0;
    }
    lua_getfield(L, GLOBALS, b->module);
    if (lua_type(L, -1) != TABLE) { b->failure = MISSING; return 0; }
    lua_getfield(L, -1, b->method);
    if (lua_type(L, -1) != FUNCTION) { b->failure = MISSING; return 0; }
    if (b->result) {
        lua_pushnumber(L, b->arg);
        lua_call(L, 1, 1);
        if (lua_type(L, -1) != NUMBER) { b->failure = BAD_RESULT; return 0; }
        *b->result = lua_tonumber(L, -1);
    }
    return 0;
}

API State *gg_reward_open(void) {
    State *L = luaL_newstate();
    /* LUAJIT_MODE_ENGINE | LUAJIT_MODE_OFF. Count hooks must see every loop. */
    if (L && !luaJIT_setmode(L, 0, 0)) { lua_close(L); return NULL; }
    return L;
}
API void gg_reward_close(State *L) { if (L) lua_close(L); }

/* Single owner, no reentrancy. Reject bytecode and restore LuaJIT's allocator
 * before returning, including on syntax error, quota failure and OOM. */
API int gg_reward_run(State *L, const char *source, int size, const char *module,
                     const char *method, double arg, double *result,
                     int instructions, int millis, int bytes) {
    if (!L || instructions < INTERVAL || millis < 1 || bytes <= 0 ||
        (source ? (size <= 0 || size > 262144 || source[0] == 27) : (!module || !method))) return INVALID;
    Budget b;
    b.source = source; b.size = size; b.module = module; b.method = method;
    b.arg = arg; b.result = result; b.left = instructions; b.failure = OK;
    b.until = now_ms() + (uint64_t)millis;
    b.limit = (size_t)bytes;
    b.used = (size_t)lua_gc(L, 3, 0) * 1024 + (size_t)lua_gc(L, 4, 0);
    if (b.used >= b.limit) return MEMORY;
    b.alloc = lua_getallocf(L, &b.owner);
    lua_setallocf(L, bounded_alloc, &b);
    int armed = lua_sethook(L, count_hook, MASK_COUNT, INTERVAL);
    int status = armed ? lua_cpcall(L, execute, &b) : -1;
    lua_sethook(L, NULL, 0, 0);
    lua_setallocf(L, b.alloc, b.owner);
    lua_settop(L, 0);
    if (b.failure) return b.failure;
    if (status) return INVALID;
    return now_ms() >= b.until ? TIME : OK;
}
