#pragma once

// Only this APO's COM and APO registrations are managed here. Selection
// of an endpoint and any changes to its effects are a separate operation.
namespace {
constexpr wchar_t rootKey[] =
    L"SOFTWARE\\Classes\\CLSID\\{4499E87F-C614-4F0C-B551-211641044D54}";
constexpr wchar_t serverKey[] =
    L"SOFTWARE\\Classes\\CLSID\\{4499E87F-C614-4F0C-B551-211641044D54}\\InprocServer32";
bool missing(LONG status) {
    return status == ERROR_FILE_NOT_FOUND || status == ERROR_PATH_NOT_FOUND;
}
LONG setString(HKEY key, LPCWSTR name, LPCWSTR value) {
    return RegSetValueExW(key, name, 0, REG_SZ, reinterpret_cast<const BYTE*>(value),
                         static_cast<DWORD>((wcslen(value) + 1) * sizeof(wchar_t)));
}
HRESULT modulePath(wchar_t (&path)[MAX_PATH]) {
    DWORD n = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), path, MAX_PATH);
    if (!n) return HRESULT_FROM_WIN32(GetLastError());
    if (n >= MAX_PATH) return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
    return S_OK;
}
HRESULT matches(LPCWSTR path) {
    wchar_t current[MAX_PATH]{};
    DWORD bytes = sizeof(current);
    const LONG status = RegGetValueW(HKEY_LOCAL_MACHINE, serverKey, nullptr,
        RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, nullptr, current, &bytes);
    if (missing(status)) return S_FALSE;
    if (status != ERROR_SUCCESS) return HRESULT_FROM_WIN32(status);
    return _wcsicmp(current, path) == 0 ? S_OK : HRESULT_FROM_WIN32(ERROR_ALREADY_EXISTS);
}
HRESULT removeKeys() {
    LONG status = RegDeleteKeyExW(HKEY_LOCAL_MACHINE, serverKey, KEY_WOW64_64KEY, 0);
    if (status && !missing(status)) return HRESULT_FROM_WIN32(status);
    status = RegDeleteKeyExW(HKEY_LOCAL_MACHINE, rootKey, KEY_WOW64_64KEY, 0);
    return missing(status) ? S_OK : HRESULT_FROM_WIN32(status);
}
}

STDAPI DllRegisterServer() {
    wchar_t path[MAX_PATH]{};
    HRESULT hr = modulePath(path);
    if (FAILED(hr)) return hr;
    hr = matches(path);
    if (FAILED(hr)) return hr;
    HKEY key = nullptr;
    DWORD disposition = 0;
    LONG status = RegCreateKeyExW(HKEY_LOCAL_MACHINE, rootKey, 0, nullptr, 0,
        KEY_SET_VALUE | KEY_WOW64_64KEY, nullptr, &key, &disposition);
    if (status != ERROR_SUCCESS) return HRESULT_FROM_WIN32(status);
    const bool created = disposition == REG_CREATED_NEW_KEY;
    if (!created && hr != S_OK) {
        RegCloseKey(key);
        return HRESULT_FROM_WIN32(ERROR_ALREADY_EXISTS);
    }
    status = setString(key, nullptr, L"MixDeck Mic");
    RegCloseKey(key);
    if (!status) {
        status = RegCreateKeyExW(HKEY_LOCAL_MACHINE, serverKey, 0, nullptr, 0,
            KEY_SET_VALUE | KEY_WOW64_64KEY, nullptr, &key, nullptr);
        if (!status) {
            status = setString(key, nullptr, path);
            if (!status) status = setString(key, L"ThreadingModel", L"Both");
            RegCloseKey(key);
        }
    }
    hr = status ? HRESULT_FROM_WIN32(status) : RegisterAPO(mixdeck::properties);
    if (FAILED(hr) && created) {
        const HRESULT rollback = removeKeys();
        if (FAILED(rollback)) return rollback;
    }
    return hr;
}

STDAPI DllUnregisterServer() {
    wchar_t path[MAX_PATH]{};
    HRESULT hr = modulePath(path);
    if (FAILED(hr)) return hr;
    hr = matches(path);
    if (hr == S_FALSE) return S_OK;
    if (FAILED(hr)) return hr;
    hr = UnregisterAPO(__uuidof(mixdeck::MixDeckMic));
    if (FAILED(hr) && hr != HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) &&
        hr != HRESULT_FROM_WIN32(ERROR_PATH_NOT_FOUND)) return hr;
    return removeKeys();
}
