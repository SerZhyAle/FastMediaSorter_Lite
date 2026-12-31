#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN

#include <windows.h>
#include <shellapi.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include "host_config.h"

typedef void (*hostfxr_error_writer_fn)(const wchar_t* message);
typedef hostfxr_error_writer_fn (*hostfxr_set_error_writer_fn)(hostfxr_error_writer_fn error_writer);
typedef void* hostfxr_handle;

struct hostfxr_initialize_parameters {
    size_t size;
    const wchar_t* host_path;
    const wchar_t* dotnet_root;
};

typedef int32_t (*hostfxr_initialize_for_dotnet_command_line_fn)(
    int argc,
    const wchar_t** argv,
    const struct hostfxr_initialize_parameters* parameters,
    hostfxr_handle* host_context_handle);

typedef int32_t (*hostfxr_get_runtime_property_value_fn)(
    const hostfxr_handle host_context_handle,
    const wchar_t* name,
    const wchar_t** value);

typedef int32_t (*hostfxr_set_runtime_property_value_fn)(
    const hostfxr_handle host_context_handle,
    const wchar_t* name,
    const wchar_t* value);

typedef int32_t (*hostfxr_run_app_fn)(const hostfxr_handle host_context_handle);
typedef int32_t (*hostfxr_close_fn)(const hostfxr_handle host_context_handle);

static wchar_t g_last_error[2048];
static size_t g_last_error_len = 0;

static void capture_hostfxr_error(const wchar_t* message) {
    if (message == NULL || message[0] == L'\0') {
        return;
    }
    if (g_last_error_len >= (sizeof(g_last_error) / sizeof(g_last_error[0])) - 2) {
        return;
    }
    if (g_last_error_len > 0) {
        wcsncat_s(g_last_error, sizeof(g_last_error) / sizeof(g_last_error[0]), L"\r\n", _TRUNCATE);
        g_last_error_len = wcslen(g_last_error);
    }
    wcsncat_s(g_last_error, sizeof(g_last_error) / sizeof(g_last_error[0]), message, _TRUNCATE);
    g_last_error_len = wcslen(g_last_error);
}

static wchar_t* get_exe_path(void) {
    DWORD cap = 512;
    for (;;) {
        wchar_t* buf = (wchar_t*)malloc((size_t)cap * sizeof(wchar_t));
        if (buf == NULL) {
            return NULL;
        }
        DWORD copied = GetModuleFileNameW(NULL, buf, cap);
        if (copied == 0) {
            free(buf);
            return NULL;
        }
        if (copied < cap - 1) {
            return buf;
        }
        free(buf);
        if (cap >= 32768) {
            return NULL;
        }
        cap *= 2;
        if (cap > 32768) {
            cap = 32768;
        }
    }
}

static wchar_t* join_path(const wchar_t* dir, const wchar_t* rel) {
    size_t dir_len = wcslen(dir);
    size_t rel_len = wcslen(rel);
    int need_sep = (dir_len > 0 && dir[dir_len - 1] != L'\\' && dir[dir_len - 1] != L'/');
    size_t total = dir_len + (size_t)need_sep + rel_len + 1;
    wchar_t* out = (wchar_t*)malloc(total * sizeof(wchar_t));
    if (out == NULL) {
        return NULL;
    }
    memcpy(out, dir, dir_len * sizeof(wchar_t));
    size_t pos = dir_len;
    if (need_sep) {
        out[pos++] = L'\\';
    }
    memcpy(out + pos, rel, (rel_len + 1) * sizeof(wchar_t));
    return out;
}

static int file_exists(const wchar_t* path) {
    DWORD attrs = GetFileAttributesW(path);
    return (attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) == 0);
}

static int dir_exists(const wchar_t* path) {
    DWORD attrs = GetFileAttributesW(path);
    return (attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0);
}

static int is_gui_errors_disabled(void) {
    wchar_t val[32];
    DWORD n = GetEnvironmentVariableW(L"DOTNET_DISABLE_GUI_ERRORS", val, (DWORD)(sizeof(val) / sizeof(val[0])));
    if (n == 0 || n >= (DWORD)(sizeof(val) / sizeof(val[0]))) {
        return 0;
    }
    return (_wcsicmp(val, L"1") == 0 || _wcsicmp(val, L"true") == 0);
}

static void write_utf8_stderr(const wchar_t* msg) {
    HANDLE hErr = GetStdHandle(STD_ERROR_HANDLE);
    if (hErr == NULL || hErr == INVALID_HANDLE_VALUE) {
        return;
    }
    int utf8_len = WideCharToMultiByte(CP_UTF8, 0, msg, -1, NULL, 0, NULL, NULL);
    if (utf8_len <= 1) {
        return;
    }
    char* utf8 = (char*)malloc((size_t)utf8_len);
    if (utf8 == NULL) {
        return;
    }
    if (WideCharToMultiByte(CP_UTF8, 0, msg, -1, utf8, utf8_len, NULL, NULL) > 1) {
        DWORD written = 0;
        (void)WriteFile(hErr, utf8, (DWORD)(utf8_len - 1), &written, NULL);
    }
    free(utf8);
}

static int report_missing_folder(const wchar_t* exe_name, const wchar_t* missing_rel, const wchar_t* extra_detail) {
    WORD primary_lang = PRIMARYLANGID(GetUserDefaultUILanguage());
    wchar_t msg[4096];

    if (primary_lang == LANG_RUSSIAN) {
        const wchar_t* fmt =
            L"\u042d\u0442\u0443 \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u043c\u0443 (%ls) \u043d\u0435\u043b\u044c\u0437\u044f \u0437\u0430\u043f\u0443\u0441\u043a\u0430\u0442\u044c \u043a\u0430\u043a \u043e\u0434\u0438\u043d \u0441\u043a\u043e\u043f\u0438\u0440\u043e\u0432\u0430\u043d\u043d\u044b\u0439 \u0444\u0430\u0439\u043b.\r\n\r\n"
            L"\u0425\u0440\u0430\u043d\u0438\u0442\u0435 \u0438\u043b\u0438 \u043a\u043e\u043f\u0438\u0440\u0443\u0439\u0442\u0435 \u0432\u0441\u044e \u043f\u0430\u043f\u043a\u0443 \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u043c\u044b \u0446\u0435\u043b\u0438\u043a\u043e\u043c (\u0432\u043a\u043b\u044e\u0447\u0430\u044f \u043f\u043e\u0434\u043f\u0430\u043f\u043a\u0438 \"dotnet\" \u0438 \"app\" \u0438 \u0432\u0441\u0435 \u0444\u0430\u0439\u043b\u044b \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u043c\u044b) \u043b\u0438\u0431\u043e \u043f\u0435\u0440\u0435\u0443\u0441\u0442\u0430\u043d\u043e\u0432\u0438\u0442\u0435 \u043f\u0440\u0438\u043b\u043e\u0436\u0435\u043d\u0438\u0435.\r\n\r\n"
            L"\u041e\u0442\u0441\u0443\u0442\u0441\u0442\u0432\u0443\u0435\u0442: %ls";
        _snwprintf_s(msg, sizeof(msg) / sizeof(msg[0]), _TRUNCATE, fmt, exe_name, missing_rel);
    } else if (primary_lang == LANG_UKRAINIAN) {
        const wchar_t* fmt =
            L"\u0426\u044e \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u0443 (%ls) \u043d\u0435 \u043c\u043e\u0436\u043d\u0430 \u0437\u0430\u043f\u0443\u0441\u043a\u0430\u0442\u0438 \u044f\u043a \u043e\u0434\u0438\u043d \u0441\u043a\u043e\u043f\u0456\u0439\u043e\u0432\u0430\u043d\u0438\u0439 \u0444\u0430\u0439\u043b.\r\n\r\n"
            L"\u0417\u0431\u0435\u0440\u0456\u0433\u0430\u0439\u0442\u0435 \u0430\u0431\u043e \u043a\u043e\u043f\u0456\u044e\u0439\u0442\u0435 \u0432\u0441\u044e \u043f\u0430\u043f\u043a\u0443 \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u0438 \u0446\u0456\u043b\u043a\u043e\u043c (\u0432\u043a\u043b\u044e\u0447\u043d\u043e \u0437 \u043f\u0456\u0434\u043f\u0430\u043f\u043a\u0430\u043c\u0438 \"dotnet\" \u0456 \"app\" \u0442\u0430 \u0432\u0441\u0456\u043c\u0430 \u0444\u0430\u0439\u043b\u0430\u043c\u0438 \u043f\u0440\u043e\u0433\u0440\u0430\u043c\u0438) \u0430\u0431\u043e \u043f\u0435\u0440\u0435\u0432\u0441\u0442\u0430\u043d\u043e\u0432\u0456\u0442\u044c \u0437\u0430\u0441\u0442\u043e\u0441\u0443\u043d\u043e\u043a.\r\n\r\n"
            L"\u0412\u0456\u0434\u0441\u0443\u0442\u043d\u0456\u0439 \u043a\u043e\u043c\u043f\u043e\u043d\u0435\u043d\u0442: %ls";
        _snwprintf_s(msg, sizeof(msg) / sizeof(msg[0]), _TRUNCATE, fmt, exe_name, missing_rel);
    } else {
        const wchar_t* fmt =
            L"This program (%ls) cannot run as a single copied file.\r\n\r\n"
            L"Please keep or copy the entire program folder intact (including the \"dotnet\" and \"app\" subfolders and all program files), or reinstall the application.\r\n\r\n"
            L"Missing: %ls";
        _snwprintf_s(msg, sizeof(msg) / sizeof(msg[0]), _TRUNCATE, fmt, exe_name, missing_rel);
    }

    if (extra_detail != NULL && extra_detail[0] != L'\0') {
        wcsncat_s(msg, sizeof(msg) / sizeof(msg[0]), L"\r\n\r\n", _TRUNCATE);
        wcsncat_s(msg, sizeof(msg) / sizeof(msg[0]), extra_detail, _TRUNCATE);
    }

    write_utf8_stderr(msg);
    write_utf8_stderr(L"\r\n");

    if (!is_gui_errors_disabled()) {
        MessageBoxW(NULL, msg, FMS_APP_DISPLAY_NAME, MB_OK | MB_ICONERROR);
    }
    return 2;
}

static int parse_version_parts(const wchar_t* s, int parts[4]) {
    parts[0] = 0;
    parts[1] = 0;
    parts[2] = 0;
    parts[3] = 0;
    if (s == NULL || s[0] == L'\0') {
        return 0;
    }
    int idx = 0;
    const wchar_t* p = s;
    while (*p != L'\0' && idx < 4) {
        if (*p < L'0' || *p > L'9') {
            return 0;
        }
        long val = 0;
        while (*p >= L'0' && *p <= L'9') {
            val = val * 10 + (long)(*p - L'0');
            if (val > 100000000L) {
                return 0;
            }
            p++;
        }
        parts[idx++] = (int)val;
        if (*p == L'.') {
            p++;
            if (*p == L'\0') {
                return 0;
            }
        } else if (*p != L'\0') {
            break;
        }
    }
    return (idx >= 3);
}

static int compare_versions(const int a[4], const int b[4]) {
    for (int i = 0; i < 4; i++) {
        if (a[i] != b[i]) {
            return (a[i] < b[i]) ? -1 : 1;
        }
    }
    return 0;
}

static wchar_t* find_highest_hostfxr(const wchar_t* exe_dir) {
    wchar_t* fxr_root = join_path(exe_dir, L"dotnet\\host\\fxr");
    if (fxr_root == NULL) {
        return NULL;
    }
    wchar_t* pattern = join_path(fxr_root, L"*");
    if (pattern == NULL) {
        free(fxr_root);
        return NULL;
    }

    WIN32_FIND_DATAW fd;
    HANDLE hFind = FindFirstFileW(pattern, &fd);
    free(pattern);
    if (hFind == INVALID_HANDLE_VALUE) {
        free(fxr_root);
        return NULL;
    }

    int have_best = 0;
    int best_ver[4] = {0, 0, 0, 0};
    wchar_t best_name[MAX_PATH];
    best_name[0] = L'\0';

    do {
        if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0) {
            continue;
        }
        if (wcscmp(fd.cFileName, L".") == 0 || wcscmp(fd.cFileName, L"..") == 0) {
            continue;
        }
        int cur_ver[4];
        if (!parse_version_parts(fd.cFileName, cur_ver)) {
            continue;
        }
        wchar_t* ver_dir = join_path(fxr_root, fd.cFileName);
        if (ver_dir == NULL) {
            continue;
        }
        wchar_t* dll = join_path(ver_dir, L"hostfxr.dll");
        free(ver_dir);
        if (dll == NULL) {
            continue;
        }
        int ok = file_exists(dll);
        free(dll);
        if (!ok) {
            continue;
        }
        if (!have_best || compare_versions(cur_ver, best_ver) > 0) {
            have_best = 1;
            memcpy(best_ver, cur_ver, sizeof(best_ver));
            wcsncpy_s(best_name, MAX_PATH, fd.cFileName, _TRUNCATE);
        }
    } while (FindNextFileW(hFind, &fd));

    FindClose(hFind);

    if (!have_best) {
        free(fxr_root);
        return NULL;
    }

    wchar_t* best_dir = join_path(fxr_root, best_name);
    free(fxr_root);
    if (best_dir == NULL) {
        return NULL;
    }
    wchar_t* best_dll = join_path(best_dir, L"hostfxr.dll");
    free(best_dir);
    return best_dll;
}

static int path_list_contains_dir(const wchar_t* list, const wchar_t* dir_with_slash) {
    if (list == NULL || list[0] == L'\0') {
        return 0;
    }
    size_t dir_len = wcslen(dir_with_slash);
    size_t dir_no_slash_len = (dir_len > 0 && dir_with_slash[dir_len - 1] == L'\\') ? dir_len - 1 : dir_len;
    const wchar_t* p = list;
    while (*p != L'\0') {
        while (*p == L';') {
            p++;
        }
        const wchar_t* start = p;
        while (*p != L'\0' && *p != L';') {
            p++;
        }
        size_t seg_len = (size_t)(p - start);
        if (seg_len == dir_len && _wcsnicmp(start, dir_with_slash, dir_len) == 0) {
            return 1;
        }
        if (seg_len == dir_no_slash_len && _wcsnicmp(start, dir_with_slash, dir_no_slash_len) == 0) {
            return 1;
        }
    }
    return 0;
}

int WINAPI wWinMain(HINSTANCE hInst, HINSTANCE hPrev, LPWSTR lpCmdLine, int nCmdShow) {
    (void)hInst;
    (void)hPrev;
    (void)lpCmdLine;
    (void)nCmdShow;

    wchar_t* exe_path = get_exe_path();
    if (exe_path == NULL) {
        return report_missing_folder(FMS_APP_DISPLAY_NAME, L"dotnet\\host\\fxr\\<version>\\hostfxr.dll", NULL);
    }

    size_t exe_len = wcslen(exe_path);
    wchar_t* exe_dir = (wchar_t*)malloc((exe_len + 2) * sizeof(wchar_t));
    wchar_t* exe_dir_slash = (wchar_t*)malloc((exe_len + 3) * sizeof(wchar_t));
    if (exe_dir == NULL || exe_dir_slash == NULL) {
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return 2;
    }

    wcscpy_s(exe_dir, exe_len + 2, exe_path);
    wchar_t* last_sep = wcsrchr(exe_dir, L'\\');
    wchar_t* last_fwd = wcsrchr(exe_dir, L'/');
    if (last_fwd != NULL && (last_sep == NULL || last_fwd > last_sep)) {
        last_sep = last_fwd;
    }
    const wchar_t* exe_name = exe_path;
    if (last_sep != NULL) {
        exe_name = exe_path + (size_t)(last_sep - exe_dir) + 1;
        if (last_sep == exe_dir + 2 && exe_dir[1] == L':') {
            last_sep[1] = L'\0';
        } else {
            *last_sep = L'\0';
        }
    }
    size_t dir_len = wcslen(exe_dir);
    memcpy(exe_dir_slash, exe_dir, dir_len * sizeof(wchar_t));
    if (dir_len > 0 && exe_dir[dir_len - 1] != L'\\' && exe_dir[dir_len - 1] != L'/') {
        exe_dir_slash[dir_len] = L'\\';
        exe_dir_slash[dir_len + 1] = L'\0';
    } else {
        exe_dir_slash[dir_len] = L'\0';
    }

    /* Pre-validate required shared runtime and app files before touching .NET. */
    wchar_t* hostfxr_path = find_highest_hostfxr(exe_dir);
    if (hostfxr_path == NULL) {
        int rc = report_missing_folder(exe_name, L"dotnet\\host\\fxr\\<version>\\hostfxr.dll", NULL);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }

    wchar_t* shared_netcore = join_path(exe_dir, L"dotnet\\shared\\Microsoft.NETCore.App");
    wchar_t* shared_desktop = join_path(exe_dir, L"dotnet\\shared\\Microsoft.WindowsDesktop.App");
    if (shared_netcore == NULL || shared_desktop == NULL || !dir_exists(shared_netcore) || !dir_exists(shared_desktop)) {
        int rc = report_missing_folder(exe_name, L"dotnet\\shared\\", NULL);
        free(shared_netcore);
        free(shared_desktop);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }
    free(shared_netcore);
    free(shared_desktop);

    wchar_t* app_dll_rel = join_path(L"app", FMS_APP_DLL_NAME);
    wchar_t* app_dll_path = (app_dll_rel != NULL) ? join_path(exe_dir, app_dll_rel) : NULL;
    if (app_dll_path == NULL || !file_exists(app_dll_path)) {
        int rc = report_missing_folder(exe_name, (app_dll_rel != NULL) ? app_dll_rel : L"app\\", NULL);
        free(app_dll_path);
        free(app_dll_rel);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }

    wchar_t* app_cfg_rel = join_path(L"app", FMS_APP_CONFIG_NAME);
    wchar_t* app_cfg_path = (app_cfg_rel != NULL) ? join_path(exe_dir, app_cfg_rel) : NULL;
    if (app_cfg_path == NULL || !file_exists(app_cfg_path)) {
        int rc = report_missing_folder(exe_name, (app_cfg_rel != NULL) ? app_cfg_rel : L"app\\", NULL);
        free(app_cfg_path);
        free(app_cfg_rel);
        free(app_dll_path);
        free(app_dll_rel);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }
    free(app_cfg_path);
    free(app_cfg_rel);
    free(app_dll_rel);

    wchar_t* dotnet_root = join_path(exe_dir, L"dotnet");
    if (dotnet_root == NULL) {
        free(app_dll_path);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return 2;
    }

    /* Ensure native DLL probes find root libraries (Magick.Native, pdfium) and skip CWD. */
    (void)SetDllDirectoryW(exe_dir);

    HMODULE hFxr = LoadLibraryExW(hostfxr_path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (hFxr == NULL) {
        int rc = report_missing_folder(exe_name, L"dotnet\\host\\fxr\\<version>\\hostfxr.dll", NULL);
        free(dotnet_root);
        free(app_dll_path);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }

    hostfxr_set_error_writer_fn fn_set_error_writer = NULL;
    hostfxr_initialize_for_dotnet_command_line_fn fn_init = NULL;
    hostfxr_get_runtime_property_value_fn fn_get_prop = NULL;
    hostfxr_set_runtime_property_value_fn fn_set_prop = NULL;
    hostfxr_run_app_fn fn_run = NULL;
    hostfxr_close_fn fn_close = NULL;

    FARPROC p;
    p = GetProcAddress(hFxr, "hostfxr_set_error_writer");
    memcpy(&fn_set_error_writer, &p, sizeof(p));
    p = GetProcAddress(hFxr, "hostfxr_initialize_for_dotnet_command_line");
    memcpy(&fn_init, &p, sizeof(p));
    p = GetProcAddress(hFxr, "hostfxr_get_runtime_property_value");
    memcpy(&fn_get_prop, &p, sizeof(p));
    p = GetProcAddress(hFxr, "hostfxr_set_runtime_property_value");
    memcpy(&fn_set_prop, &p, sizeof(p));
    p = GetProcAddress(hFxr, "hostfxr_run_app");
    memcpy(&fn_run, &p, sizeof(p));
    p = GetProcAddress(hFxr, "hostfxr_close");
    memcpy(&fn_close, &p, sizeof(p));

    if (fn_init == NULL || fn_get_prop == NULL || fn_set_prop == NULL || fn_run == NULL || fn_close == NULL) {
        int rc = report_missing_folder(exe_name, L"dotnet\\host\\fxr\\<version>\\hostfxr.dll", NULL);
        FreeLibrary(hFxr);
        free(dotnet_root);
        free(app_dll_path);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }

    if (fn_set_error_writer != NULL) {
        (void)fn_set_error_writer(capture_hostfxr_error);
    }

    int argc = 0;
    LPWSTR* raw_argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (raw_argv == NULL || argc < 1) {
        argc = 1;
    }

    const wchar_t** host_argv = (const wchar_t**)malloc((size_t)argc * sizeof(wchar_t*));
    if (host_argv == NULL) {
        if (raw_argv != NULL) {
            LocalFree(raw_argv);
        }
        FreeLibrary(hFxr);
        free(dotnet_root);
        free(app_dll_path);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return 2;
    }
    host_argv[0] = app_dll_path;
    for (int i = 1; i < argc; i++) {
        host_argv[i] = raw_argv[i];
    }

    struct hostfxr_initialize_parameters params;
    params.size = sizeof(params);
    params.host_path = exe_path;
    params.dotnet_root = dotnet_root;

    hostfxr_handle handle = NULL;
    int32_t init_rc = fn_init(argc, host_argv, &params, &handle);
    free(host_argv);
    if (raw_argv != NULL) {
        LocalFree(raw_argv);
    }

    if (init_rc < 0 || handle == NULL) {
        int rc = report_missing_folder(exe_name, L"dotnet\\shared\\", g_last_error);
        if (handle != NULL) {
            (void)fn_close(handle);
        }
        FreeLibrary(hFxr);
        free(dotnet_root);
        free(app_dll_path);
        free(hostfxr_path);
        free(exe_path);
        free(exe_dir);
        free(exe_dir_slash);
        return rc;
    }

    (void)fn_set_prop(handle, L"APP_CONTEXT_BASE_DIRECTORY", exe_dir_slash);

    const wchar_t* existing_native_dirs = NULL;
    int32_t get_rc = fn_get_prop(handle, L"NATIVE_DLL_SEARCH_DIRECTORIES", &existing_native_dirs);
    if (get_rc == 0 && existing_native_dirs != NULL && existing_native_dirs[0] != L'\0') {
        if (!path_list_contains_dir(existing_native_dirs, exe_dir_slash)) {
            size_t a_len = wcslen(exe_dir_slash);
            size_t b_len = wcslen(existing_native_dirs);
            wchar_t* merged = (wchar_t*)malloc((a_len + 1 + b_len + 1) * sizeof(wchar_t));
            if (merged != NULL) {
                memcpy(merged, exe_dir_slash, a_len * sizeof(wchar_t));
                merged[a_len] = L';';
                memcpy(merged + a_len + 1, existing_native_dirs, (b_len + 1) * sizeof(wchar_t));
                (void)fn_set_prop(handle, L"NATIVE_DLL_SEARCH_DIRECTORIES", merged);
                free(merged);
            }
        }
    } else {
        (void)fn_set_prop(handle, L"NATIVE_DLL_SEARCH_DIRECTORIES", exe_dir_slash);
    }

    int32_t run_rc = fn_run(handle);
    (void)fn_close(handle);

    free(dotnet_root);
    free(app_dll_path);
    free(hostfxr_path);
    free(exe_path);
    free(exe_dir);
    free(exe_dir_slash);
    return (int)run_rc;
}
