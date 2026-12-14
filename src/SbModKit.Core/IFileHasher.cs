using System.Security.Cryptography;

namespace SbModKit.Core;

/// <summary>SHA-256 de arquivos, em hexadecimal minúsculo.</summary>
public interface IFileHasher
{
    Task<string> Sha256Async(string path, CancellationToken cancellation = default);
}

public sealed class FileHasher : IFileHasher
{
    public static readonly FileHasher Instance = new();

    public async Task<string> Sha256Async(string path, CancellationToken cancellation = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }
}
