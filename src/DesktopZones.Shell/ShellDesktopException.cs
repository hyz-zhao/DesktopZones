using System.Runtime.InteropServices;

namespace DesktopZones.Shell;

/// <summary>
/// Windows Shell 扫描失败时抛出的异常，保留原始 HRESULT 与失败操作。
/// </summary>
public sealed class ShellDesktopException : Exception
{
    public ShellDesktopException(string operation, int hresult, Exception? innerException = null)
        : base(FormatHResultMessage(operation, hresult), innerException)
    {
        Operation = operation;
        HResult = hresult;
    }

    public string Operation { get; }

    internal static string FormatHResultMessage(string operation, int hresult)
    {
        var code = $"0x{unchecked((uint)hresult):X8}";
        var detail = Marshal.GetExceptionForHR(hresult)?.Message;

        return string.IsNullOrWhiteSpace(detail)
            ? $"{operation} 失败（HRESULT {code}）。"
            : $"{operation} 失败（HRESULT {code}）：{detail}";
    }
}