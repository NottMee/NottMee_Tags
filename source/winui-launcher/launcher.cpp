#define UNICODE
#define _UNICODE
#include <windows.h>
#include <filesystem>
#include <string>
#include <vector>

#ifndef LAUNCH_VERSION
#define LAUNCH_VERSION L"v0.7.0-dev"
#endif

namespace fs = std::filesystem;

static void Fail(const std::wstring& message) {
    MessageBoxW(nullptr, message.c_str(), L"NottMee Tags", MB_OK | MB_ICONERROR);
}

static std::wstring LocalData() {
    wchar_t buffer[32768]{};
    const DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", buffer, 32768);
    return n && n < 32768 ? std::wstring(buffer, n) : std::wstring();
}

static std::wstring ModuleFolder() {
    wchar_t buffer[32768]{};
    const DWORD n = GetModuleFileNameW(nullptr, buffer, 32768);
    if (!n || n >= 32768) return {};
    fs::path path(std::wstring(buffer, n));
    return path.parent_path().wstring();
}

static bool WritePackage(const fs::path& file) {
    HMODULE module = GetModuleHandleW(nullptr);
    HRSRC res = FindResourceW(module, MAKEINTRESOURCEW(101), RT_RCDATA);
    if (!res) return false;
    HGLOBAL loaded = LoadResource(module, res);
    const void* data = LockResource(loaded);
    const DWORD size = SizeofResource(module, res);
    if (!data || !size) return false;
    HANDLE out = CreateFileW(file.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_TEMPORARY, nullptr);
    if (out == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    const bool ok = WriteFile(out, data, size, &written, nullptr) && written == size && FlushFileBuffers(out);
    CloseHandle(out);
    return ok;
}

static bool ExtractPackage(const fs::path& archive, const fs::path& destination) {
    std::wstring command = L"\"C:\\Windows\\System32\\tar.exe\" -xf \"" + archive.wstring() + L"\" -C \"" + destination.wstring() + L"\"";
    std::vector<wchar_t> mutableCommand(command.begin(), command.end());
    mutableCommand.push_back(L'\0');
    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    startup.dwFlags = STARTF_USESHOWWINDOW;
    startup.wShowWindow = SW_HIDE;
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(L"C:\\Windows\\System32\\tar.exe", mutableCommand.data(), nullptr, nullptr, FALSE,
                        CREATE_NO_WINDOW, nullptr, nullptr, &startup, &process)) return false;
    WaitForSingleObject(process.hProcess, INFINITE);
    DWORD code = 1;
    GetExitCodeProcess(process.hProcess, &code);
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return code == 0;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    try {
        const std::wstring local = LocalData();
        const std::wstring moduleFolder = ModuleFolder();
        if (local.empty() || moduleFolder.empty()) {
            Fail(L"无法确定程序目录或用户 AppData 目录。");
            return 1;
        }
        const fs::path appRoot = fs::path(local) / L"NottMee_Tags" / L"Modern" / LAUNCH_VERSION;
        const fs::path appExe = appRoot / L"NottMee_Tags_Modern.exe";
        const fs::path ready = appRoot / L".package-ready";
        if (!fs::exists(ready) || !fs::exists(appExe)) {
            const fs::path staging = appRoot.wstring() + L".staging";
            std::error_code ec;
            fs::remove_all(staging, ec);
            fs::create_directories(staging);
            const fs::path archive = staging / L"package.zip";
            if (!WritePackage(archive) || !ExtractPackage(archive, staging) || !fs::exists(staging / L"NottMee_Tags_Modern.exe")) {
                Fail(L"无法解压 WinUI 运行文件。请确认系统 tar.exe 可用，并且 AppData 磁盘有足够空间。");
                return 2;
            }
            fs::remove(archive, ec);
            fs::create_directories(appRoot.parent_path());
            fs::remove_all(appRoot, ec);
            fs::rename(staging, appRoot);
            HANDLE marker = CreateFileW(ready.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (marker != INVALID_HANDLE_VALUE) { const char ok[] = "1"; DWORD n = 0; WriteFile(marker, ok, 1, &n, nullptr); CloseHandle(marker); }
        }

        SetEnvironmentVariableW(L"NOTTMEE_DATA", moduleFolder.c_str());
        std::wstring command = L"\"" + appExe.wstring() + L"\"";
        std::vector<wchar_t> mutableCommand(command.begin(), command.end());
        mutableCommand.push_back(L'\0');
        STARTUPINFOW startup{};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION process{};
        if (!CreateProcessW(appExe.c_str(), mutableCommand.data(), nullptr, nullptr, FALSE, 0, nullptr,
                            appRoot.c_str(), &startup, &process)) {
            Fail(L"WinUI 程序文件已解压，但启动失败。");
            return 3;
        }
        CloseHandle(process.hThread);
        CloseHandle(process.hProcess);
        return 0;
    } catch (const std::exception&) {
        Fail(L"单文件启动器遇到错误，无法启动现代界面。");
        return 4;
    }
}
