// The stable shortcut points here. The active slot is the only commit record.
// The launcher exits immediately on ordinary starts and never loads a CLR.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <objbase.h>
#include <memory>
#include <string>
#include "PackageSettings.h"

namespace
{
    using Handle = std::unique_ptr<void, decltype(&CloseHandle)>;
    using std::wstring;

    wstring Read(HKEY key, const wstring& name)
    {
        wchar_t buffer[1024]{};
        DWORD size = sizeof(buffer);
        if (RegGetValueW(key, nullptr, name.c_str(), RRF_RT_REG_SZ, nullptr, buffer, &size) != ERROR_SUCCESS)
        {
            return {};
        }
        return buffer;
    }

    bool Write(HKEY key, const wstring& name, const wstring& value)
    {
        const auto length = static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t));
        return RegSetValueExW(key, name.c_str(), 0, REG_SZ,
            reinterpret_cast<const BYTE*>(value.c_str()), length) == ERROR_SUCCESS;
    }

    bool Directory(const wstring& path)
    {
        const DWORD attrs = GetFileAttributesW(path.c_str());
        return (attrs & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) == FILE_ATTRIBUTE_DIRECTORY;
    }

    bool Slot(const wstring& name)
    {
        return name == L"A" || name == L"B";
    }

    wstring Executable(HKEY key, const wstring& root, const wstring& slot)
    {
        if (!Slot(slot) || !Directory(root + L"\\" + slot))
        {
            return {};
        }

        const auto channel = Read(key, L"Channel" + slot);
        const auto folder = root + L"\\" + slot + L"\\";
        if (channel == L"wpf-fdd" || channel == L"wpf-scd")
        {
            return folder + L"DanmakuLite.exe";
        }
        if (channel == L"avalonia-fdd" || channel == L"avalonia-scd")
        {
            return folder + L"DanmakuLite.Avalonia.exe";
        }
        return {};
    }

    Handle Start(const wstring& path, const wstring& arguments)
    {
        Handle result(nullptr, CloseHandle);
        if (path.empty() || (GetFileAttributesW(path.c_str()) &
            (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) != 0)
        {
            return result;
        }

        STARTUPINFOW startup{};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION process{};
        auto command = L"\"" + path + L"\" " + arguments;
        const auto folder = path.substr(0, path.rfind(L'\\'));
        if (CreateProcessW(path.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr,
            folder.c_str(), &startup, &process))
        {
            CloseHandle(process.hThread);
            result.reset(process.hProcess);
        }
        return result;
    }

    bool TryStart(const wstring& path)
    {
        GUID id{};
        wchar_t token[40]{};
        if (FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id, token, 40))
        {
            return false;
        }

        const auto name = wstring(L"Local\\DanmakuLite.Ready.") + token;
        Handle ready(CreateEventW(nullptr, TRUE, FALSE, name.c_str()), CloseHandle);
        if (!ready || GetLastError() == ERROR_ALREADY_EXISTS)
        {
            return false;
        }
        auto child = Start(path, wstring(L"--update-ready ") + token);
        if (!child)
        {
            return false;
        }

        HANDLE events[] = { child.get(), ready.get() };
        const auto status = WaitForMultipleObjects(2, events, FALSE, ReadyTimeout);
        if (status == WAIT_OBJECT_0 + 1 && WaitForSingleObject(child.get(), 750) == WAIT_TIMEOUT)
        {
            return true;
        }
        // Only a trial process that we created and that never acknowledged may time out.
        if (status == WAIT_TIMEOUT || status == WAIT_FAILED)
        {
            TerminateProcess(child.get(), ERROR_TIMEOUT);
            WaitForSingleObject(child.get(), 5000);
        }
        return false;
    }

    bool Released(const wstring& path)
    {
        for (int attempt = 0; attempt < 150; ++attempt)
        {
            HANDLE file = CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr,
                OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
            if (file != INVALID_HANDLE_VALUE)
            {
                CloseHandle(file);
                return true;
            }

            if (GetLastError() == ERROR_FILE_NOT_FOUND)
            {
                return true;
            }
            Sleep(100);
        }
        return false;
    }

    void Retire(const wstring& directory)
    {
        if (!Directory(directory))
        {
            return;
        }
        for (const auto file : PackageFiles)
        {
            const auto path = directory + L"\\" + file;
            if ((GetFileAttributesW(path.c_str()) & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) == 0)
            {
                DeleteFileW(path.c_str());
            }
        }
        RemoveDirectoryW(directory.c_str());
    }

    Handle Acquire(const wstring& root)
    {
        const auto path = root + L"\\update.lock";
        for (int attempt = 0; attempt < 150; ++attempt)
        {
            HANDLE lock = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr,
                OPEN_ALWAYS, FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
            if (lock != INVALID_HANDLE_VALUE)
            {
                return Handle(lock, CloseHandle);
            }
            if (GetLastError() != ERROR_SHARING_VIOLATION)
            {
                break;
            }
            Sleep(100);
        }
        return Handle(nullptr, CloseHandle);
    }

    int Launch(HKEY key, const wstring& root)
    {
        if (_wcsicmp(Read(key, L"InstallLocation").c_str(), root.c_str()) != 0 || !Directory(root))
        {
            return ERROR_BAD_PATHNAME;
        }
        auto lock = Acquire(root);
        if (!lock)
        {
            return ERROR_BUSY;
        }

        const auto active = Read(key, L"ActiveSlot");
        const auto pending = Read(key, L"PendingSlot");
        const auto trial = Read(key, L"TrialSlot");
        const auto current = Executable(key, root, active);
        if (!Slot(active))
        {
            return ERROR_BAD_CONFIGURATION;
        }

        // Power loss before the commit: the previous slot remains authoritative.
        bool recovered = Slot(trial) && trial != active;
        if (Slot(trial))
        {
            RegDeleteValueW(key, L"PendingSlot");
            RegDeleteValueW(key, L"TrialSlot");
            Write(key, L"DisplayVersion", Read(key, L"Version" + active));
        }
        else if (Slot(pending) && pending != active)
        {
            if (!Released(current))
            {
                RegDeleteValueW(key, L"PendingSlot");
                return ERROR_BUSY;
            }
            if (!Write(key, L"TrialSlot", pending)
                || RegDeleteValueW(key, L"PendingSlot") != ERROR_SUCCESS || RegFlushKey(key) != ERROR_SUCCESS)
            {
                return ERROR_WRITE_FAULT;
            }
            const auto candidate = Executable(key, root, pending);
            if (TryStart(candidate))
            {
                if (!Write(key, L"ActiveSlot", pending))
                {
                    return ERROR_WRITE_FAULT;
                }
                Write(key, L"DisplayVersion", Read(key, L"Version" + pending));
                RegDeleteValueW(key, L"TrialSlot");
                if (RegFlushKey(key) == ERROR_SUCCESS)
                {
                    Retire(root + L"\\" + active);
                }
                return ERROR_SUCCESS;
            }
            RegDeleteValueW(key, L"TrialSlot");
            recovered = true;
        }

        if (recovered)
        {
            Retire(root + L"\\" + (active == L"A" ? L"B" : L"A"));
        }
        return Start(current, recovered ? L"--rollback" : L"") ? ERROR_SUCCESS : ERROR_APP_INIT_FAILURE;
    }
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int)
{
    SetDllDirectoryW(L"");
    wchar_t path[32768]{};
    const auto length = GetModuleFileNameW(nullptr, path, ARRAYSIZE(path));
    if (length == 0 || length >= ARRAYSIZE(path))
    {
        return ERROR_BAD_PATHNAME;
    }
    const wstring exe(path);
    HKEY key = nullptr;
    int error = RegOpenKeyExW(HKEY_CURRENT_USER, Registration, 0,
        KEY_QUERY_VALUE | KEY_SET_VALUE | KEY_WOW64_32KEY, &key);
    if (error == ERROR_SUCCESS)
    {
        error = Launch(key, exe.substr(0, exe.rfind(L'\\')));
        RegCloseKey(key);
    }
    if (error != ERROR_SUCCESS)
    {
        MessageBoxW(nullptr, error == ERROR_BUSY ? L"浮幕正在更新或仍在运行，请稍后重试。"
            : L"无法启动浮幕，请使用完整安装包修复。登录和设置将保留。",
            L"浮幕", MB_OK | MB_ICONWARNING);
    }
    return error;
}
