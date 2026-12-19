using System.Text.Json.Serialization;
using SbModKit.Core.Values;

namespace SbModKit.Core.Domain;

public enum ChangeKind
{
    Added,
    Removed,
    Modified,
}

public enum SuspicionReason
{
    /// <summary>A linha existe no vanilla e falta no mod: quase sempre o mod partiu de uma tabela anterior a ela.</summary>
    MissingRow,
    /// <summary>O mod deixa a entrada como ela era numa versão anterior do jogo.</summary>
    OldVersion,
    /// <summary>O mod é mais antigo que o jogo, e a linha foge do resto do que ele muda. É só um palpite.</summary>
    OffTheme,
    /// <summary>O mod cita um asset, como um show de skill, que não existe no jogo nem no próprio mod.</summary>
    MissingAsset,
}

/// <summary>
/// Motivo para desconfiar que a mudança não é intenção do autor do mod: tabela velha (§5) ou citação de
/// um asset que não existe.
/// </summary>
/// <param name="Target">Na citação quebrada, o caminho de jogo do asset que falta.</param>
public sealed record Suspicion(SuspicionReason Reason, string Detail, string? Target = null)
{
    /// <summary>A mudança parece só levar o jogo de volta a uma versão anterior: tabela velha.</summary>
    [JsonIgnore]
    public bool IsStale => Reason is not SuspicionReason.MissingAsset;

    /// <summary>A citação quebrada é de um show de skill.</summary>
    [JsonIgnore]
    public bool IsMissingShow => Reason == SuspicionReason.MissingAsset && Target?.Contains("/Show/", StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>Onde uma entrada nova fica em relação às vizinhas, na versão do mod.</summary>
/// <param name="Siblings">Todas as entradas da mesma lista, mapa ou tabela, na ordem do arquivo do mod.</param>
/// <param name="Index">Posição da entrada nova em <paramref name="Siblings"/>.</param>
/// <param name="Key">Chave da entrada, se ela fica num mapa; o caminho só guarda o texto dela.</param>
public sealed record Placement(IReadOnlyList<PathSegment> Siblings, int Index, ValueNode? Key = null);

/// <summary>Uma entrada de valor que o mod deixa diferente do vanilla atual.</summary>
public sealed record Change
{
    public required EntryPath Path { get; init; }

    public required ChangeKind Kind { get; init; }

    /// <summary>Nulo quando a entrada não existe no vanilla.</summary>
    public ValueNode? Vanilla { get; init; }

    /// <summary>
    /// Nulo quando o mod remove a entrada. Num asset trocado inteiro, é a impressão digital do conteúdo,
    /// ou nulo se ela não é conhecida.
    /// </summary>
    public ValueNode? Value { get; init; }

    public Suspicion? Suspicion { get; init; }

    /// <summary>
    /// Lugar de uma linha ou de um elemento novo. Só existe num diff recém-calculado, não num lido do
    /// cache.
    /// </summary>
    [JsonIgnore]
    public Placement? Placement { get; init; }

    [JsonIgnore]
    public string Id => Path.Id;

    /// <summary>Verdadeiro se as duas mudanças deixam a mesma entrada com o mesmo conteúdo.</summary>
    public bool HasSameEffect(Change other) =>
        Path.Equals(other.Path)
        // Dois arquivos inteiros de conteúdo desconhecido não podem ser dados como iguais.
        && (Value is null ? other.Value is null && Path.Export is not null : other.Value is not null && Value.SameValue(other.Value));

    public override string ToString() => $"{Kind} {Path}";
}

public enum AssetDiffKind
{
    /// <summary>Comparado valor a valor.</summary>
    Values,
    /// <summary>Trocado como um arquivo só: malha, textura, Blueprint ou algo que não dá para comparar por dentro.</summary>
    Replaced,
    /// <summary>O vanilla não tem este asset.</summary>
    New,
}

/// <summary>
/// Uma célula em que o autor do mod fechou a lista antes da hora. O jogo descarta uma célula assim inteira
/// (docs/TESTES-NO-JOGO.md, teste 6); no diff, as partes dela já são uma lista só.
/// </summary>
/// <param name="Path">A célula.</param>
/// <param name="Original">Como ela está no mod.</param>
/// <param name="Text">Como ela fica.</param>
/// <param name="AsIs">A mudança que a deixa como está no mod: só ela, ou a linha inteira, se o jogo não tem a linha.</param>
public sealed record FixedCell(EntryPath Path, string Original, string Text, Change AsIs)
{
    /// <summary>A entrada é esta célula, algo dentro dela ou a linha nova em que ela está.</summary>
    public bool IsTouchedBy(EntryPath entry) => Path.Equals(entry) || Path.Contains(entry) || entry.Contains(Path);
}

/// <summary>Diferenças de um asset do mod em relação ao vanilla atual.</summary>
public sealed record AssetDiff
{
    public required string GamePath { get; init; }

    public required string ClassName { get; init; }

    public required AssetDiffKind Kind { get; init; }

    /// <summary>Vazio quer dizer que o asset é igual ao do vanilla.</summary>
    public IReadOnlyList<Change> Changes { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>As células que o mod traz malformadas e que <see cref="Changes"/> já traz consertadas.</summary>
    public IReadOnlyList<FixedCell> FixedCells { get; init; } = [];

    /// <summary>O mesmo diff, com essas células como estão no mod.</summary>
    public AssetDiff WithBrokenCells()
    {
        if (FixedCells.Count == 0) return this;
        var asIs = FixedCells.Select(f => f.AsIs).DistinctBy(c => c.Path).ToList();
        return this with
        {
            Changes = [.. Changes.Where(c => !asIs.Any(a => a.Path.Equals(c.Path) || a.Path.Contains(c.Path))), .. asIs],
            Warnings = [.. Warnings, .. FixedCells.Select(f => $"{f.Path.Local}: a lista fecha antes da hora, e a célula vai como está no mod. O jogo a descarta inteira.")],
            FixedCells = [],
        };
    }
}

/// <summary>Tudo o que um mod muda em relação ao vanilla de um build.</summary>
public sealed record ModDiff
{
    public required string ModId { get; init; }

    public required string Fingerprint { get; init; }

    public required string BuildId { get; init; }

    public required IReadOnlyList<AssetDiff> Assets { get; init; }

    [JsonIgnore]
    public IEnumerable<Change> Changes => Assets.SelectMany(a => a.Changes);

    /// <summary>As células malformadas que <see cref="Changes"/> já traz consertadas.</summary>
    [JsonIgnore]
    public IEnumerable<FixedCell> FixedCells => Assets.SelectMany(a => a.FixedCells);

    /// <summary>O mesmo diff, com essas células como estão no mod.</summary>
    public ModDiff WithBrokenCells() => FixedCells.Any() ? this with { Assets = [.. Assets.Select(a => a.WithBrokenCells())] } : this;
}
