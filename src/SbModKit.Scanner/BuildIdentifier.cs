using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using SbModKit.Core;
using SbModKit.Core.Domain;

namespace SbModKit.Scanner;

/// <summary>
/// Calcula o BuildId: hash dos <c>pakchunk*.utoc</c> e do executável. Muda a cada atualização do
/// jogo e não muda quando mods são instalados.
/// </summary>
public static class BuildIdentifier
{
    public static async Task<GameBuild> IdentifyAsync(GameLayout game, IFileHasher hasher, CancellationToken cancellation = default)
    {
        var files = Directory.EnumerateFiles(game.Paks, "pakchunk*.utoc")
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToList();
        if (files.Count == 0) throw new InvalidOperationException(Tr($"There's no pakchunk*.utoc in {game.Paks}."));
        if (File.Exists(game.Executable)) files.Add(game.Executable);

        var text = new StringBuilder();
        foreach (var file in files)
        {
            text.Append(Path.GetFileName(file)).Append(' ').Append(await hasher.Sha256Async(file, cancellation)).Append('\n');
        }
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return new GameBuild(id, CompiledAt(game.Executable) ?? File.GetLastWriteTimeUtc(files[0]));
    }

    private static DateTimeOffset? CompiledAt(string executable)
    {
        if (!File.Exists(executable)) return null;
        try
        {
            using var stream = File.OpenRead(executable);
            using var reader = new PEReader(stream);
            var date = DateTimeOffset.FromUnixTimeSeconds((uint)reader.PEHeaders.CoffHeader.TimeDateStamp);
            // Alguns linkers gravam um hash no lugar da data; só vale se fizer sentido para este jogo.
            return date.Year >= 2025 && date <= DateTimeOffset.UtcNow ? date : null;
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }
}
