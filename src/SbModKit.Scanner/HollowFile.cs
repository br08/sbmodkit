using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SbModKit.Scanner;

/// <summary>Um arquivo só com o tamanho: não tem conteúdo nem ocupa o disco.</summary>
internal static class HollowFile
{
    private const uint SetSparse = 0x900C4;

    public static void Create(string path, long length)
    {
        using var file = File.Create(path);
        // Fora do Windows, o que não foi escrito já não ocupa lugar. No NTFS é preciso pedir; se não der, como num pendrive,
        // o arquivo ocupa o disco até ser apagado.
        if (OperatingSystem.IsWindows()) DeviceIoControl(file.SafeFileHandle, SetSparse, 0, 0, 0, 0, out _, 0);
        file.SetLength(length);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle file, uint code, nint input, int inputSize, nint output, int outputSize, out int returned, nint overlapped);
}
