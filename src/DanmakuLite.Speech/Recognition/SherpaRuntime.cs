using System.Reflection;
using System.Runtime.InteropServices;
using DanmakuLite.Speech.Installation;
using SherpaOnnx;

namespace DanmakuLite.Speech.Recognition;

// 两个模型使用同一版本的运行库。仅在文件校验通过后注册一次原生库解析器。
internal static class SherpaRuntime
{
    private static readonly Lock RuntimeLock = new();
    private static nint _library;

    internal static void Load(string folder)
    {
        lock (RuntimeLock)
        {
            if (_library != 0)
            {
                return;
            }

            Assembly assembly = typeof(OnlineRecognizer).Assembly;
            nint handle = NativeLibrary.Load(
                Path.Combine(folder, SpeechFiles.Sherpa.Name),
                assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
            try
            {
                NativeLibrary.SetDllImportResolver(assembly, (name, _, _) => name == "sherpa-onnx-c-api" ? handle : 0);
                _library = handle;
            }
            catch
            {
                NativeLibrary.Free(handle);
                throw;
            }
        }
    }
}
