using SbModKit.Toolchain;

namespace SbModKit.Workspace;

/// <summary>Textos do jogo em português, extraídos da instalação do usuário para o cache do build.</summary>
internal sealed class GameTextStore(Repak repak, string paksDirectory, string storeDirectory)
{
    private const string PakName = "pakchunk0-WindowsNoEditor.pak";
    private const string TextsFile = "SB/Content/Localization/Game/pt-BR/Game.locres";

    /// <summary>Texto por chave. Vazio se não der para ler: os nomes só enfeitam a explicação, e nada depende deles.</summary>
    public async Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellation = default)
    {
        try
        {
            await using var stream = new MemoryStream(await File.ReadAllBytesAsync(await GetFileAsync(cancellation), cancellation));
            return LocalizationFile.Read(stream);
        }
        catch (Exception e) when (e is ToolchainException or IOException or InvalidDataException)
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>O arquivo de textos do jogo, extraído na primeira vez.</summary>
    public async Task<string> GetFileAsync(CancellationToken cancellation = default)
    {
        var local = Path.Combine(storeDirectory, "textos", "pt-BR.locres");
        if (!File.Exists(local)) await ExtractAsync(local, cancellation);
        return local;
    }

    private async Task ExtractAsync(string target, CancellationToken cancellation)
    {
        using var staging = new TempDirectory(storeDirectory, "extraindo");
        await repak.UnpackAsync(Path.Combine(paksDirectory, PakName), staging.Path, [TextsFile], cancellation);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(Path.Combine(staging.Path, TextsFile.Replace('/', Path.DirectorySeparatorChar)), target, overwrite: true);
    }
}
