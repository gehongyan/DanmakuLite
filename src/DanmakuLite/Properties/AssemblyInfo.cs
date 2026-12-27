using System.Runtime.InteropServices;

// 桌面程序只直接导入 Windows 系统库。字幕运行库由独立的语音程序集按已校验的绝对路径加载。
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
