using System.Text.Json.Serialization;

namespace SbModKit.Core.Domain;

/// <summary>Um arquivo dentro de um zip, 7z ou rar.</summary>
/// <param name="Path">O caminho dentro do arquivo compactado, com <c>/</c>.</param>
/// <param name="Size">O tamanho depois de extraído.</param>
public sealed record ArchivedFile(string Path, long Size, DateTimeOffset? Date)
{
    [JsonIgnore]
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>É outro arquivo compactado, que o programa não abre.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsArchive { get; init; }
}

/// <summary>Um mod dentro de um arquivo compactado, sem os assets, que são guardados pela impressão digital.</summary>
/// <param name="Id">O caminho dele dentro do arquivo, sem extensão.</param>
/// <param name="Files">Caminhos dentro do arquivo.</param>
/// <param name="Detail">O que há de incomum nele, como um trio incompleto.</param>
/// <param name="Config">A configuração e as teclas de um mod do UE4SS; nula nos outros tipos, e num lido antes de o programa as ler.</param>
public sealed record ArchivedMod(string Id, string Name, ModKind Kind, IReadOnlyList<string> Files, string Fingerprint, Message? Detail, ScriptConfig? Config = null);

/// <summary>O que já se sabe de um arquivo compactado, para não abri-lo de novo.</summary>
public sealed record ArchiveContent
{
    public required IReadOnlyList<ArchivedFile> Files { get; init; }

    /// <summary>Os mods que há nele; nulo se ninguém olhou ainda.</summary>
    public IReadOnlyList<ArchivedMod>? Mods { get; init; }

    /// <summary>Por que não deu para ler; nulo se deu.</summary>
    public Message? Problem { get; init; }
}

/// <summary>Guarda o conteúdo dos arquivos baixados enquanto o tamanho e a data deles não mudarem.</summary>
public interface IArchiveIndex
{
    ArchiveContent? Find(FileInfo file);

    void Save(FileInfo file, ArchiveContent content);
}

/// <summary>Um arquivo baixado e os mods que há nele. Nada dele precisou ser instalado.</summary>
public sealed record Download
{
    /// <summary>O arquivo em disco.</summary>
    public required string File { get; init; }

    public required long Size { get; init; }

    /// <summary>Quando o arquivo foi gravado na pasta de downloads.</summary>
    public required DateTimeOffset SavedAt { get; init; }

    /// <summary>O nome dele sem o número, a versão e a data que o Nexus acrescenta.</summary>
    public required string Title { get; init; }

    public required SourceArchive Archive { get; init; }

    /// <summary>
    /// O <see cref="ModPackage.Id"/> e os <see cref="ModPackage.Files"/> de cada um são caminhos dentro do arquivo, e a
    /// <see cref="ModPackage.Folder"/> é o próprio arquivo.
    /// </summary>
    public IReadOnlyList<ModPackage> Mods { get; init; } = [];

    /// <summary>O que há no arquivo e não é parte de nenhum dos mods.</summary>
    public IReadOnlyList<ArchivedFile> Others { get; init; } = [];

    /// <summary>Por que não deu para ler; nulo se deu.</summary>
    public Message? Problem { get; init; }

    /// <summary>O que o arquivo é, quando não há nenhum mod nele.</summary>
    public string? Note { get; init; }

    private static readonly string[] Documents = [".txt", ".md", ".pdf", ".rtf", ".doc", ".docx", ".html", ".url", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp"];

    /// <summary>É um texto ou uma imagem, que acompanha o mod e não faz falta no jogo.</summary>
    public static bool IsDocument(string name) => Documents.Contains(System.IO.Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Os de <see cref="Others"/> de que um mod pode precisar no jogo, como os <c>.json</c> que alguns trajes trazem e os
    /// <c>.txt</c> de configuração que um plugin do CPS lê. Os vazios são recados do autor, escritos no nome do arquivo.
    /// </summary>
    public IEnumerable<ArchivedFile> Extras => Others.Where(f => f.Size > 0 && (!IsDocument(f.Name) || IsGameText(f)));

    private static readonly string[] GameFolders = ["Binaries", "Content", "CPS", "ue4ss", "~mods", "LogicMods"];

    /// <summary>Um texto que o autor pôs numa das pastas do jogo não é um leia-me, a não ser que diga isso.</summary>
    private static bool IsGameText(ArchivedFile file) =>
        file.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !file.Name.StartsWith("readme", StringComparison.OrdinalIgnoreCase) && IsInGameFolder(file);

    /// <summary>O caminho dentro do arquivo passa por uma das pastas do jogo em que há mods.</summary>
    public static bool IsInGameFolder(ArchivedFile file) => file.Path.Split('/')[..^1].Intersect(GameFolders, StringComparer.OrdinalIgnoreCase).Any();
}
