// SPDX-License-Identifier: GPL-2.0-or-later
// DirectInput kuvvet geri bildirimi sürücüsü (IDirectInputEffectDriver), Logitech G29 için.
// Oyunun sürecine yüklenir, efektleri karıştırır ve 7 baytlık HID komutlarına çevirir.
// Komutların ve yuvaların kullanımı: Linux hid-lg4ff ve new-lg4ff.
#define COBJMACROS
#define DIRECTINPUT_VERSION 0x0800
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <mmsystem.h>
#include <math.h>
#include <stdio.h>
#include <dinput.h>
#include <hidsdi.h>

static const GUID CLSID_G29 = {0x1ED6DDBB,0x0401,0x4498,{0xA0,0x93,0x7D,0x24,0x92,0x03,0x20,0x0C}};
static const GUID IID_EffectDriver = {0x02538130,0x898F,0x11D0,{0x9A,0xD0,0x00,0xA0,0xC9,0xA0,0x6E,0x35}};
static const GUID IID_Unk = {0,0,0,{0xC0,0,0,0,0,0,0,0x46}};
static const GUID IID_Factory = {1,0,0,{0xC0,0,0,0,0,0,0,0x46}};

typedef struct { DWORD dwSize, dwFirmwareRevision, dwHardwareRevision, dwFFDriverVersion; } DriverVersions;
typedef struct { DWORD dwSize, dwState, dwLoad; } DeviceState;
typedef struct { DWORD dwSize; LPWSTR pwszDeviceInterface; GUID GuidInstance; } HidInit;

// Kayıttaki efekt numaraları (Logitech INF dosyasıyla aynı).
enum { FX_CONSTANT, FX_RAMP, FX_SQUARE, FX_SINE, FX_TRIANGLE, FX_SAWUP, FX_SAWDOWN, FX_SPRING, FX_DAMPER, FX_INERTIA, FX_FRICTION, FX_COUNT };
#define MAX_FX 64
#define APP_EVENT L"Local\\G29WheelSettings.OwnForces"
#define ACTIVE_EVENT L"Local\\G29ForceDriver.Active"
// Sürücü her değiştiğinde artır; src/ForceDriver.cs içindeki CurrentEvent ile aynı olmalı.
#define VERSION_EVENT L"Local\\G29ForceDriver.v3"

typedef struct {
    BOOL used, playing;
    DWORD type, duration, delay, gain, loops;
    double dir;                       // x yönündeki pay, -1..1
    BOOL hasEnv; DIENVELOPE env;
    DICONSTANTFORCE cf; DIRAMPFORCE ramp; DIPERIODIC per; DICONDITION cond;
    ULONGLONG started;                // mikrosaniye
} Effect;

static HINSTANCE self;
static LONG refs;
static CRITICAL_SECTION lock;
static Effect fx[MAX_FX];
static DWORD masterGain = 10000;
static BOOL paused, actuatorsOff;
static HANDLE dev = INVALID_HANDLE_VALUE, worker, stopEvent, activeEvent, versionEvent;
static DWORD outLen = 17;
static FILE *dry;                     // test: komutlar direksiyon yerine buraya yazılır
static LONG users;
static HANDLE input = INVALID_HANDLE_VALUE;  // direksiyon konumu, yalnızca orta boşluk için okunur
static PHIDP_PREPARSED_DATA inputData;
static DWORD inLen;
static OVERLAPPED inputWait;
static BYTE inputBuf[256];
static BOOL inputPending;
static BOOL fixedPosition;                    // test: konum G29FF_POS ile verildi
static double position = 1;                  // -1..1; bilinmiyorsa boşluk uygulanmaz

static ULONGLONG nowUs(void) {
    static LARGE_INTEGER f; LARGE_INTEGER c;
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&c);
    return (ULONGLONG)((double)c.QuadPart * 1e6 / (double)f.QuadPart);
}

static void note(const char *name, HRESULT hr, DWORD a, DWORD b) {
    if (dry) { fprintf(dry, "# %s a=%lu b=%lx hr=%lx\n", name, a, b, hr); fflush(dry); }
}

static BOOL sendCmd(const BYTE c[7]) {
    BYTE buf[256] = {0}; DWORD n;
    if (dry) {
        fprintf(dry, "%llu %02X-%02X-%02X-%02X-%02X-%02X-%02X\n", nowUs() / 1000, c[0], c[1], c[2], c[3], c[4], c[5], c[6]);
        fflush(dry); return TRUE;
    }
    if (dev == INVALID_HANDLE_VALUE) return FALSE;
    memcpy(buf + 1, c, 7);
    return WriteFile(dev, buf, outLen, &n, NULL);
}

static double clampd(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }

// Efektin şu anki zarfını uygular; magnitude 0..10000.
static double envelope(const Effect *e, double mag, double t) {
    if (!e->hasEnv) return mag;
    double sign = mag < 0 ? -1 : 1, m = fabs(mag);
    if (e->env.dwAttackTime && t < e->env.dwAttackTime)
        m = e->env.dwAttackLevel + (m - e->env.dwAttackLevel) * t / e->env.dwAttackTime;
    else if (e->duration != INFINITE && e->env.dwFadeTime && t > (double)e->duration - e->env.dwFadeTime)
        m = m + (e->env.dwFadeLevel - m) * (t - ((double)e->duration - e->env.dwFadeTime)) / e->env.dwFadeTime;
    return sign * m;
}

static double waveform(const Effect *e, double t) {
    double p, w = 0;
    if (e->type == FX_CONSTANT) return envelope(e, e->cf.lMagnitude, t) * e->dir;
    if (e->type == FX_RAMP) {
        double k = e->duration == INFINITE || !e->duration ? 0 : t / e->duration;
        return envelope(e, e->ramp.lStart + (e->ramp.lEnd - e->ramp.lStart) * k, t) * e->dir;
    }
    if (!e->per.dwPeriod) return 0;
    p = fmod(t / e->per.dwPeriod + e->per.dwPhase / 36000.0, 1.0);
    switch (e->type) {
        case FX_SQUARE: w = p < 0.5 ? 1 : -1; break;
        case FX_SINE: w = sin(p * 6.283185307179586); break;
        case FX_TRIANGLE: w = p < 0.25 ? 4 * p : p < 0.75 ? 2 - 4 * p : 4 * p - 4; break;
        case FX_SAWUP: w = 2 * p - 1; break;
        case FX_SAWDOWN: w = 1 - 2 * p; break;
    }
    return (w * envelope(e, (double)e->per.dwMagnitude, t) + e->per.lOffset) * e->dir;
}

static int bits(double v, int n) { return (int)(clampd(fabs(v), 0, 1) * ((1 << n) - 1) + 0.5); }

// Yay, direnç ve sürtünmeyi 7 baytlık komuta çevirir; op ve yuva sonradan eklenir.
static BOOL condition(const Effect *e, double gain, double max, double gap, BYTE c[7]) {
    double kp = e->cond.lPositiveCoefficient / 10000.0, kn = e->cond.lNegativeCoefficient / 10000.0;
    // Doyum 0 ise efekt hissedilmez; oyunlar direnci böyle kapatır.
    double sat = e->cond.dwPositiveSaturation > e->cond.dwNegativeSaturation ? e->cond.dwPositiveSaturation : e->cond.dwNegativeSaturation;
    double clip = sat / 10000.0 * gain;
    if (clip > max) clip = max;
    memset(c, 0, 7);
    if (clip <= 0 || (kp == 0 && kn == 0)) return FALSE;
    if (e->type == FX_SPRING) {
        double band = e->cond.lDeadBand / 10000.0, mid = e->cond.lOffset / 10000.0;
        if (band < gap) band = gap;
        int lo = (int)(clampd(mid - band, -1, 1) * 1023.5 + 1023.5);
        int hi = (int)(clampd(mid + band, -1, 1) * 1023.5 + 1023.5);
        c[1] = 0x0b; c[2] = (BYTE)(lo >> 3); c[3] = (BYTE)(hi >> 3);
        c[4] = (BYTE)((bits(kp, 4) << 4) | bits(kn, 4));
        c[5] = (BYTE)(((hi & 7) << 5) | ((lo & 7) << 1) | ((kp < 0) << 4) | (kn < 0));
        c[6] = (BYTE)bits(clip, 8);
    } else if (e->type == FX_FRICTION) {
        c[1] = 0x0e; c[2] = (BYTE)bits(kn, 8); c[3] = (BYTE)bits(kp, 8);
        c[4] = (BYTE)bits(clip, 8); c[5] = (BYTE)(((kp < 0) << 4) | (kn < 0));
    } else {
        // Atalet için donanım karşılığı yok; Logitech gibi direnç olarak verilir.
        c[1] = 0x0c; c[2] = (BYTE)bits(kn, 4); c[3] = kn < 0;
        c[4] = (BYTE)bits(kp, 4); c[5] = kp < 0; c[6] = (BYTE)bits(clip, 8);
    }
    return TRUE;
}

static BOOL appOwnsForces(void) {
    HANDLE h = OpenEventW(SYNCHRONIZE, FALSE, APP_EVENT);
    if (h) CloseHandle(h);
    return h != NULL;
}

// Uygulamada seçilen ayar; kayıt yoksa verilen değer.
static DWORD setting(LPCWSTR name, DWORD missing) {
    DWORD v, n = sizeof v;
    return RegGetValueW(HKEY_CURRENT_USER, L"Software\\G29 Wheel Settings", name, RRF_RT_REG_DWORD, NULL, &v, &n) == ERROR_SUCCESS ? v : missing;
}

static void parseInput(const BYTE *report) {
    ULONG x;
    if (HidP_GetUsageValue(HidP_Input, HID_USAGE_PAGE_GENERIC, 0, HID_USAGE_GENERIC_X, &x, inputData, (PCHAR)report, inLen) == HIDP_STATUS_SUCCESS)
        position = clampd(((double)x - 32767.5) / 32767.5, -1, 1);
}

static void openInput(LPCWSTR path) {
    HIDP_CAPS caps;
    input = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
    if (input == INVALID_HANDLE_VALUE) return;
    if (HidD_GetPreparsedData(input, &inputData) && HidP_GetCaps(inputData, &caps) == HIDP_STATUS_SUCCESS &&
        caps.InputReportByteLength && caps.InputReportByteLength <= sizeof inputBuf) {
        inLen = caps.InputReportByteLength;
        inputWait.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
        // Direksiyon yalnızca bir şey değişince rapor yollar; ilk konumu sor.
        BYTE first[256] = {0};
        if (HidD_GetInputReport(input, first, inLen)) parseInput(first);
    } else inLen = 0;
}

static void readInput(void) {
    DWORD n;
    if (input == INVALID_HANDLE_VALUE || !inLen) return;
    for (int i = 0; i < 40; i++) {
        if (!inputPending) {
            ResetEvent(inputWait.hEvent);
            if (!ReadFile(input, inputBuf, inLen, NULL, &inputWait) && GetLastError() != ERROR_IO_PENDING) return;
            inputPending = TRUE;
        }
        if (!GetOverlappedResult(input, &inputWait, &n, FALSE)) {
            if (GetLastError() != ERROR_IO_INCOMPLETE) inputPending = FALSE;
            return;
        }
        inputPending = FALSE;
        if (n) parseInput(inputBuf);
    }
}

static void closeInput(void) {
    DWORD n;
    if (inputPending) { CancelIoEx(input, &inputWait); GetOverlappedResult(input, &inputWait, &n, TRUE); inputPending = FALSE; }
    if (inputData) { HidD_FreePreparsedData(inputData); inputData = NULL; }
    if (inputWait.hEvent) { CloseHandle(inputWait.hEvent); inputWait.hEvent = NULL; }
    if (input != INVALID_HANDLE_VALUE) { CloseHandle(input); input = INVALID_HANDLE_VALUE; }
    inLen = 0; if (!fixedPosition) position = 1;
}

// Boşluğun içinde 0, dışına çıkınca yumuşakça 1.
static double outside(double gap) {
    double ramp = gap * 0.5 > 0.01 ? gap * 0.5 : 0.01, r = clampd((fabs(position) - gap) / ramp, 0, 1);
    return r * r * (3 - 2 * r);
}

// Sınırın %60'ına kadar kuvvet aynen geçer, üstü yumuşakça sınıra yaklaşır: yol hissi kalır, çarpma kesilir.
static double soften(double x, double max) {
    double r = fabs(x) / max;
    if (r <= 0.6) return x;
    r = max * (0.6 + 0.4 * tanh((r - 0.6) / 0.4));
    return x < 0 ? -r : r;
}

static DWORD WINAPI run(void *unused) {
    BYTE sent[4][7] = {{0}}; int level = 0; BOOL on[4] = {0}, muted = FALSE, centered = TRUE; int tick = 0; double max = 1, gap = 0, pull = 0;
    (void)unused;
    timeBeginPeriod(1);
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_ABOVE_NORMAL);
    while (WaitForSingleObject(stopEvent, 4) == WAIT_TIMEOUT) {
        double sum = 0; BYTE want[4][7]; BOOL has[4] = {0}; int i, slot = 1; BOOL any = FALSE;
        if (tick++ % 50 == 0) { muted = appOwnsForces(); 
            max = clampd(setting(L"MaxForce", 100) / 100.0, 0.1, 1); gap = clampd(setting(L"CenterGap", 0) / 1000.0, 0, 0.5);
        }
        if (gap > 0) readInput();
        EnterCriticalSection(&lock);
        ULONGLONG now = nowUs();
        for (i = 0; i < MAX_FX; i++) {
            Effect *e = &fx[i];
            if (!e->used || !e->playing) continue;
            if (now < e->started + e->delay) continue;
            double t = (double)(now - e->started - e->delay);
            if (e->duration != INFINITE && t >= e->duration) {
                if (e->loops != INFINITE && --e->loops == 0) { e->playing = FALSE; continue; }
                e->started = now; t = 0;
            }
            double gain = e->gain / 10000.0 * masterGain / 10000.0;
            any = TRUE;
            if (paused || actuatorsOff || muted) continue;
            if (e->type < FX_SPRING) sum += waveform(e, t) / 10000.0 * gain;
            else if (slot < 4 && condition(e, gain, max, gap, want[slot])) has[slot++] = TRUE;
        }
        LeaveCriticalSection(&lock);

        // Orta boşluk: yavaş çekişi keser, yol titreşimi gibi hızlı değişimler geçer.
        pull += (sum - pull) * 0.08;
        if (gap > 0) sum -= pull * (1 - outside(gap));

        // Oyun ilk efektini çalınca direksiyonun kendi merkezleme yayını kapat.
        if (any && centered && !muted) { BYTE off[7] = {0xf5}; sendCmd(off); centered = FALSE; }
        if (muted) centered = TRUE;

        int next = (int)lround(soften(sum, max) * 127);
        if (next != level || (next && !on[0])) {
            BYTE c[7] = {0x11, 0x08, (BYTE)(0x80 + next), 0x80};
            sendCmd(c); level = next; on[0] = TRUE;
        }
        if (on[0] && !next && !any) { BYTE c[7] = {0x13}; sendCmd(c); on[0] = FALSE; }
        for (i = 1; i < 4; i++) {
            if (has[i]) {
                if (on[i] && !memcmp(want[i], sent[i], 7)) continue;
                memcpy(sent[i], want[i], 7);
                // 1: yuvayı bu değerlerle (yeniden) başlat.
                want[i][0] = (BYTE)((0x10 << i) | 1);
                sendCmd(want[i]); on[i] = TRUE;
            } else if (on[i]) {
                BYTE c[7] = {(BYTE)((0x10 << i) | 3)}; sendCmd(c); on[i] = FALSE;
            }
        }
    }
    for (int i = 0; i < 4; i++) if (on[i]) { BYTE c[7] = {(BYTE)((0x10 << i) | 3)}; sendCmd(c); }
    timeEndPeriod(1);
    FreeLibraryAndExitThread(self, 0);
}

static void closeDevice(void) {
    if (worker) {
        SetEvent(stopEvent);
        WaitForSingleObject(worker, 1000);
        CloseHandle(worker); worker = NULL;
        CloseHandle(stopEvent); stopEvent = NULL;
    }
    closeInput();
    if (dev != INVALID_HANDLE_VALUE) { CloseHandle(dev); dev = INVALID_HANDLE_VALUE; }
    if (activeEvent) { CloseHandle(activeEvent); activeEvent = NULL; }
    if (versionEvent) { CloseHandle(versionEvent); versionEvent = NULL; }
}

static HRESULT openDevice(LPCWSTR path) {
    HMODULE pin;
    if (worker) return S_OK;
    if (!dry) {
        PHIDP_PREPARSED_DATA p; HIDP_CAPS caps;
        dev = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
        if (dev == INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(GetLastError());
        if (HidD_GetPreparsedData(dev, &p)) {
            if (HidP_GetCaps(p, &caps) == HIDP_STATUS_SUCCESS && caps.OutputReportByteLength >= 8 && caps.OutputReportByteLength <= 256)
                outLen = caps.OutputReportByteLength;
            HidD_FreePreparsedData(p);
        }
    }
    if (!fixedPosition) openInput(path);
    // Uygulama, oyun aniden kapanırsa kalan kuvveti bu nesnenin kaybolmasından anlar.
    activeEvent = CreateEventW(NULL, TRUE, TRUE, ACTIVE_EVENT);
    versionEvent = CreateEventW(NULL, TRUE, TRUE, VERSION_EVENT);
    stopEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    // İş parçacığı çalışırken DLL bellekten atılmasın.
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, (LPCWSTR)(void *)run, &pin);
    worker = CreateThread(NULL, 0, run, NULL, 0, NULL);
    if (!worker) { FreeLibrary(self); closeDevice(); return E_FAIL; }
    return S_OK;
}

// ---- IDirectInputEffectDriver
typedef struct Driver { const void *vtbl; LONG ref; BOOL open; } Driver;

static HRESULT STDMETHODCALLTYPE d_QI(Driver *d, REFIID iid, void **out) {
    if (!out) return E_POINTER;
    if (IsEqualGUID(iid, &IID_Unk) || IsEqualGUID(iid, &IID_EffectDriver)) { *out = d; InterlockedIncrement(&d->ref); return S_OK; }
    *out = NULL; return E_NOINTERFACE;
}
static ULONG STDMETHODCALLTYPE d_AddRef(Driver *d) { return InterlockedIncrement(&d->ref); }
static void release(Driver *d) {
    if (!d->open) return;
    d->open = FALSE;
    EnterCriticalSection(&lock);
    BOOL last = --users == 0;
    if (last) memset(fx, 0, sizeof fx);
    LeaveCriticalSection(&lock);
    if (last) closeDevice();
}
static ULONG STDMETHODCALLTYPE d_Release(Driver *d) {
    LONG r = InterlockedDecrement(&d->ref);
    if (!r) { release(d); HeapFree(GetProcessHeap(), 0, d); InterlockedDecrement(&refs); }
    return r;
}
static HRESULT STDMETHODCALLTYPE d_DeviceID(Driver *d, DWORD ver, DWORD ext, DWORD begin, DWORD internal, void *res) {
    HRESULT hr = S_OK; HidInit *init = res; (void)ver; (void)internal;
    if (begin) {
        if (d->open) return S_OK;
        if (!init || !init->pwszDeviceInterface) hr = E_INVALIDARG;
        else { hr = openDevice(init->pwszDeviceInterface); if (SUCCEEDED(hr)) { users++; d->open = TRUE; } }
    } else release(d);
    note("DeviceID", hr, ext, begin);
    if (begin) note("Position", S_OK, (DWORD)lround((position + 1) * 1000), inLen);
    return hr;
}
static HRESULT STDMETHODCALLTYPE d_GetVersions(Driver *d, DriverVersions *v) {
    (void)d;
    if (!v || v->dwSize < sizeof *v) return E_INVALIDARG;
    v->dwFirmwareRevision = 0x100; v->dwHardwareRevision = 0x100; v->dwFFDriverVersion = 0x100;
    return S_OK;
}
static HRESULT STDMETHODCALLTYPE d_Escape(Driver *d, DWORD id, DWORD e, void *x) { (void)d; (void)x; note("Escape", E_NOTIMPL, id, e); return E_NOTIMPL; }
static HRESULT STDMETHODCALLTYPE d_SetGain(Driver *d, DWORD id, DWORD gain) {
    (void)d; masterGain = gain > 10000 ? 10000 : gain; note("SetGain", S_OK, id, gain); return S_OK;
}
static HRESULT STDMETHODCALLTYPE d_Command(Driver *d, DWORD id, DWORD cmd) {
    int i; (void)d; note("Command", S_OK, id, cmd);
    EnterCriticalSection(&lock);
    if (cmd & DISFFC_RESET) { memset(fx, 0, sizeof fx); paused = actuatorsOff = FALSE; }
    if (cmd & DISFFC_STOPALL) for (i = 0; i < MAX_FX; i++) fx[i].playing = FALSE;
    if (cmd & DISFFC_PAUSE) paused = TRUE;
    if (cmd & DISFFC_CONTINUE) paused = FALSE;
    if (cmd & DISFFC_SETACTUATORSON) actuatorsOff = FALSE;
    if (cmd & DISFFC_SETACTUATORSOFF) actuatorsOff = TRUE;
    LeaveCriticalSection(&lock);
    return S_OK;
}
static HRESULT STDMETHODCALLTYPE d_GetState(Driver *d, DWORD id, DeviceState *s) {
    int i, n = 0, p = 0; (void)d; (void)id;
    if (!s || s->dwSize < sizeof *s) return E_INVALIDARG;
    EnterCriticalSection(&lock);
    for (i = 0; i < MAX_FX; i++) { n += fx[i].used; p += fx[i].used && fx[i].playing; }
    LeaveCriticalSection(&lock);
    s->dwState = DIGFFS_POWERON | (actuatorsOff ? DIGFFS_ACTUATORSOFF : DIGFFS_ACTUATORSON) |
        (n ? 0 : DIGFFS_EMPTY) | (p ? 0 : DIGFFS_STOPPED) | (paused ? DIGFFS_PAUSED : 0);
    s->dwLoad = n * 100 / MAX_FX;
    return S_OK;
}

static HRESULT fill(Effect *e, DWORD type, const DIEFFECT *p, DWORD flags) {
    if (flags & DIEP_DURATION) e->duration = p->dwDuration;
    if (flags & DIEP_GAIN) e->gain = p->dwGain > 10000 ? 10000 : p->dwGain;
    if ((flags & DIEP_STARTDELAY) && p->dwSize >= sizeof(DIEFFECT)) e->delay = p->dwStartDelay;
    if (flags & DIEP_DIRECTION) {
        e->dir = 1;
        if (p->cAxes && p->rglDirection) {
            LONG a = p->rglDirection[0];
            if (p->dwFlags & DIEFF_POLAR) e->dir = sin(a / 100.0 * 0.017453292519943295);
            else if (p->dwFlags & DIEFF_SPHERICAL) e->dir = p->cAxes > 1 ? cos(a / 100.0 * 0.017453292519943295) : 1;
            else if (p->cAxes == 1) e->dir = a < 0 ? -1 : 1;
            else { double x = a, y = p->rglDirection[1], l = sqrt(x * x + y * y); e->dir = l > 0 ? x / l : 1; }
        }
    }
    if (flags & DIEP_ENVELOPE) {
        e->hasEnv = p->lpEnvelope != NULL;
        if (p->lpEnvelope) e->env = *p->lpEnvelope;
    }
    if (flags & DIEP_TYPESPECIFICPARAMS) {
        const void *s = p->lpvTypeSpecificParams; DWORD n = p->cbTypeSpecificParams;
        if (!s) return E_INVALIDARG;
        if (type == FX_CONSTANT) { if (n < sizeof e->cf) return E_INVALIDARG; memcpy(&e->cf, s, sizeof e->cf); }
        else if (type == FX_RAMP) { if (n < sizeof e->ramp) return E_INVALIDARG; memcpy(&e->ramp, s, sizeof e->ramp); }
        else if (type < FX_SPRING) { if (n < sizeof e->per) return E_INVALIDARG; memcpy(&e->per, s, sizeof e->per); }
        else { if (n < sizeof e->cond) return E_INVALIDARG; memcpy(&e->cond, s, sizeof e->cond); }
    }
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE d_Download(Driver *d, DWORD id, DWORD type, DWORD *handle, const DIEFFECT *p, DWORD flags) {
    HRESULT hr; DWORD i; Effect e; (void)d; (void)id;
    if (!handle || !p || type >= FX_COUNT) { note("Download?", E_NOTIMPL, type, flags); return E_NOTIMPL; }
    EnterCriticalSection(&lock);
    i = *handle;
    if (i > MAX_FX || (i && !fx[i - 1].used)) hr = E_HANDLE;
    else {
        if (i) e = fx[i - 1];
        else { memset(&e, 0, sizeof e); e.type = type; e.gain = 10000; e.dir = 1; e.duration = INFINITE; e.loops = 1; }
        hr = fill(&e, type, p, flags);
        if (SUCCEEDED(hr) && !(flags & DIEP_NODOWNLOAD)) {
            if (!i) for (i = 1; i <= MAX_FX && fx[i - 1].used; i++) {}
            if (i > MAX_FX) hr = DIERR_DEVICEFULL;
            else {
                if (flags & DIEP_START) { e.playing = TRUE; e.started = nowUs(); e.loops = 1; }
                e.used = TRUE; fx[i - 1] = e; *handle = i;
            }
        }
    }
    LeaveCriticalSection(&lock);
    note("Download", hr, type, flags);
    return hr;
}
static HRESULT STDMETHODCALLTYPE d_Destroy(Driver *d, DWORD id, DWORD h) {
    HRESULT hr = E_HANDLE; (void)d; (void)id;
    EnterCriticalSection(&lock);
    if (h && h <= MAX_FX && fx[h - 1].used) { memset(&fx[h - 1], 0, sizeof fx[0]); hr = S_OK; }
    LeaveCriticalSection(&lock);
    return hr;
}
static HRESULT STDMETHODCALLTYPE d_Start(Driver *d, DWORD id, DWORD h, DWORD mode, DWORD count) {
    HRESULT hr = E_HANDLE; int i; (void)d; (void)id;
    EnterCriticalSection(&lock);
    if (h && h <= MAX_FX && fx[h - 1].used) {
        if (mode & DIES_SOLO) for (i = 0; i < MAX_FX; i++) fx[i].playing = FALSE;
        fx[h - 1].loops = count ? count : 1; fx[h - 1].started = nowUs(); fx[h - 1].playing = count != 0; hr = S_OK;
    }
    LeaveCriticalSection(&lock);
    note("Start", hr, h, count);
    return hr;
}
static HRESULT STDMETHODCALLTYPE d_Stop(Driver *d, DWORD id, DWORD h) {
    HRESULT hr = E_HANDLE; (void)d; (void)id;
    EnterCriticalSection(&lock);
    if (h && h <= MAX_FX && fx[h - 1].used) { fx[h - 1].playing = FALSE; hr = S_OK; }
    LeaveCriticalSection(&lock);
    note("Stop", hr, h, 0);
    return hr;
}
static HRESULT STDMETHODCALLTYPE d_Status(Driver *d, DWORD id, DWORD h, DWORD *s) {
    HRESULT hr = E_HANDLE; (void)d; (void)id;
    if (!s) return E_POINTER;
    EnterCriticalSection(&lock);
    if (h && h <= MAX_FX && fx[h - 1].used) { *s = fx[h - 1].playing ? DIEGES_PLAYING : 0; hr = S_OK; }
    LeaveCriticalSection(&lock);
    return hr;
}
static const void *const driverVtbl[] = { d_QI, d_AddRef, d_Release, d_DeviceID, d_GetVersions, d_Escape, d_SetGain, d_Command,
    d_GetState, d_Download, d_Destroy, d_Start, d_Stop, d_Status };

// ---- Sınıf fabrikası
typedef struct { const void *vtbl; } Factory;
static HRESULT STDMETHODCALLTYPE f_QI(Factory *f, REFIID iid, void **out) {
    if (!out) return E_POINTER;
    if (IsEqualGUID(iid, &IID_Unk) || IsEqualGUID(iid, &IID_Factory)) { *out = f; return S_OK; }
    *out = NULL; return E_NOINTERFACE;
}
static ULONG STDMETHODCALLTYPE f_AddRef(Factory *f) { (void)f; return 2; }
static ULONG STDMETHODCALLTYPE f_Release(Factory *f) { (void)f; return 1; }
static HRESULT STDMETHODCALLTYPE f_Create(Factory *f, IUnknown *outer, REFIID iid, void **out) {
    Driver *d; HRESULT hr; (void)f;
    if (!out) return E_POINTER;
    *out = NULL;
    if (outer) return CLASS_E_NOAGGREGATION;
    if (!(d = HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof *d))) return E_OUTOFMEMORY;
    d->vtbl = driverVtbl; d->ref = 1; InterlockedIncrement(&refs);
    hr = d_QI(d, iid, out);
    d_Release(d);
    return hr;
}
static HRESULT STDMETHODCALLTYPE f_Lock(Factory *f, BOOL on) { (void)f; if (on) InterlockedIncrement(&refs); else InterlockedDecrement(&refs); return S_OK; }
static const void *const factoryVtbl[] = { f_QI, f_AddRef, f_Release, f_Create, f_Lock };
static Factory factory = { factoryVtbl };

HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID c, REFIID iid, LPVOID *out) {
    if (!out) return E_POINTER;
    *out = NULL;
    return IsEqualGUID(c, &CLSID_G29) ? f_QI(&factory, iid, out) : CLASS_E_CLASSNOTAVAILABLE;
}
HRESULT STDAPICALLTYPE DllCanUnloadNow(void) { return refs || worker ? S_FALSE : S_OK; }

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID exiting) {
    if (why == DLL_PROCESS_ATTACH) {
        wchar_t path[MAX_PATH];
        self = h;
        DisableThreadLibraryCalls(h);
        InitializeCriticalSection(&lock);
        DWORD n = GetEnvironmentVariableW(L"G29FF_LOG", path, MAX_PATH);
        if (n && n < MAX_PATH) dry = _wfopen(path, L"a");
        // Test: direksiyon konumu, -1000..1000.
        if (dry && GetEnvironmentVariableW(L"G29FF_POS", path, MAX_PATH)) { position = _wtoi(path) / 1000.0; fixedPosition = TRUE; }
    } else if (why == DLL_PROCESS_DETACH && exiting && worker) {
        // Oyun kapanırken iş parçacığı çoktan ölmüştür; direksiyonda kuvvet bırakma.
        BYTE c[7] = {0xf3};
        sendCmd(c);
    }
    return TRUE;
}
