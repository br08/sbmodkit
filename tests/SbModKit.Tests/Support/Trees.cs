using System.Globalization;
using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Diff;

namespace SbModKit.Tests.Support;

/// <summary>Tabelas sintéticas pequenas, para testar as regras sem depender de arquivos do jogo.</summary>
internal static class Trees
{
    public const string Asset = "/Game/Local/Data/EffectTable";

    /// <summary>Regras de teste: <c>Efeitos</c> é um conjunto; <c>Paralela</c> não tem regra; <c>PorPosicao</c> é posicional.</summary>
    public static ArrayRules Rules { get; } = new(
        ["Alias", "Effect"],
        new Dictionary<string, IReadOnlyList<string>> { ["EffectTable"] = ["Efeitos"] },
        new Dictionary<string, IReadOnlyList<string>> { ["EffectTable"] = ["PorPosicao"] });

    public static StructNode Row(params (string Name, object? Value)[] fields) =>
        new("Linha", [.. fields.Select(f => new Member(f.Name, Node(f.Value)))]);

    public static ListNode Names(params string[] names) => new("NameProperty", [.. names.Select(n => new ScalarNode(ScalarType.Name, n))]);

    public static ValueNode Node(object? value) => value switch
    {
        ValueNode node => node,
        null => DefaultNode.Instance,
        string text => JsonText.ToCell(text),
        bool b => new ScalarNode(ScalarType.Bool, b ? "True" : "False"),
        int i => new ScalarNode(ScalarType.Int, i.ToString(CultureInfo.InvariantCulture)),
        double d => new ScalarNode(ScalarType.Float, d.ToString("R", CultureInfo.InvariantCulture)),
        _ => throw new ArgumentException($"Não sei criar um nó de {value.GetType().Name}."),
    };

    public static AssetTree Table(params (string Row, StructNode Value)[] rows) =>
        new("DataTable", new TableTree("/Script/SB.Linha", rows.Select(r => KeyValuePair.Create(r.Row, () => r.Value))), null);

    public static AssetDiff DiffTables(AssetTree vanilla, AssetTree mod) => new AssetDiffer(Rules).Compare(Asset, vanilla, mod);

    /// <summary>Compara uma linha só e devolve as mudanças como <c>Tipo Campo: antes → depois</c>.</summary>
    public static IReadOnlyList<string> DiffRow(StructNode vanilla, StructNode mod) =>
        [.. DiffTables(Table(("K", vanilla)), Table(("K", mod))).Changes.Select(Describe)];

    public static string Describe(Change change) => change.Kind switch
    {
        ChangeKind.Added => $"+ {change.Path.Field}: {change.Value}",
        ChangeKind.Removed => $"- {change.Path.Field}: {change.Vanilla}",
        _ => $"~ {change.Path.Field}: {change.Vanilla} → {change.Value}",
    };
}
