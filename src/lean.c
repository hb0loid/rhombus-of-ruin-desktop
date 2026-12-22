// Head lean for "Psychonauts in the Rhombus of Ruin" desktop mod (UE 4.12.5, Steam build 10833373).
// Loaded as version.dll next to the game exe. Moves the pawn's camera component, which the game
// itself treats as the player's head (view AND eye-position checks such as the periscope).
#include <windows.h>
#include <stdio.h>
#include <math.h>
#include <string.h>
#define F(n) __pragma(comment(linker, "/export:" #n "=C:\\Windows\\System32\\version." #n))
F(GetFileVersionInfoA) F(GetFileVersionInfoByHandle) F(GetFileVersionInfoExA) F(GetFileVersionInfoExW)
F(GetFileVersionInfoSizeA) F(GetFileVersionInfoSizeExA) F(GetFileVersionInfoSizeExW) F(GetFileVersionInfoSizeW)
F(GetFileVersionInfoW) F(VerFindFileA) F(VerFindFileW) F(VerInstallFileA) F(VerInstallFileW)
F(VerLanguageNameA) F(VerLanguageNameW) F(VerQueryValueA) F(VerQueryValueW)

typedef unsigned char u8;
typedef struct { float x, y, z; } Vec;
typedef void (*UpdateRotationFn)(u8 *pc, float dt);
typedef void (*SetRelLocFn)(u8 *comp, const Vec *loc, u8 sweep, void *hit, u8 teleport);

enum { RVA_UPDATE_ROT = 0x109e130, RVA_SET_REL_LOC = 0xe12280, RVA_CHAR_INIT = 0x165880,
       OFF_PAWN = 0x388, OFF_CAMERA = 0x898, OFF_REL_LOC = 0x1a0, OFF_REL_ROT = 0x1ac };
static const DWORD SLOTS[2] = { 0x20bc408, 0x2176028 };
static const u8 SIG_ROT[6] = { 0x48,0x89,0x5c,0x24,0x08,0x57 }, SIG_LOC[10] = { 0x48,0x89,0x5c,0x24,0x08,0x48,0x89,0x74,0x24,0x10 };

static u8 *g_base; static UpdateRotationFn g_orig; static SetRelLocFn g_setLoc;
static wchar_t g_ini[MAX_PATH], g_log[MAX_PATH];
static int kF, kB, kL, kR, kU, kD; static float dF, dB, dS, dU, dD, g_speed;
static u8 *g_cam, *g_okVt; static Vec g_baseLoc, g_last, g_lean;

static void logf_(const char *fmt, ...) {
    FILE *f = _wfopen(g_log, L"a"); if (!f) return;
    va_list a; va_start(a, fmt); vfprintf(f, fmt, a); va_end(a); fputc('\n', f); fclose(f);
}
static int geti(const wchar_t *k, int d) { return (int)GetPrivateProfileIntW(L"Lean", k, d, g_ini); }
static int down(int vk) { return vk && (GetAsyncKeyState(vk) & 0x8000); }
static int focused(void) { DWORD p = 0; GetWindowThreadProcessId(GetForegroundWindow(), &p); return p == GetCurrentProcessId(); }

static int isGameCharacter(u8 *pawn) {           // only the game's own character class has a camera at 0x898
    u8 **vt = *(u8 ***)pawn; int i;
    if ((u8 *)vt == g_okVt) return 1;
    if ((u8 *)vt < g_base + 0x1cc0000 || (u8 *)vt > g_base + 0x2600000) return 0;
    for (i = 0; i < 256; i++) if (vt[i] == g_base + RVA_CHAR_INIT) { g_okVt = (u8 *)vt; return 1; }
    return 0;
}
// Gamepad: the left stick moves the camera, RB and LB raise and lower it, a press on the left stick brings it back.
typedef struct { DWORD packet; WORD buttons; u8 lt, rt; short lx, ly, rx, ry; } PadState;
static int pad(PadState *out) {
    static DWORD (WINAPI *get)(DWORD, PadState *); static int user = -1, tried; static DWORD next; DWORD now = GetTickCount(); int i; HMODULE h;
    if (!tried) { tried = 1; h = GetModuleHandleW(L"XINPUT1_3.dll"); if (!h) h = LoadLibraryW(L"xinput1_4.dll"); if (h) get = (void *)GetProcAddress(h, "XInputGetState"); }
    if (!get) return 0;
    if (user >= 0) { if (!get(user, out)) return 1; user = -1; }
    if ((int)(now - next) < 0) return 0;                             // asking for a missing gamepad is slow: every 2 s
    for (next = now + 2000, i = 0; i < 4; i++) if (!get(i, out)) { user = i; logf_("gamepad %d", i + 1); return 1; }
    return 0;
}
static float stick(short v) { float a = fabsf((float)v) / 32767, d = 0.24f; if (a < d) return 0; a = (a - d) / (1 - d); if (a > 1) a = 1; return v < 0 ? -a : a; }
// Free=1: the keys fly the camera around the character's place (W goes where you look) and it stays where you
// left it, within Range cm. Home key, a jump to another place or another character bring it back.
static int g_free, kH, paused(void); static float g_move, g_range; static Vec g_free3, g_prevW;
static void freeMove(u8 *cam, float dt, Vec *t) {
    const float *rot = (float *)(cam + OFF_REL_ROT); const Vec *w = (Vec *)(cam + 0x160); Vec o = g_free3; float f = 0, r = 0, u = 0, l, k = 0.01745329252f, cp, sp, cy, sy;
    if (fabsf(w->x-g_prevW.x) + fabsf(w->y-g_prevW.y) + fabsf(w->z-g_prevW.z) > 120) { o.x = o.y = o.z = 0; g_lean = o; }
    g_prevW = *w;
    if (focused() && !paused()) {
        if (down(kF)) f += 1; if (down(kB)) f -= 1; if (down(kR)) r += 1; if (down(kL)) r -= 1; if (down(kU)) u += 1; if (down(kD)) u -= 1;
        PadState g; int home = down(kH);
        if (pad(&g)) { f += stick(g.ly); r += stick(g.lx); if (g.buttons & 0x200) u += 1; if (g.buttons & 0x100) u -= 1; if (g.buttons & 0x40) home = 1; }
        if (home) o.x = o.y = o.z = 0;
    }
    l = sqrtf(f*f + r*r + u*u);
    if (l > 0 && dt > 0) {
        l = g_move * (dt > 0.1f ? 0.1f : dt) / (l > 1 ? l : 1); f *= l; r *= l; u *= l;
        cp = cosf(rot[0]*k); sp = sinf(rot[0]*k); cy = cosf(rot[1]*k); sy = sinf(rot[1]*k);
        o.x += f*cp*cy - r*sy; o.y += f*cp*sy + r*cy; o.z += f*sp + u;
        l = sqrtf(o.x*o.x + o.y*o.y + o.z*o.z); if (l > g_range) { l = g_range / l; o.x *= l; o.y *= l; o.z *= l; }
        if (o.z < -0.6f*g_range) o.z = -0.6f*g_range;
    }
    g_free3 = *t = o;
}
// Only=1: the camera moves in one scene only, while the player sits in the guard at the submarine periscope. The game
// keeps the character the player looks out of in the clairvoyance component (pawn+0x810, +0x160).
enum { RVA_FNAME = 0x2d7b30, RVA_IS_VALID = 0x38b630, OFF_CLAIR = 0x810, OFF_MOUNTED = 0x160, OFF_NAME = 0x18 };
static int g_only;
static int atPeriscope(u8 *pawn) {
    static int name[2], was = -1; u8 *c = *(u8 **)(pawn + OFF_CLAIR), *a = c ? *(u8 **)(c + OFF_MOUNTED) : NULL; int on;
    if (!name[0]) ((void *(*)(int *, const wchar_t *, int))(g_base + RVA_FNAME))(name, L"GuardAtperiscope", 1);
    on = a && ((u8 (*)(u8 *))(g_base + RVA_IS_VALID))(a) && *(int *)(a + OFF_NAME) == name[0] && *(int *)(a + OFF_NAME + 4) == name[1];
    if (on != was) { was = on; logf_("periscope: camera %s", on ? "on" : "off"); }
    return on;
}
static void lean(u8 *pc, float dt) {
    u8 *pawn = *(u8 **)(pc + OFF_PAWN), *cam; Vec cur, t = {0,0,0}, n; float f = 0, r = 0, u = 0, a, yaw; static u8 hit[512];
    if (!pawn || !isGameCharacter(pawn) || !(cam = *(u8 **)(pawn + OFF_CAMERA))) { g_cam = 0; return; }
    cur = *(Vec *)(cam + OFF_REL_LOC);
    if (cam != g_cam) {
        g_cam = cam; g_baseLoc = g_last = cur; g_lean = g_free3 = t; g_prevW = *(Vec *)(cam + 0x160);
        logf_("camera %p base %.2f %.2f %.2f", cam, cur.x, cur.y, cur.z);
    } else if (fabsf(cur.x-g_last.x) + fabsf(cur.y-g_last.y) + fabsf(cur.z-g_last.z) > 0.05f) g_baseLoc = cur; // game moved it
    if (g_only && !atPeriscope(pawn)) g_lean = g_free3 = t;          // t is zero: the game's own view, at once (it is another character)
    else if (g_free) freeMove(cam, dt, &t);
    else if (focused()) {
        if (down(kF)) f += dF; if (down(kB)) f -= dB;
        if (down(kR)) r += dS; if (down(kL)) r -= dS;
        if (down(kU)) u += dU; if (down(kD)) u -= dD;
    }
    yaw = ((float *)(cam + OFF_REL_ROT))[1] * 0.01745329252f;
    if (!g_free) { t.x = f * cosf(yaw) - r * sinf(yaw); t.y = f * sinf(yaw) + r * cosf(yaw); t.z = u; }
    if (!(dt > 0)) dt = 0; if (dt > 0.1f) dt = 0.1f;
    a = 1.0f - expf(-g_speed * dt);
    g_lean.x += (t.x-g_lean.x)*a; g_lean.y += (t.y-g_lean.y)*a; g_lean.z += (t.z-g_lean.z)*a;
    if (fabsf(g_lean.x-t.x) + fabsf(g_lean.y-t.y) + fabsf(g_lean.z-t.z) < 0.02f) g_lean = t;
    n.x = g_baseLoc.x+g_lean.x; n.y = g_baseLoc.y+g_lean.y; n.z = g_baseLoc.z+g_lean.z;
    if (n.x != cur.x || n.y != cur.y || n.z != cur.z) g_setLoc(cam, &n, 0, hit, 0);
    g_last = *(Vec *)(cam + OFF_REL_LOC);
}
static int g_fpsLog;
static void fps(void) {                          // [Debug] Fps=1: average frame rate every 10 s
    static LARGE_INTEGER f, t0; static int n; LARGE_INTEGER t; double s;
    QueryPerformanceCounter(&t); if (!f.QuadPart) { QueryPerformanceFrequency(&f); t0 = t; return; }
    n++; s = (double)(t.QuadPart - t0.QuadPart) / f.QuadPart;
    if (s >= 10) { logf_("fps %.1f%s", n / s, focused() ? "" : " (in background)"); n = 0; t0 = t; }
}

// ---- Static subtitles -----------------------------------------------------------------------
// The game hangs every line in the world near where the player was looking and moves it when the
// player turns away by more than 45 degrees. With [Subtitles] Static=1 lines are pinned to the
// bottom of the screen instead. Two game functions are wrapped by redirecting their call sites:
// "place" (chooses the world position) and "tick" (sizes, turns and fades one line every frame).
enum { RVA_SUB_PLACE = 0x14c2a0, RVA_SUB_TICK = 0x161370, RVA_WEAK_VALID = 0x39b9c0, RVA_WEAK_GET = 0x398ea0,
       RVA_SET_WORLD_QUAT = 0xe1a450, RVA_SET_WORLD_LOC = 0xe19df0, RVA_ROT_TO_QUAT = 0x27e390,
       OFF_CTRL_ROT = 0x3b0, OFF_CAM_MGR = 0x418, OFF_CAM_FOV = 0x240, OFF_W_QUAT = 0x150, OFF_W_LOC = 0x160, OFF_W_SCALE = 0x170,
       OFF_ENTRY_POS = 0x24, OFF_LOC_TEXT = 0x190, OFF_LOC_BACK = 0x198, OFF_LOC_SHOWN = 0x180, OFF_PAWN_SHOW = 0x9b5 };
static const DWORD PLACE_CALLS[3] = { 0x16116d, 0x16144d, 0x1614cf }, TICK_CALLS[2] = { 0x16130c, 0x1734d6 };
typedef void (*PlaceFn)(u8 *pawn, u8 *locator, u8 *entry, u8 first);
typedef void (*TickFn)(u8 *pawn, float dt, u8 *entry);
typedef void (*SetWorldFn)(u8 *comp, const void *v, u8 sweep, void *hit, u8 teleport);
static int g_static, g_subLog; static float g_subBottom, g_subSize, g_subDist;
static unsigned g_frame; static u8 *g_pc; static Vec g_prevCtrl;     // Vec used as pitch, yaw, roll
static struct { u8 *loc; float h; } g_stack[8]; static int g_nStack; static unsigned g_stackFrame;

static void axes(const Vec *r, Vec *f, Vec *u) {                      // Unreal rotator -> forward, up
    float k = 0.01745329252f, sp = sinf(r->x*k), cp = cosf(r->x*k), sy = sinf(r->y*k), cy = cosf(r->y*k), sr = sinf(r->z*k), cr = cosf(r->z*k);
    f->x = cp*cy; f->y = cp*sy; f->z = sp;
    u->x = -(cr*sp*cy + sr*sy); u->y = cy*sr - cr*sp*sy; u->z = cr*cp;
}
static float dot(const Vec *a, const Vec *b) { return a->x*b->x + a->y*b->y + a->z*b->z; }
static void quatRot(const float *q, Vec *r) {                         // Unreal FQuat::Rotator
    float x = q[0], y = q[1], z = q[2], w = q[3], s = z*x - w*y, k = 57.29577951f;
    r->y = atan2f(2*(w*z + x*y), 1 - 2*(y*y + z*z)) * k;
    if (s < -0.4999995f) { r->x = -90; r->z = -r->y - 2*atan2f(x, w)*k; }
    else if (s > 0.4999995f) { r->x = 90; r->z = r->y - 2*atan2f(x, w)*k; }
    else { r->x = asinf(2*s) * k; r->z = atan2f(-2*(w*x + y*z), 1 - 2*(x*x + y*y)) * k; }
}
// During the tick the camera component still has part of its angles (pitch) from the previous frame.
// If it follows the controller, take the controller's new angles, which the frame will be drawn with.
static float turn(float a, float b) { return fabsf(remainderf(a - b, 360)); }
static float least(float a, float b) { return a < b ? a : b; }
static void viewRot(u8 *cam, Vec *rot) {
    const Vec *n, *o = &g_prevCtrl; quatRot((float *)(cam + OFF_W_QUAT), rot);
    if (!g_pc) return;
    n = (const Vec *)(g_pc + OFF_CTRL_ROT);
    if (least(turn(rot->x, n->x), turn(rot->x, o->x)) < 0.2f && least(turn(rot->y, n->y), turn(rot->y, o->y)) < 0.2f) { rot->x = n->x; rot->y = n->y; }
}
static float tanHalfV(u8 *cam) {
    float fov = *(float *)(cam + OFF_CAM_FOV); RECT r; HWND w = GetActiveWindow(); static float aspect = 9.0f / 16.0f;
    if (!(fov > 5 && fov < 170)) fov = 90;
    if (w && GetClientRect(w, &r) && r.right > 0 && r.bottom > 0) aspect = (float)r.bottom / r.right;
    return tanf(fov * 0.5f * 0.01745329252f) * aspect;
}

// Lines are drawn with the game's own HUD canvas, on top of the finished picture, so motion blur and
// temporal smoothing do not touch them. The 3D text and its plate are parked behind the camera.
enum { RVA_SUB_SETTEXT = 0x1533e0, RVA_HUD_RECT = 0xee3140, RVA_HUD_TEXT = 0xee34c0, RVA_HUD_SIZE = 0xef4360,
       OFF_HUD = 0x410, SLOT_POSTRENDER = 0x600 / 8, SLOT_GETWORLD = 0x108 / 8, OFF_WORLD_GI = 0x120, OFF_GI_PAUSED = 0x180, RVA_GI_SETPAUSED = 0x16f170, RVA_SET_GAME_PAUSED = 0xec5d90, OFF_HUD_CANVAS = 0x3d8, OFF_CLIP = 0x30, OFF_FONT = 0x5e0, OFF_COLOR = 0x5ec,
       OFF_TEXT = 0x5c0, OFF_HADJ = 0x600, OFF_VADJ = 0x604, OFF_FONT_KERNING = 0x6c,   // the game packs this font by -20 units
       OFF_ENTRY_FADE = 0x30, OFF_PAWN_FADE = 0x9d4, MAXT = 600, MAXL = 6 };
static const DWORD SETTEXT_CALLS[1] = { 0x1610ff };
typedef struct { wchar_t *s; int num, max; } FStr;
typedef struct { float r, g, b, a; } Lin;
typedef struct { u8 *comp; void *font; float clipX, w[MAXL], h, hadj, vadj; int len[MAXL], from[MAXL], n; wchar_t t[MAXT]; } Line;
static Line g_text[16]; static int g_nextText;                        // last strings given to subtitle components
static struct { Line *t; u8 *comp; float alpha; } g_draw[8]; static int g_nDraw; static unsigned g_drawFrame, g_hudFrame;
static struct { void **vt; void (*orig)(u8 *); } g_hudVt[4]; static float g_line;

static int subSetText(u8 *comp, FStr *str, float ratio) {
    int i, n = 0; Line *l = NULL; const wchar_t *c = str->num > 1 ? str->s : L"";
    for (i = 0; i < 16; i++) if (g_text[i].comp == comp) l = &g_text[i];
    if (!l) { l = &g_text[g_nextText]; g_nextText = (g_nextText + 1) % 16; }
    while (*c && n < MAXT - 1) {                                       // one line, single spaces
        if (!_wcsnicmp(c, L"<br>", 4)) { c += 3; if (n && l->t[n-1] != L' ') l->t[n++] = L' '; }
        else if (*c <= L' ') { if (n && l->t[n-1] != L' ') l->t[n++] = L' '; }
        else l->t[n++] = *c;
        c++;
    }
    while (n && l->t[n-1] == L' ') n--;
    l->t[n] = 0; l->comp = comp; l->n = 0; l->font = NULL;
    if (g_subLog) logf_("t%lu line set: %d chars", GetTickCount(), n);
    return ((int (*)(u8 *, FStr *, float))(g_base + RVA_SUB_SETTEXT))(comp, str, ratio);
}
static float textWidth(u8 *hud, const wchar_t *s, int len, void *font, float *h, float hadj) {
    wchar_t b[MAXT]; FStr f; float w = 0; memcpy(b, s, len * sizeof *b); b[len] = 0; f.s = b; f.num = f.max = len + 1;
    ((void (*)(u8 *, FStr *, float *, float *, void *, float))(g_base + RVA_HUD_SIZE))(hud, &f, &w, h, font, 1.0f);
    return w + hadj * (len - 1);
}
// Take the rows exactly as the game broke them (component text, rows separated by <br> or a newline).
static int gameRows(u8 *comp, Line *l) {
    void ***data = *(void ****)(comp + OFF_TEXT); FStr *str; const wchar_t *c; int n = 0, at = 0, brk;
    if (!data || (u8 *)(*data)[1] < g_base || (u8 *)(*data)[1] > g_base + 0x1cc0000) return 0;
    str = ((FStr *(*)(void *))(*data)[1])(data);                       // ITextData::GetDisplayString
    if (!str || str->num < 2 || str->num > 2 * MAXT) return 0;
    l->from[0] = 0;
    for (c = str->s; *c; c++) {
        brk = !_wcsnicmp(c, L"<br>", 4) ? 4 : *c == L'\n' ? 1 : 0;
        if (brk || *c <= L' ') {
            while (l->t[at] == L' ') at++;
            if (brk) {
                if (at > l->from[n]) { if (n + 1 >= MAXL) return 0; l->from[++n] = at; }
                c += brk - 1;
            }
        } else if (l->t[at] == *c) at++; else return 0;                // not the same text
    }
    if (l->t[at]) return 0;
    if (at > l->from[n]) n++;
    for (brk = 0; brk < n; brk++) {
        l->len[brk] = (brk + 1 < n ? l->from[brk+1] : at) - l->from[brk];
        while (l->len[brk] && l->t[l->from[brk] + l->len[brk] - 1] == L' ') l->len[brk]--;
    }
    return l->n = n;
}
static void wrap(u8 *hud, u8 *comp, Line *l, void *font, float clipX, float clipY) {
    int len = (int)wcslen(l->t), at = 0, e, best; float h = 0, k, w, total, limit;
    l->font = font; l->clipX = clipX; l->n = 0; if (!len) return;
    total = textWidth(hud, l->t, len, font, &h, l->hadj); l->h = h; if (!(h + l->vadj > 1)) return;
    k = clipY * g_line / (h + l->vadj); limit = clipX * 0.56f / k;
    if (gameRows(comp, l)) {
        for (e = 0; e < l->n; e++) l->w[e] = textWidth(hud, l->t + l->from[e], l->len[e], font, &h, l->hadj);
        if (g_subLog) logf_("line drawn: %d game rows, scale %.3f, colour %d %d %d", l->n, k, comp[OFF_COLOR+2], comp[OFF_COLOR+1], comp[OFF_COLOR]);
        return;
    }
    // otherwise break it here: rows up to 56% of the screen width
    if (total > limit) { float parts = ceilf(total / limit); w = total / parts * 1.12f; if (w < limit) limit = w; }   // of similar length
    while (at < len && l->n < MAXL) {
        for (best = 0, e = at + 1; e <= len; e++) if (e == len || l->t[e] == L' ') {
            if (best && l->n < MAXL - 1 && textWidth(hud, l->t + at, e - at, font, &h, l->hadj) > limit) break;
            best = e;
        }
        l->from[l->n] = at; l->len[l->n] = best - at; l->w[l->n] = textWidth(hud, l->t + at, best - at, font, &h, l->hadj); l->n++;
        at = best; while (l->t[at] == L' ') at++;
    }
    if (g_subLog) logf_("line drawn: %d rows, font height %.1f, total width %.0f, limit %.0f, scale %.3f, adj %.1f %.1f", l->n, l->h, total, limit, k, l->hadj, l->vadj);
}
static void rect(u8 *hud, const Lin *c, float x, float y, float w, float h) {
    ((void (*)(u8 *, const Lin *, float, float, float, float))(g_base + RVA_HUD_RECT))(hud, c, x, y, w, h);
}
static void plate(u8 *hud, const Lin *c, float x, float y, float w, float h) {   // corners as on the game's own plate
    float rx = w * 0.042f; int i, n = (int)(h * 0.065f + 0.5f);
    for (i = 0; i < n; i++) {
        float d = (n - i - 0.5f) / n, in = floorf(rx * (1 - sqrtf(1 - d * d)) + 0.5f);
        rect(hud, c, x + in, y + i, w - 2*in, 1); rect(hud, c, x + in, y + h - 1 - i, w - 2*in, 1);
    }
    rect(hud, c, x, y + n, w, h - 2*n);
}
static float toScreen(u8 v) { return powf(v / 255.0f, 1 / 2.2f); }     // the game stores linear colours
// Word by word: the canvas does not pack a letter before a space, the game's 3D text does. Four faint
// passes shifted by a fraction of a pixel smooth the hard edges the canvas gives to this font.
static void drawRow(u8 *hud, Line *l, int row, void *font, const Lin *col, float x, float y, float k) {
    static const float SX[4] = {-0.375f, 0.125f, 0.375f, -0.125f}, SY[4] = {-0.125f, -0.375f, 0.125f, 0.375f};
    const wchar_t *t = l->t + l->from[row]; int len = l->len[row], a = 0, e, i, *kern = (int *)((u8 *)font + OFF_FONT_KERNING), was = *kern; wchar_t b[MAXT]; FStr f; Lin c = *col; float h;
    c.a *= 0.55f; f.s = b;
    while (a < len) {
        for (e = a; e < len && t[e] != L' '; e++);
        memcpy(b, t + a, (e - a) * sizeof *b); b[e - a] = 0; f.num = f.max = e - a + 1;
        *kern = was + (int)l->hadj;
        for (i = 0; i < 4 && e > a; i++) ((void (*)(u8 *, FStr *, const Lin *, float, float, void *, float, u8))(g_base + RVA_HUD_TEXT))
            (hud, &f, &c, x + SX[i], y + SY[i], font, k, 0);
        *kern = was;
        if (e < len) x += (textWidth(hud, t + a, e - a + 1, font, &h, l->hadj) + l->hadj) * k;
        a = e + 1;
    }
}
// The game's own pause flag: world -> game instance -> IsDFGamePaused.
static int paused(void) {
    u8 *w, *gi; if (!g_pc) return 0;
    w = (*(u8 *(***)(void *))g_pc)[SLOT_GETWORLD](g_pc); gi = w ? *(u8 **)(w + OFF_WORLD_GI) : NULL;
    return gi && gi[OFF_GI_PAUSED];
}
// Places on the screen. The game shows the next line a little before it removes the previous one, so a new
// line first waits for the old one to go (up to g_hold ms). If both really last, the new one goes above, and
// a line never moves while it is on the screen.
static struct { u8 *comp; DWORD born; int on; unsigned seen; float bottom, h, alpha; } g_slot[8]; static unsigned g_hudN; static float g_slotY; static int g_hold;
static int slotFor(u8 *comp) {
    int i, f = -1;
    for (i = 0; i < 8; i++) { if (g_slot[i].comp == comp) return i; if (!g_slot[i].comp) f = i; }
    if (f >= 0) { g_slot[f].comp = comp; g_slot[f].born = GetTickCount(); g_slot[f].on = 0; if (g_subLog) logf_("t%lu line %d starts", GetTickCount(), f); }
    return f;
}
static void slotsEnd(void) {                                           // free the places of the lines that are gone
    int i; for (i = 0; i < 8; i++) if (g_slot[i].comp && g_slot[i].seen != g_hudN) { if (g_subLog) logf_("t%lu line %d ends, opacity %.2f", GetTickCount(), i, g_slot[i].alpha); g_slot[i].comp = NULL; }
}
static int slotPlace(int s, float base, float h, float gap) {          // 0 = still waiting
    int i, again, busy = 0; float b = base;
    g_slot[s].h = h; if (g_slot[s].on) return 1;
    for (i = 0; i < 8; i++) if (i != s && g_slot[i].comp && g_slot[i].on) busy = 1;
    if (busy && GetTickCount() - g_slot[s].born < (DWORD)g_hold) return 0;
    do for (again = i = 0; i < 8; i++) if (i != s && g_slot[i].comp && g_slot[i].on && b > g_slot[i].bottom - g_slot[i].h - gap + 0.5f && b - h - gap < g_slot[i].bottom - 0.5f) { b = g_slot[i].bottom - g_slot[i].h - gap; again = 1; } while (again);
    g_slot[s].bottom = b; g_slot[s].on = 1;
    if (g_subLog) logf_("t%lu line %d shown after %lu ms, %.0f above the base", GetTickCount(), s, GetTickCount() - g_slot[s].born, base - b);
    return 1;
}
static void hudHook(u8 *hud) {
    int i, j; u8 *canvas; void (*orig)(u8 *) = NULL;
    for (i = 0; i < 4; i++) if (g_hudVt[i].vt == *(void ***)hud) orig = g_hudVt[i].orig;
    if (orig) orig(hud);
    canvas = *(u8 **)(hud + OFF_HUD_CANVAS); if (!canvas) return;
    if (!g_hudFrame) logf_("subtitles: drawn on the HUD, %.0fx%.0f", ((float *)(canvas + OFF_CLIP))[0], ((float *)(canvas + OFF_CLIP))[1]);
    g_hudFrame = g_frame;
    if (g_subLog == 2 && g_nDraw) g_drawFrame = g_frame;              // [Debug] Subtitles=2: keep the last line on screen
    if (paused()) return;                                              // the pause menu is a room of its own
    g_hudN++;
    if (g_drawFrame == g_frame) {
        float X = ((float *)(canvas + OFF_CLIP))[0], Y = ((float *)(canvas + OFF_CLIP))[1], base = floorf(Y * (1 - g_subBottom));
        if (g_slotY != Y) { memset(g_slot, 0, sizeof g_slot); g_slotY = Y; }
        for (i = 0; i < g_nDraw; i++) if ((j = slotFor(g_draw[i].comp)) >= 0) { g_slot[j].seen = g_hudN; g_slot[j].alpha = g_draw[i].alpha; }
        slotsEnd();
        for (i = 0; i < g_nDraw; i++) {
            Line *l = g_draw[i].t; u8 *c = g_draw[i].comp, *rgb = c + OFF_COLOR; void *font = *(void **)(c + OFF_FONT);
            float k, lh, w = 0, x, y, h; Lin back = {0,0,0,0}, col;
            if (l->comp != c || !font || !(X > 0 && Y > 0)) continue;
            if (l->font != font || l->clipX != X) { l->hadj = *(float *)(c + OFF_HADJ); l->vadj = *(float *)(c + OFF_VADJ); wrap(hud, c, l, font, X, Y); }
            if (!l->n) continue;
            lh = Y * g_line; k = lh / (l->h + l->vadj);
            for (j = 0; j < l->n; j++) if (l->w[j] > w) w = l->w[j];
            w = floorf(w * k * 1.1f + 0.5f); h = floorf(lh * 1.08f * (l->n + 0.5f) + 0.5f); x = floorf((X - w) * 0.5f);
            if ((j = slotFor(c)) < 0 || !slotPlace(j, base, h, floorf(lh * 0.25f))) continue;
            y = g_slot[j].bottom - h;
            back.a = 0.985f * g_draw[i].alpha; plate(hud, &back, x, y, w, h);
            col.r = toScreen(rgb[2]); col.g = toScreen(rgb[1]); col.b = toScreen(rgb[0]);
            col.a = g_draw[i].alpha;
            for (j = 0; j < l->n; j++) drawRow(hud, l, j, font, &col, floorf((X - l->w[j] * k) * 0.5f), floorf(y + lh * (0.32f + j) + 0.5f), k);
        }
    } else slotsEnd();
}
static void hookHud(u8 *pc) {
    u8 *hud = *(u8 **)(pc + OFF_HUD); void **vt; int i; DWORD old;
    if (!g_static || !hud) return;
    vt = *(void ***)hud; if (vt[SLOT_POSTRENDER] == (void *)hudHook) return;
    if ((u8 *)vt < g_base || (u8 *)vt[SLOT_POSTRENDER] < g_base || (u8 *)vt[SLOT_POSTRENDER] > g_base + 0x1cc0000) return;
    for (i = 0; i < 4 && g_hudVt[i].vt; i++); if (i == 4) return;
    g_hudVt[i].orig = (void (*)(u8 *))vt[SLOT_POSTRENDER]; g_hudVt[i].vt = vt;
    if (!VirtualProtect(vt + SLOT_POSTRENDER, 8, PAGE_READWRITE, &old)) { g_hudVt[i].vt = NULL; return; }
    vt[SLOT_POSTRENDER] = (void *)hudHook; VirtualProtect(vt + SLOT_POSTRENDER, 8, old, &old);
}
static int subDraw(u8 *pawn, u8 *comp, u8 *entry) {                    // queue for this frame's HUD; 0 = no HUD, stay in 3D
    int i; Line *l = NULL; float full = *(float *)(pawn + OFF_PAWN_FADE), a = full > 0.01f ? *(float *)(entry + OFF_ENTRY_FADE) / full : 1;
    if (!g_hudFrame || g_frame - g_hudFrame > 3) return 0;
    for (i = 0; i < 16; i++) if (g_text[i].comp == comp) l = &g_text[i];
    if (!l) return 0;
    if (g_drawFrame != g_frame) { g_drawFrame = g_frame; g_nDraw = 0; }
    for (i = 0; i < g_nDraw; i++) if (g_draw[i].comp == comp) return 1;
    if (g_nDraw < 8) {
        g_draw[i].t = l; g_draw[i].comp = comp; g_draw[i].alpha = a < 0 ? 0 : a > 1 ? 1 : a;
        g_nDraw++;
    }
    return 1;
}
static u8 *subCam(u8 *pawn) { return g_static && g_pc && *(u8 **)(g_pc + OFF_PAWN) == pawn && isGameCharacter(pawn) ? *(u8 **)(pawn + OFF_CAMERA) : NULL; }
static void subPlace(u8 *pawn, u8 *locator, u8 *entry, u8 first) {
    u8 *cam = subCam(pawn); Vec r, f, u, *p = (Vec *)(entry + OFF_ENTRY_POS), *c;
    if (!cam) { ((PlaceFn)(g_base + RVA_SUB_PLACE))(pawn, locator, entry, first); return; }
    viewRot(cam, &r); axes(&r, &f, &u); c = (Vec *)(cam + OFF_W_LOC);  // the game sizes the text by this distance
    p->x = c->x + f.x*g_subDist*g_subSize; p->y = c->y + f.y*g_subDist*g_subSize; p->z = c->z + f.z*g_subDist*g_subSize;
}
static void subTick(u8 *pawn, float dt, u8 *entry) {
    u8 *cam, *loc, *part[2]; Vec r, f, u, t, p, *c; float h, y, below = 0; int i; __declspec(align(16)) float q[4];
    ((TickFn)(g_base + RVA_SUB_TICK))(pawn, dt, entry);
    if (!(cam = subCam(pawn)) || !((u8 (*)(u8 *))(g_base + RVA_WEAK_VALID))(entry)) return;
    loc = ((u8 *(*)(u8 *))(g_base + RVA_WEAK_GET))(entry);
    if (!loc || !pawn[OFF_PAWN_SHOW] || !loc[OFF_LOC_SHOWN]) return;
    part[0] = *(u8 **)(loc + OFF_LOC_TEXT); part[1] = *(u8 **)(loc + OFF_LOC_BACK);
    if (!part[0] || !part[1]) return;
    if (subDraw(pawn, part[0], entry)) {
        viewRot(cam, &r); axes(&r, &f, &u); c = (Vec *)(cam + OFF_W_LOC);
        p.x = c->x - f.x*300; p.y = c->y - f.y*300; p.z = c->z - f.z*300;
        for (i = 0; i < 2; i++) ((SetWorldFn)(g_base + RVA_SET_WORLD_LOC))(part[i], &p, 0, NULL, 0);
        return;
    }
    h = *(float *)(part[1] + OFF_W_SCALE + 8); if (!(h > 0 && h < g_subDist * 4)) h = 0;   // block height
    if (g_stackFrame != g_frame) { g_stackFrame = g_frame; g_nStack = 0; }                 // several speakers at once: stack them
    for (i = 0; i < g_nStack && g_stack[i].loc != loc; i++) below += g_stack[i].h * 1.08f;
    if (i == g_nStack && i < 8) { g_stack[i].loc = loc; g_stack[i].h = h; g_nStack++; }
    viewRot(cam, &r); axes(&r, &f, &u); c = (Vec *)(cam + OFF_W_LOC);
    y = -g_subDist * tanHalfV(cam) * (1 - 2*g_subBottom) + below + h * 0.5f;
    p.x = c->x + f.x*g_subDist + u.x*y; p.y = c->y + f.y*g_subDist + u.y*y; p.z = c->z + f.z*g_subDist + u.z*y;
    t.x = -r.x; t.y = r.y + 180; t.z = -r.z;                          // face the camera, flat to the screen
    ((void (*)(const Vec *, float *))(g_base + RVA_ROT_TO_QUAT))(&t, q);
    for (i = 0; i < 2; i++) {
        ((SetWorldFn)(g_base + RVA_SET_WORLD_QUAT))(part[i], q, 0, NULL, 0);
        ((SetWorldFn)(g_base + RVA_SET_WORLD_LOC))(part[i], &p, 0, NULL, 0);
    }
    if (g_subLog) {
        static Vec used; static unsigned uf; static float worst, moved; static int cnt; static DWORD last; DWORD now = GetTickCount(); u8 *m = *(u8 **)(g_pc + OFF_CAM_MGR);
        if (m && uf == g_frame - 1) {
            float *v = (float *)(m + 0x3f0), e = turn(v[6], used.y); if (turn(v[5], used.x) > e) e = turn(v[5], used.x);
            if (e > worst) worst = e; if (turn(r.y, used.y) > moved) moved = turn(r.y, used.y); if (turn(r.x, used.x) > moved) moved = turn(r.x, used.x); cnt++;
        }
        used = r; uf = g_frame;
        if (now - last > 1000) {
            last = now;
            logf_("sub n=%d h=%.1f fov=%.1f | frames %d, fastest turn %.2f deg/frame, worst error %.3f deg", g_nStack, h, *(float *)(cam + OFF_CAM_FOV), cnt, moved, worst);
            worst = moved = 0; cnt = 0;
        }
    }
}
static int redirect(const DWORD *site, int n, DWORD target, u8 *stub) {
    int i, rel; DWORD old; u8 *p;
    for (i = 0; i < n; i++) { p = g_base + site[i]; if (p[0] != 0xe8 || p + 5 + *(int *)(p + 1) != g_base + target) return 0; }
    for (i = 0; i < n; i++) {
        p = g_base + site[i]; rel = (int)(stub - (p + 5));
        if (!VirtualProtect(p, 5, PAGE_EXECUTE_READWRITE, &old)) return 0;
        *(int *)(p + 1) = rel; VirtualProtect(p, 5, old, &old); FlushInstructionCache(GetCurrentProcess(), p, 5);
    }
    return 1;
}
static void installSubs(void) {
    static const u8 S1[8] = {0x48,0x8b,0xc4,0x48,0x89,0x58,0x10,0x55}, S2[8] = {0xf3,0x0f,0x11,0x4c,0x24,0x10,0x55,0x53}, S3[5] = {0x8b,0x51,0x04,0x85,0xd2},
                    S4[4] = {0x48,0x83,0xec,0x18}, S5[7] = {0x4c,0x8b,0xdc,0x55,0x53,0x56,0x41}, S6[8] = {0x48,0x8b,0xc4,0x48,0x89,0x48,0x08,0x55},
                    S7[8] = {0x48,0x8b,0xc4,0x48,0x89,0x58,0x08,0x57}, S8[5] = {0x40,0x55,0x53,0x56,0x41}, S8b[4] = {0x55,0x53,0x56,0x41};
    u8 *stub = NULL, *a; int i; void *fn[3]; DWORD old;
    if (!(g_static = GetPrivateProfileIntW(L"Subtitles", L"Static", 1, g_ini))) { logf_("subtitles: as in the original (ini)"); return; }
    g_subBottom = GetPrivateProfileIntW(L"Subtitles", L"Bottom", 5, g_ini) * 0.01f;
    g_subSize = GetPrivateProfileIntW(L"Subtitles", L"Size", 100, g_ini) * 0.01f; if (g_subSize < 0.2f) g_subSize = 0.2f; if (g_subSize > 4) g_subSize = 4;
    g_hold = GetPrivateProfileIntW(L"Subtitles", L"Wait", 400, g_ini);
    g_subDist = 100; g_subLog = GetPrivateProfileIntW(L"Debug", L"Subtitles", 0, g_ini);
    g_static = 0;
    if (memcmp(g_base + RVA_SUB_PLACE, S1, 8) || memcmp(g_base + RVA_SUB_TICK, S2, 8) || memcmp(g_base + RVA_WEAK_VALID, S3, 5) || memcmp(g_base + RVA_WEAK_GET, S3, 5) ||
        memcmp(g_base + RVA_SET_WORLD_QUAT, SIG_ROT, 5) || memcmp(g_base + RVA_SET_WORLD_LOC, S5, 7) || memcmp(g_base + RVA_ROT_TO_QUAT, S4, 4)) { logf_("subtitles: unexpected code, left as is"); return; }
    if (memcmp(g_base + RVA_SUB_SETTEXT, S6, 8) || memcmp(g_base + RVA_HUD_RECT, S7, 8) || (memcmp(g_base + RVA_HUD_TEXT, S8, 5) && memcmp(g_base + RVA_HUD_TEXT, S8b, 4)) ||
        memcmp(g_base + RVA_GI_SETPAUSED + 0x15, "\x88\x83\x80\x01\x00\x00", 6) || memcmp(g_base + RVA_SET_GAME_PAUSED, "\x48\x8b\x88\x20\x01\x00\x00", 7) ||
        memcmp(g_base + RVA_HUD_SIZE, SIG_LOC, 5)) { logf_("subtitles: unexpected HUD code, left as is"); return; }
    for (a = g_base - 0x10000; !stub && a > g_base - 0x70000000 && a < g_base; a -= 0x10000) stub = VirtualAlloc(a, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!stub) { logf_("subtitles: no memory near the exe"); return; }
    fn[0] = (void *)subPlace; fn[1] = (void *)subTick; fn[2] = (void *)subSetText; g_line = 0.02847f * g_subSize;
    for (i = 0; i < 3; i++) { stub[i*16] = 0xff; stub[i*16+1] = 0x25; *(int *)(stub + i*16 + 2) = 0; memcpy(stub + i*16 + 6, &fn[i], 8); }
    VirtualProtect(stub, 4096, PAGE_EXECUTE_READ, &old);
    if (!redirect(PLACE_CALLS, 3, RVA_SUB_PLACE, stub) || !redirect(TICK_CALLS, 2, RVA_SUB_TICK, stub + 16) || !redirect(SETTEXT_CALLS, 1, RVA_SUB_SETTEXT, stub + 32)) { logf_("subtitles: unexpected call, left as is"); return; }
    g_static = 1; logf_("subtitles: static");
}

static void hook(u8 *pc, float dt) {
    g_pc = pc; g_frame++; g_prevCtrl = *(Vec *)(pc + OFF_CTRL_ROT);
    g_orig(pc, dt); lean(pc, dt); hookHud(pc); if (g_fpsLog) fps();
}

// The game is started outside Steam, so Steam does not add its overlay (F12, Shift+Tab). Load it
// here, before the game creates its Direct3D device. Disable with [Steam] Overlay=0 in the ini.
static void steamOverlay(void) {
    wchar_t p[MAX_PATH]; DWORD n = sizeof p - 64; HMODULE h;
    if (!GetPrivateProfileIntW(L"Steam", L"Overlay", 1, g_ini)) { logf_("steam overlay: off in ini"); return; }
    if (GetModuleHandleW(L"GameOverlayRenderer64.dll")) { logf_("steam overlay: already loaded by Steam"); return; }
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath", RRF_RT_REG_SZ, NULL, p, &n)) { logf_("steam overlay: Steam not found"); return; }
    for (n = 0; p[n]; n++) if (p[n] == L'/') p[n] = L'\\';
    wcscat(p, L"\\GameOverlayRenderer64.dll");
    SetEnvironmentVariableW(L"SteamAppId", L"788690"); SetEnvironmentVariableW(L"SteamGameId", L"788690");
    SetEnvironmentVariableW(L"SteamOverlayGameId", L"788690");
    h = LoadLibraryW(p);
    logf_(h ? "steam overlay: loaded" : "steam overlay: load failed %lu", GetLastError());
}

// Steam starts the original VR exe. Without a headset it only shows an error, so open our launcher
// instead and quit. Disable with [Steam] OpenLauncher=0 in the ini (needed to play in real VR).
static void openLauncher(void) {
    wchar_t dir[MAX_PATH], exe[MAX_PATH], cmd[MAX_PATH + 2], *s; int i; STARTUPINFOW si = { sizeof si }; PROCESS_INFORMATION pi;
    if (!GetPrivateProfileIntW(L"Steam", L"OpenLauncher", 1, g_ini)) return;
    wcscpy(dir, g_ini);                                   // <game>\PsychonautsInTheRhombusOfRuin\Binaries\Win64\RhombusLean.ini
    for (i = 0; i < 4; i++) { s = wcsrchr(dir, L'\\'); if (!s) return; *s = 0; }
    if (wcslen(dir) + 24 > MAX_PATH) return;
    wcscpy(exe, dir); wcscat(exe, L"\\RhombusLauncher.exe");
    if (GetFileAttributesW(exe) == INVALID_FILE_ATTRIBUTES) return;
    wcscpy(cmd, L"\""); wcscat(cmd, exe); wcscat(cmd, L"\"");
    if (!CreateProcessW(exe, cmd, NULL, NULL, FALSE, 0, NULL, dir, &si, &pi)) return;
    AllowSetForegroundWindow(pi.dwProcessId); CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    TerminateProcess(GetCurrentProcess(), 0);
}

// ---- Playing without a headset.
// The game still has the developers' own way to play on a monitor: when a script asks "is a headset on?" and hears no, the
// player script turns the view with the mouse. Three places want a yes, though: the start-up check in the Global map, the "headset
// not detected" sign and clairvoyance, which quits the game. The question is one engine function, so we answer it: yes
// in those places, the truth everywhere else. No file of the game is changed.
enum { RVA_HMD_ON = 0x13ad0a0, RVA_CONTROL_NONE = 0x139343 };
typedef u8 (*HmdFn)(void);
static void isHmdOn(void *ctx, u8 *stack, u8 *result) {              // FFrame: +0x10 function, +0x20 place in its script
    static int glob[2], player[2], begin[2], done; int *n = (int *)(*(u8 **)(stack + 0x10) + 0x18), at, yes = 0; u8 **code = (u8 **)(stack + 0x20);
    typedef int *(*NameFn)(int *, const wchar_t *, int);
    if (!done) { NameFn f = (NameFn)(g_base + RVA_FNAME); f(glob, L"ExecuteUbergraph_Global", 1); f(player, L"ExecuteUbergraph_FirstPersonCharacter", 1); f(begin, L"OnPlayInit", 1); done = 1; }
    at = (int)(*code - *(u8 **)(*(u8 **)(stack + 0x10) + 0x48));
    if (n[0] == glob[0]) yes = 1; else if (n[0] == player[0]) yes = at >= 0x2f2a && at <= 0x2f54; else if (n[0] == begin[0]) yes = at >= 0x44d && at <= 0x477;
    if (*code) ++*code;                                              // the thunk's own "end of parameters"
    *result = (u8)yes;
}
static int noHeadset(void) {
    static const u8 S1[4] = {0x40,0x53,0x48,0x83}, S2[11] = {0x48,0xc7,0x87,0xdc,0x03,0x00,0x00,0x03,0x00,0x00,0x00};
    u8 *p = g_base + RVA_HMD_ON, *q = g_base + RVA_CONTROL_NONE, j[14] = {0xff,0x25,0,0,0,0}; void *f = (void *)isHmdOn; DWORD old;
    if (memcmp(p, S1, sizeof S1) || memcmp(q, S2, sizeof S2)) { logf_("no headset: unexpected code, left as is"); return 0; }
    memcpy(j + 6, &f, 8);
    if (!VirtualProtect(p, 14, PAGE_EXECUTE_READWRITE, &old)) return 0;
    memcpy(p, j, 14); VirtualProtect(p, 14, old, &old);
    if (!VirtualProtect(q, 11, PAGE_EXECUTE_READWRITE, &old)) return 0;
    q[7] = 0; VirtualProtect(q, 11, old, &old);                      // controls: "none yet" -> gamepad, so menus and hints appear at once
    FlushInstructionCache(GetCurrentProcess(), NULL, 0); logf_("no headset: on"); return 1;
}

static void install(HMODULE self) {
    wchar_t exe[MAX_PATH], *s; int i; DWORD old;
    GetModuleFileNameW(NULL, exe, MAX_PATH);
    s = wcsrchr(exe, L'\\'); if (!s || !wcsstr(s, L"Win64-Shipping")) return;
    GetModuleFileNameW(self, g_ini, MAX_PATH); s = wcsrchr(g_ini, L'\\'); if (!s) return; *s = 0;
    wcscpy(g_log, g_ini); wcscat(g_log, L"\\RhombusLean.log"); wcscat(g_ini, L"\\RhombusLean.ini");
    if (!wcsstr(GetCommandLineW(), L"-rhombus")) { openLauncher(); return; }   // started by Steam: launcher, or untouched VR game
    _wremove(g_log);
    steamOverlay();
    g_base = (u8 *)GetModuleHandleW(NULL);
    if (!noHeadset()) return;
    if (memcmp(g_base + RVA_UPDATE_ROT, SIG_ROT, sizeof SIG_ROT) || memcmp(g_base + RVA_SET_REL_LOC, SIG_LOC, sizeof SIG_LOC)) { logf_("unsupported exe, lean disabled"); return; }
    for (i = 0; i < 2; i++) if (*(u8 **)(g_base + SLOTS[i]) != g_base + RVA_UPDATE_ROT) { logf_("unexpected slot %d, lean disabled", i); return; }
    kF = geti(L"KeyForward",'W'); kB = geti(L"KeyBack",'S'); kL = geti(L"KeyLeft",'A'); kR = geti(L"KeyRight",'D');
    kU = geti(L"KeyUp",VK_LSHIFT); kD = geti(L"KeyDown",VK_LCONTROL);
    dF = (float)geti(L"Forward",45); dB = (float)geti(L"Back",25); dS = (float)geti(L"Side",35);
    dU = (float)geti(L"Up",30); dD = (float)geti(L"Down",35); g_speed = (float)geti(L"Speed",8);
    g_only = geti(L"OnlyPeriscope",1); g_free = geti(L"Free",1); kH = geti(L"KeyHome",'R'); g_move = (float)geti(L"MoveSpeed",70); g_range = (float)geti(L"Range",100);
    g_orig = (UpdateRotationFn)(g_base + RVA_UPDATE_ROT); g_setLoc = (SetRelLocFn)(g_base + RVA_SET_REL_LOC);
    for (i = 0; i < 2; i++) {
        void **p = (void **)(g_base + SLOTS[i]);
        if (!VirtualProtect(p, 8, PAGE_READWRITE, &old)) { logf_("VirtualProtect failed"); return; }
        *p = (void *)hook; VirtualProtect(p, 8, old, &old);
    }
    g_fpsLog = GetPrivateProfileIntW(L"Debug", L"Fps", 0, g_ini);
    logf_("lean installed");
    installSubs();
}
BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID r) { if (why == DLL_PROCESS_ATTACH) { DisableThreadLibraryCalls(h); install(h); } return TRUE; }
