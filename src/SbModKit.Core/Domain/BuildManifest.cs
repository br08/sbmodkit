using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SbModKit.Core.Domain;

public enum PackageKind
{
    /// <summary>Um mod com parte das mudanças desligada ou com valores trocados.</summary>
    Edit,
    /// <summary>Vários mods num pacote só.</summary>
    Merge,
}

public enum DecisionKind
{
    /// <summary>O usuário desligou a mudança.</summary>
    Off,
    /// <summary>Desfeita porque dependia de outra que foi desligada.</summary>
    Dependency,
    /// <summary>
    /// Deixada de lado por ser suspeita: tabela velha ou citação de algo que não existe. Ao refazer o pacote,
    /// isto é avaliado de novo.
    /// </summary>
    Stale,
    /// <summary>O usuário digitou o valor.</summary>
    Custom,
    /// <summary>Num conflito, vale a mudança de um dos mods.</summary>
    Mod,
    /// <summary>Num conflito, vale o que está no jogo.</summary>
    Vanilla,
}

/// <summary>O que foi decidido sobre uma entrada.</summary>
/// <param name="Mod">Mod a que a decisão se refere; nulo se ela não depende do mod.</param>
/// <param name="Value">Texto digitado.</param>
/// <param name="Note">Explicação para quem lê o arquivo; o programa não a usa.</param>
public sealed record Decision(EntryPath Path, DecisionKind Kind, string? Mod = null, string? Value = null, string? Note = null);

/// <param name="Name">Nome do arquivo, sem a pasta.</param>
public sealed record FileRecord(string Name, long Size, string Sha256);

/// <param name="Archive">Arquivo baixado que deu origem ao mod, se conhecido.</param>
public sealed record ManifestInput(string Mod, string Fingerprint, string? Archive, IReadOnlyList<FileRecord> Files);

public enum AssetOrigin
{
    /// <summary>Tabela do jogo com as mudanças aceitas.</summary>
    Patched,
    /// <summary>Asset copiado inteiro de um mod.</summary>
    Copied,
    /// <summary>Arquivo solto, como um ini, copiado para dentro do .pak.</summary>
    LooseFile,
}

/// <summary>Uma célula que um mod traz malformada e que o pacote traz consertada.</summary>
public sealed record ManifestFix(EntryPath Path, string Mod);

/// <param name="Mods">Mods de que saiu alguma mudança.</param>
/// <param name="Changes">Entradas diferentes das do jogo.</param>
public sealed record ManifestAsset(string GamePath, AssetOrigin Origin, IReadOnlyList<string> Mods, int Changes);

/// <summary>
/// Um mod instalado de que o pacote precisa ligado, como o original precisava: um traje, por exemplo, usa a pele que está em
/// outro mod (docs/tasks/F9_TRAJES.md).
/// </summary>
/// <param name="Mod">O ID do mod quando o pacote foi gerado.</param>
/// <param name="Packages">Os pacotes dele que o pacote usa e não traz. Outro mod que os traga também serve.</param>
public sealed record ManifestNeed(string Mod, string Name, IReadOnlyList<ulong> Packages);

/// <summary>
/// Receita de um pacote gerado (§4.2, regra 5): o que entrou, o que foi decidido e o que saiu. Com ela o
/// pacote pode ser refeito, inclusive sobre uma versão nova do jogo.
/// </summary>
public sealed record BuildManifest
{
    public const string FileName = "manifest.json";

    /// <summary>Aumentar quando o formato mudar de um jeito que as versões antigas não entendam.</summary>
    public const int CurrentFormat = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public int Format { get; init; } = CurrentFormat;

    /// <summary>Nome do pacote, sem extensão.</summary>
    public required string Package { get; init; }

    public required PackageKind Kind { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required GameBuild Game { get; init; }

    /// <summary>Versão das regras de comparação.</summary>
    public required string Rules { get; init; }

    /// <summary>Versão de cada ferramenta usada.</summary>
    public required IReadOnlyDictionary<string, string> Tools { get; init; }

    public required IReadOnlyList<ManifestInput> Inputs { get; init; }

    public required IReadOnlyList<Decision> Decisions { get; init; }

    /// <summary>Mods cujas mudanças suspeitas foram deixadas de lado. Vale também para as que aparecerem ao refazer o pacote.</summary>
    public IReadOnlyList<string> IgnoreSuspect { get; init; } = [];

    /// <summary>As células malformadas foram copiadas como estão nos mods, a pedido do usuário. Vale também ao refazer o pacote.</summary>
    public bool KeepBrokenJson { get; init; }

    /// <summary>O que foi consertado. É só para quem lê o arquivo: ao refazer o pacote, o conserto é feito de novo.</summary>
    public IReadOnlyList<ManifestFix> FixedCells { get; init; } = [];

    public required IReadOnlyList<ManifestAsset> Assets { get; init; }

    /// <summary>Os mods que precisam continuar ligados para o pacote aparecer inteiro no jogo.</summary>
    public IReadOnlyList<ManifestNeed> Needs { get; init; } = [];

    public required IReadOnlyList<FileRecord> Outputs { get; init; }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    /// <exception cref="InvalidDataException">O arquivo não é um manifesto que esta versão entenda.</exception>
    public static BuildManifest Load(string path)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<BuildManifest>(File.ReadAllText(path), Options) ?? throw new InvalidDataException(Tr($"{path} is empty."));
            return manifest.Format == CurrentFormat
                ? manifest
                : throw new InvalidDataException(Tr($"{path} is in format {manifest.Format}, and this version can only read format {CurrentFormat}."));
        }
        catch (JsonException e)
        {
            throw new InvalidDataException(Tr($"{path} isn't an SBModKit manifest: {e.Message}"), e);
        }
    }
}
