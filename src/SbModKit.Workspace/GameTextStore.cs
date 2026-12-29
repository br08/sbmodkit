using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Os textos que o jogo mostra, extraídos da instalação do usuário para o cache do build: um arquivo por idioma.</summary>
internal sealed class GameTextStore(Repak repak, string paksDirectory, string storeDirectory)
{
    private const string PakName = "pakchunk0-WindowsNoEditor.pak";

    /// <summary>
    /// Texto por chave, no idioma pedido ou, se o jogo não o tem, em inglês. Vazio se não der para ler: os nomes só enfeitam a
    /// explicação, e nada depende deles.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> LoadAsync(Language language, CancellationToken cancellation = default)
    {
        foreach (var texts in new[] { language.GameTexts, Language.English.GameTexts }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await using var stream = new MemoryStream(await File.ReadAllBytesAsync(await GetFileAsync(texts, cancellation), cancellation));
                return LocalizationFile.Read(stream);
            }
            catch (Exception e) when (e is ToolchainException or IOException or InvalidDataException)
            {
                // Resta o próximo da lista.
            }
        }
        return new Dictionary<string, string>();
    }

    /// <summary>O arquivo de textos do jogo num idioma, extraído na primeira vez.</summary>
    /// <param name="texts">A pasta dele no jogo, como <c>pt-BR</c>.</param>
    public async Task<string> GetFileAsync(string texts, CancellationToken cancellation = default)
    {
        var local = Path.Combine(storeDirectory, "textos", $"{texts}.locres");
        if (!File.Exists(local)) await ExtractAsync($"SB/Content/Localization/Game/{texts}/Game.locres", local, cancellation);
        return local;
    }

    private async Task ExtractAsync(string file, string target, CancellationToken cancellation)
    {
        using var staging = new TempDirectory(storeDirectory, "extraindo");
        await repak.UnpackAsync(Path.Combine(paksDirectory, PakName), staging.Path, [file], cancellation);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(Path.Combine(staging.Path, file.Replace('/', Path.DirectorySeparatorChar)), target, overwrite: true);
    }
}
