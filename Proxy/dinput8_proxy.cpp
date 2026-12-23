// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
//
// Injustice 2 Korean Patch Modernization -- Non-Invasive dinput8.dll Proxy
// Purpose:
//   1. Forwards all standard DirectInput 8 exports to System32\dinput8.dll.
//   2. Bypasses runtime ContentValidationData chunk-hash checks in memory so
//      Injustice2.exe, ContentValidationData.txt, and X64TOC.txt stay 100% vanilla.
//   3. Redirects the hardcoded font preload string "ui_c_inGameFonts_chi" -> "ui_c_inGameFonts_kor"
//      in memory so Asset\ui_c_inGameFonts_kor.xxx is preloaded without touching _chi.xxx.
//   4. Prevents profile-load SetLanguage("DEF") from resetting -LANGUAGEFORCOOKING=kor back to ENG.
//   5. Makes GetLanguageCode(Subtitle, DEF) return appGetLanguage() ("kor") instead of Steam's "ENG",
//      so Story Mode cutscene and dialogue subtitles load from Coalesced.KOR without touching Coalesced.ENG.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <unknwn.h>
#include <stdint.h>

extern "C" {
#pragma function(memset)
void* __cdecl memset(void* dst, int val, size_t count) {
    auto* p = reinterpret_cast<volatile unsigned char*>(dst);
    while (count--) *p++ = static_cast<unsigned char>(val);
    return dst;
}
#pragma function(memcpy)
void* __cdecl memcpy(void* dst, const void* src, size_t count) {
    auto* d = reinterpret_cast<volatile unsigned char*>(dst);
    auto* s = reinterpret_cast<const unsigned char*>(src);
    while (count--) *d++ = *s++;
    return dst;
}
}

static HMODULE g_realDinput8 = nullptr;

using FnDirectInput8Create  = HRESULT(WINAPI*)(HINSTANCE, DWORD, REFIID, LPVOID*, LPUNKNOWN);
using FnDllCanUnloadNow     = HRESULT(WINAPI*)();
using FnDllGetClassObject   = HRESULT(WINAPI*)(REFCLSID, REFIID, LPVOID*);
using FnDllRegisterServer   = HRESULT(WINAPI*)();
using FnDllUnregisterServer = HRESULT(WINAPI*)();
using FnGetdfDIJoystick     = void*(WINAPI*)();

static FnDirectInput8Create  pDirectInput8Create  = nullptr;
static FnDllCanUnloadNow     pDllCanUnloadNow     = nullptr;
static FnDllGetClassObject   pDllGetClassObject   = nullptr;
static FnDllRegisterServer   pDllRegisterServer   = nullptr;
static FnDllUnregisterServer pDllUnregisterServer = nullptr;
static FnGetdfDIJoystick     pGetdfDIJoystick     = nullptr;

static bool EnsureRealDinput8Loaded() {
    if (g_realDinput8) return true;
    wchar_t sysDir[MAX_PATH] = {};
    UINT len = GetSystemDirectoryW(sysDir, MAX_PATH);
    if (len == 0 || len + 16 >= MAX_PATH) return false;
    wchar_t fullPath[MAX_PATH] = {};
    for (UINT i = 0; i < len; ++i) fullPath[i] = sysDir[i];
    const wchar_t* suffix = L"\\dinput8.dll";
    UINT j = 0;
    while (suffix[j]) { fullPath[len + j] = suffix[j]; ++j; }
    fullPath[len + j] = L'\0';

    g_realDinput8 = LoadLibraryW(fullPath);
    if (!g_realDinput8) return false;

    pDirectInput8Create   = reinterpret_cast<FnDirectInput8Create>(GetProcAddress(g_realDinput8, "DirectInput8Create"));
    pDllCanUnloadNow      = reinterpret_cast<FnDllCanUnloadNow>(GetProcAddress(g_realDinput8, "DllCanUnloadNow"));
    pDllGetClassObject    = reinterpret_cast<FnDllGetClassObject>(GetProcAddress(g_realDinput8, "DllGetClassObject"));
    pDllRegisterServer    = reinterpret_cast<FnDllRegisterServer>(GetProcAddress(g_realDinput8, "DllRegisterServer"));
    pDllUnregisterServer  = reinterpret_cast<FnDllUnregisterServer>(GetProcAddress(g_realDinput8, "DllUnregisterServer"));
    pGetdfDIJoystick      = reinterpret_cast<FnGetdfDIJoystick>(GetProcAddress(g_realDinput8, "GetdfDIJoystick"));
    return true;
}

static bool PatchBytes(uint8_t* addr, const uint8_t* patch, size_t len, bool isCode) {
    DWORD oldProtect = 0;
    if (!VirtualProtect(addr, len, isCode ? PAGE_EXECUTE_READWRITE : PAGE_READWRITE, &oldProtect))
        return false;
    for (size_t i = 0; i < len; ++i) addr[i] = patch[i];
    DWORD dummy = 0;
    VirtualProtect(addr, len, oldProtect, &dummy);
    if (isCode) FlushInstructionCache(GetCurrentProcess(), addr, len);
    return true;
}

static uint8_t* FindUniquePattern(uint8_t* start, size_t size, const uint8_t* pat, size_t patLen) {
    uint8_t* match = nullptr;
    size_t hits = 0;
    for (size_t i = 0; i + patLen <= size; ++i) {
        if (start[i] != pat[0]) continue;
        bool ok = true;
        for (size_t j = 1; j < patLen; ++j) {
            if (start[i + j] != pat[j]) { ok = false; break; }
        }
        if (ok) {
            match = start + i;
            ++hits;
        }
    }
    return (hits == 1) ? match : nullptr;
}

static bool CmdLineHasKorLang() {
    const wchar_t* cmd = GetCommandLineW();
    if (!cmd) return false;
    // Case-insensitive search for "languageforcooking=kor"
    const wchar_t* needle = L"languageforcooking=kor";
    for (size_t i = 0; cmd[i]; ++i) {
        size_t j = 0;
        while (needle[j]) {
            wchar_t c = cmd[i + j];
            if (!c) break;
            if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c + 32);
            if (c != needle[j]) break;
            ++j;
        }
        if (!needle[j]) return true;
    }
    return false;
}

static void WriteLine(HANDLE hFile, const char* s) {
    DWORD len = 0;
    while (s[len]) ++len;
    DWORD written = 0;
    WriteFile(hFile, s, len, &written, nullptr);
}

static void WriteDiagLog(HINSTANCE hSelf, bool bypassOk, bool fontRedirectOk, bool langLockOk, bool subLangOk, bool hasKorArg) {
    wchar_t envBuf[8] = {};
    if (GetEnvironmentVariableW(L"IJ2_KOR_LOG", envBuf, 8) == 0 || envBuf[0] == L'0') return;

    wchar_t path[MAX_PATH] = {};
    DWORD len = GetModuleFileNameW(hSelf, path, MAX_PATH);
    if (len == 0 || len + 16 >= MAX_PATH) return;
    DWORD slash = len;
    while (slash > 0 && path[slash - 1] != L'\\' && path[slash - 1] != L'/') --slash;
    const wchar_t* name = L"dinput8_kor.log";
    DWORD j = 0;
    while (name[j] && slash + j + 1 < MAX_PATH) { path[slash + j] = name[j]; ++j; }
    path[slash + j] = L'\0';

    HANDLE hFile = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (hFile == INVALID_HANDLE_VALUE) return;

    WriteLine(hFile, bypassOk       ? "verify_bypass=OK\r\n"         : "verify_bypass=FAIL\r\n");
    WriteLine(hFile, fontRedirectOk ? "font_preload_redirect=OK\r\n" : "font_preload_redirect=FAIL\r\n");
    WriteLine(hFile, hasKorArg      ? "cmdline_kor=YES\r\n"          : "cmdline_kor=NO\r\n");
    WriteLine(hFile, langLockOk     ? "setlang_lock=OK\r\n"          : "setlang_lock=SKIP_OR_FAIL\r\n");
    WriteLine(hFile, subLangOk      ? "sublang_kor=OK\r\n"           : "sublang_kor=SKIP_OR_FAIL\r\n");
    CloseHandle(hFile);
}

static void ApplyRuntimePatches(HINSTANCE hSelf) {
    HMODULE hExe = GetModuleHandleW(nullptr);
    if (!hExe) return;

    auto* base = reinterpret_cast<uint8_t*>(hExe);
    auto* dos = reinterpret_cast<IMAGE_DOS_HEADER*>(base);
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return;

    auto* nt = reinterpret_cast<IMAGE_NT_HEADERS64*>(base + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE) return;

    IMAGE_SECTION_HEADER* sec = IMAGE_FIRST_SECTION(nt);
    uint8_t* textStart = nullptr;  size_t textSize = 0;
    uint8_t* rdataStart = nullptr; size_t rdataSize = 0;
    for (WORD i = 0; i < nt->FileHeader.NumberOfSections; ++i) {
        if (sec[i].Name[0] == '.' && sec[i].Name[1] == 't' && sec[i].Name[2] == 'e') {
            textStart = base + sec[i].VirtualAddress;
            textSize = sec[i].Misc.VirtualSize;
        } else if (sec[i].Name[0] == '.' && sec[i].Name[1] == 'r' && sec[i].Name[2] == 'd' && sec[i].Name[3] == 'a') {
            rdataStart = base + sec[i].VirtualAddress;
            rdataSize = sec[i].Misc.VirtualSize;
        }
    }

    // 1. Bypass ContentValidation::VerifyChunkHash (RVA 0x02218DD0) -> mov eax, 1; ret
    bool bypassOk = false;
    if (textStart && textSize >= 64) {
        static const uint8_t kSig[] = {
            0x48, 0x89, 0x54, 0x24, 0x10,
            0x53, 0x55, 0x56, 0x57,
            0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57,
            0x48, 0x83, 0xEC, 0x48,
            0x48, 0xC7, 0x44, 0x24, 0x20, 0xFE, 0xFF, 0xFF, 0xFF,
            0x4D, 0x8B, 0xE1,
            0x49, 0x8B, 0xE8,
            0x48, 0x8B, 0xFA,
            0x4C, 0x8B, 0xF9,
            0x48, 0x8D, 0x99, 0xD0, 0x00, 0x00, 0x00
        };
        uint8_t* fn = FindUniquePattern(textStart, textSize, kSig, sizeof(kSig));
        if (fn) {
            static const uint8_t kPatch[6] = { 0xB8, 0x01, 0x00, 0x00, 0x00, 0xC3 };
            bypassOk = PatchBytes(fn, kPatch, sizeof(kPatch), true);
        }
    }

    // 2. Redirect hardcoded font preload string "ui_c_inGameFonts_chi\0" -> "ui_c_inGameFonts_kor\0"
    bool fontRedirectOk = false;
    if (rdataStart && rdataSize >= 32) {
        static const uint8_t kChiFont[] = "ui_c_inGameFonts_chi";
        static const uint8_t kKorFont[] = "ui_c_inGameFonts_kor";
        uint8_t* strAddr = FindUniquePattern(rdataStart, rdataSize, kChiFont, sizeof(kChiFont));
        if (strAddr) {
            fontRedirectOk = PatchBytes(strAddr, kKorFont, sizeof(kKorFont), false);
        }
    }

    // 3. When launched with -LANGUAGEFORCOOKING=kor, lock language against SetLanguage("DEF")->"ENG" reset
    //    Target: void SetLanguage(const char* lang) at RVA 0x00EE0270 -> ret (0xC3)
    bool hasKorArg = CmdLineHasKorLang();
    bool langLockOk = false;
    bool subLangOk = false;
    if (hasKorArg && textStart && textSize >= 64) {
        static const uint8_t kSetLangSig[] = {
            0x40, 0x57, 0x48, 0x83, 0xEC, 0x40,
            0x48, 0xC7, 0x44, 0x24, 0x20, 0xFE, 0xFF, 0xFF, 0xFF,
            0x48, 0x89, 0x5C, 0x24, 0x50,
            0x48, 0x8B, 0xD9,
            0x48, 0x8D, 0x0D, 0x12, 0xEE, 0x5D, 0x03,
            0xE8, 0x6D
        };
        uint8_t* fnSetLang = FindUniquePattern(textStart, textSize, kSetLangSig, sizeof(kSetLangSig));
        if (fnSetLang) {
            static const uint8_t kRet[1] = { 0xC3 };
            langLockOk = PatchBytes(fnSetLang, kRet, sizeof(kRet), true);
        }

        // 4. Make GetLanguageCode(Subtitle, DEF) at RVA 0x005DB89E return appGetLanguage() ("kor")
        //    instead of falling back to Steam's "ENG" when appGetLanguage() doesn't contain "DEF".
        //    AudioLanguage (ecx == 0) bypasses this branch earlier, keeping English voice audio intact.
        static const uint8_t kSubLangSig[] = {
            0x48, 0x8D, 0x15, 0xD7, 0x0B, 0xB6, 0x02,
            0xFF, 0x15, 0x1D, 0xC6, 0xAD, 0x02,
            0x48, 0x85, 0xC0,
            0x74, 0x1B,
            0x85, 0xFF,
            0x48, 0x0F, 0x45, 0xDD,
            0x2B, 0xC3,
            0x83, 0xF8, 0xFF,
            0x74, 0x0E,
            0x48, 0x8D, 0x0D, 0xDC, 0x37, 0xEE, 0x03,
            0xE8, 0x37, 0x32, 0xC8, 0x01
        };
        uint8_t* subLangBranch = FindUniquePattern(textStart, textSize, kSubLangSig, sizeof(kSubLangSig));
        if (subLangBranch) {
            // At +16 (RVA 0x005DB8AE): change `74 1B` (je 0x5DB8CB) -> `EB 0D` (jmp 0x5DB8BD)
            static const uint8_t kJmpAppLang[2] = { 0xEB, 0x0D };
            subLangOk = PatchBytes(subLangBranch + 16, kJmpAppLang, sizeof(kJmpAppLang), true);
        }
    }

    WriteDiagLog(hSelf, bypassOk, fontRedirectOk, langLockOk, subLangOk, hasKorArg);
}

extern "C" {
HRESULT WINAPI Proxy_DirectInput8Create(HINSTANCE hinst, DWORD dwVersion, REFIID riidltf, LPVOID* ppvOut, LPUNKNOWN punkOuter) {
    if (!EnsureRealDinput8Loaded() || !pDirectInput8Create) return E_FAIL;
    return pDirectInput8Create(hinst, dwVersion, riidltf, ppvOut, punkOuter);
}

HRESULT WINAPI Proxy_DllCanUnloadNow() {
    if (!EnsureRealDinput8Loaded() || !pDllCanUnloadNow) return S_FALSE;
    return pDllCanUnloadNow();
}

HRESULT WINAPI Proxy_DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (!EnsureRealDinput8Loaded() || !pDllGetClassObject) return CLASS_E_CLASSNOTAVAILABLE;
    return pDllGetClassObject(rclsid, riid, ppv);
}

HRESULT WINAPI Proxy_DllRegisterServer() {
    if (!EnsureRealDinput8Loaded() || !pDllRegisterServer) return E_FAIL;
    return pDllRegisterServer();
}

HRESULT WINAPI Proxy_DllUnregisterServer() {
    if (!EnsureRealDinput8Loaded() || !pDllUnregisterServer) return E_FAIL;
    return pDllUnregisterServer();
}

void* WINAPI Proxy_GetdfDIJoystick() {
    if (!EnsureRealDinput8Loaded() || !pGetdfDIJoystick) return nullptr;
    return pGetdfDIJoystick();
}
} // extern "C"

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved) {
    if (fdwReason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hinstDLL);
        ApplyRuntimePatches(hinstDLL);
    } else if (fdwReason == DLL_PROCESS_DETACH) {
        if (g_realDinput8 && !lpvReserved) {
            FreeLibrary(g_realDinput8);
            g_realDinput8 = nullptr;
        }
    }
    return TRUE;
}
