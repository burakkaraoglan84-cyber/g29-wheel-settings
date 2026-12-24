// SPDX-License-Identifier: GPL-2.0-or-later
// Bir oyun gibi DirectInput üzerinden G29'a efekt yollar. G29FF_LOG ayarlı değilse çalışmaz: direksiyona dokunmaz.
#define DIRECTINPUT_VERSION 0x0800
#define COBJMACROS
#include <windows.h>
#include <dinput.h>
#include <stdio.h>
static GUID guid; static int found;
static BOOL CALLBACK each(const DIDEVICEINSTANCEW *d, void *x) {
    (void)x;
    if (d->guidProduct.Data1 == 0xC24F046D) { guid = d->guidInstance; found = 1; wprintf(L"bulundu ffdriver=%08lx\n", d->guidFFDriver.Data1); return DIENUM_STOP; }
    return DIENUM_CONTINUE;
}
#define CHECK(name, e) do { HRESULT h = (e); printf("%-26s %08lx%s\n", name, h, FAILED(h) ? "  HATA" : ""); if (FAILED(h)) bad++; } while (0)
int main(void) {
    IDirectInput8W *di; IDirectInputDevice8W *dev; IDirectInputEffect *fx = 0, *sp = 0, *sine = 0; int bad = 0;
    if (!GetEnvironmentVariableA("G29FF_LOG", 0, 0)) { puts("G29FF_LOG yok, cikiliyor"); return 2; }
    HWND w = CreateWindowW(L"STATIC", L"t", 0, 0, 0, 10, 10, 0, 0, GetModuleHandleW(0), 0);
    CHECK("DirectInput8Create", DirectInput8Create(GetModuleHandleW(0), DIRECTINPUT_VERSION, &IID_IDirectInput8W, (void **)&di, 0));
    IDirectInput8_EnumDevices(di, DI8DEVCLASS_GAMECTRL, each, 0, DIEDFL_ATTACHEDONLY | DIEDFL_FORCEFEEDBACK);
    if (!found) { puts("kuvvet destekli G29 bulunamadi  HATA"); return 1; }
    CHECK("CreateDevice", IDirectInput8_CreateDevice(di, &guid, &dev, 0)); if (bad) return bad;
    CHECK("SetDataFormat", IDirectInputDevice8_SetDataFormat(dev, &c_dfDIJoystick2));
    CHECK("SetCooperativeLevel", IDirectInputDevice8_SetCooperativeLevel(dev, w, DISCL_EXCLUSIVE | DISCL_BACKGROUND));
    DIPROPDWORD p = {{sizeof p, sizeof(DIPROPHEADER), 0, DIPH_DEVICE}, FALSE};
    CHECK("autocenter off", IDirectInputDevice8_SetProperty(dev, DIPROP_AUTOCENTER, &p.diph));
    CHECK("Acquire", IDirectInputDevice8_Acquire(dev));
    DWORD axis = DIJOFS_X; LONG dir = 1; DICONSTANTFORCE cf = {GetEnvironmentVariableA("G29FF_CRASH", 0, 0) ? 10000 : 5000};
    DIEFFECT e = {0}; e.dwSize = sizeof e; e.dwFlags = DIEFF_CARTESIAN | DIEFF_OBJECTOFFSETS; e.dwDuration = INFINITE; e.dwGain = 10000;
    e.dwTriggerButton = DIEB_NOTRIGGER; e.cAxes = 1; e.rgdwAxes = &axis; e.rglDirection = &dir; e.cbTypeSpecificParams = sizeof cf; e.lpvTypeSpecificParams = &cf;
    CHECK("CreateEffect sabit", IDirectInputDevice8_CreateEffect(dev, &GUID_ConstantForce, &e, &fx, 0));
    if (fx) { CHECK("Start", IDirectInputEffect_Start(fx, 1, 0)); Sleep(80);
        cf.lMagnitude = -2500; CHECK("SetParameters", IDirectInputEffect_SetParameters(fx, &e, DIEP_TYPESPECIFICPARAMS)); Sleep(80);
        dir = -1; CHECK("yon degistir", IDirectInputEffect_SetParameters(fx, &e, DIEP_DIRECTION)); Sleep(80); dir = 1;
        CHECK("Stop", IDirectInputEffect_Stop(fx)); }
    DICONDITION c = {0, 6000, 6000, 8000, 8000, 0}; e.cbTypeSpecificParams = sizeof c; e.lpvTypeSpecificParams = &c;
    CHECK("CreateEffect yay", IDirectInputDevice8_CreateEffect(dev, &GUID_Spring, &e, &sp, 0));
    if (sp) { CHECK("Start yay", IDirectInputEffect_Start(sp, 1, 0)); Sleep(60); CHECK("Stop yay", IDirectInputEffect_Stop(sp)); }
    // Sınırı 0 olan direnç hiç hissedilmemeli.
    IDirectInputEffect *da = 0; DICONDITION z = {0, 3000, 3000, 0, 0, 0}; e.lpvTypeSpecificParams = &z;
    CHECK("CreateEffect sinir 0", IDirectInputDevice8_CreateEffect(dev, &GUID_Damper, &e, &da, 0));
    if (da) { CHECK("Start sinir 0", IDirectInputEffect_Start(da, 1, 0)); Sleep(60); IDirectInputEffect_Stop(da); }
    DIPERIODIC per = {3000, 0, 0, 50000}; e.cbTypeSpecificParams = sizeof per; e.lpvTypeSpecificParams = &per; e.dwDuration = 200000;
    CHECK("CreateEffect sinus", IDirectInputDevice8_CreateEffect(dev, &GUID_Sine, &e, &sine, 0));
    if (sine) { CHECK("Start sinus", IDirectInputEffect_Start(sine, 1, 0)); Sleep(300); DWORD st = 9; CHECK("durum", IDirectInputEffect_GetEffectStatus(sine, &st)); printf("bitti mi: %s\n", st ? "hayir  HATA" : "evet"); }
    IDirectInputDevice8_Unacquire(dev); IDirectInputDevice8_Release(dev); IDirectInput8_Release(di);
    printf("hata sayisi %d\n", bad); return bad;
}
