using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SbModKit.Core.Json;
using SbModKit.Core.Values;

namespace SbModKit.Core.Domain;

/// <summary>
/// Endereço completo de uma entrada de valor, a unidade de conflito do merge (§5.1):
/// <c>Asset / Export / Linha / Campo</c>. Quanto menos partes, maior o alcance; só o asset quer
/// dizer "o arquivo inteiro".
/// </summary>
[JsonConverter(typeof(EntryPathJsonConverter))]
public sealed partial class EntryPath : IEquatable<EntryPath>
{
    /// <summary>Nome dado ao export de uma tabela, qualquer que seja o nome do objeto.</summary>
    public const string TableExport = "DataTable";

    private const string Separator = " / ";
    private const string EscapedSeparator = @" \/ ";

    private readonly string _text;
    private string? _id;

    public EntryPath(string asset, string? export = null, string? row = null, ValuePath? field = null)
    {
        Asset = asset;
        Export = export;
        Row = row;
        Field = field ?? ValuePath.Empty;
        if (export is null && (row is not null || !Field.IsEmpty)) throw new ArgumentException(Tr("Rows and fields only exist inside an export."), nameof(export));
        if ((row is not null) != (export == TableExport) && (row is not null || !Field.IsEmpty))
        {
            throw new ArgumentException(Tr("Rows only exist in DataTable, and there every field is inside a row."), nameof(row));
        }

        var parts = new List<string> { asset };
        if (export is not null) parts.Add(export);
        if (row is not null) parts.Add(row);
        if (!Field.IsEmpty) parts.Add(Field.ToString());
        _text = string.Join(Separator, parts.Select(p => p.Replace(Separator, EscapedSeparator, StringComparison.Ordinal)));
    }

    public string Asset { get; }

    /// <summary><see cref="TableExport"/> numa tabela; nos demais assets, o caminho do objeto dentro do pacote.</summary>
    public string? Export { get; }

    public string? Row { get; }

    public ValuePath Field { get; }

    /// <summary>
    /// Código curto e estável para escolher esta entrada na linha de comando e em arquivos de
    /// resolução. Depende só do endereço: dois mods que mudam a mesma entrada têm o mesmo código.
    /// </summary>
    public string Id => _id ??= Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_text.ToLowerInvariant())).AsSpan(0, 5));

    public EntryPath WithField(ValuePath field) => new(Asset, Export, Row, field);

    /// <summary>
    /// De quem são as regras e descrições que valem aqui: o nome curto da tabela ou a classe do objeto. A
    /// classe sai do nome, que na Unreal é ela seguida de um número (<c>SBShowTimeScaleKey_3</c>).
    /// </summary>
    public string Scope => Export is null or TableExport ? GamePath.ShortName(Asset) : ObjectNumberPattern().Replace(Export[(Export.LastIndexOf('.') + 1)..], "");

    /// <summary>A linha ou o objeto; nulo se o endereço é o do asset inteiro.</summary>
    public string? Container => Row ?? Export;

    /// <summary>O endereço sem o asset, para listas que já dizem qual é o asset.</summary>
    public string Local => _text.Length > Asset.Length ? _text[(new EntryPath(Asset)._text.Length + Separator.Length)..] : "";

    /// <summary>Verdadeiro se <paramref name="other"/> fica dentro desta entrada: a linha contém os seus campos, o asset contém tudo.</summary>
    public bool Contains(EntryPath other)
    {
        if (!Same(Asset, other.Asset)) return false;
        if (Export is null) return other.Export is not null;
        if (!Same(Export, other.Export)) return false;
        if (Export == TableExport && Row is null) return other.Row is not null;
        return Same(Row, other.Row) && Field.Contains(other.Field);
    }

    public bool Equals(EntryPath? other) => other is not null && Same(_text, other._text);

    public override bool Equals(object? obj) => Equals(obj as EntryPath);

    public override int GetHashCode() => _text.GetHashCode(StringComparison.OrdinalIgnoreCase);

    public override string ToString() => _text;

    public static EntryPath Parse(string text)
    {
        var parts = text.Split(Separator).Select(p => p.Replace(EscapedSeparator, Separator, StringComparison.Ordinal)).ToList();
        if (parts[0].Length == 0 || parts.Count > 4) throw new FormatException(Tr($"Invalid address: \"{text}\"."));
        if (parts.Count == 1) return new EntryPath(parts[0]);
        var isTable = parts[1] == TableExport;
        if (!isTable && parts.Count == 4) throw new FormatException(Tr($"Only {TableExport} has rows: \"{text}\"."));
        var row = isTable ? parts.ElementAtOrDefault(2) : null;
        var field = parts.ElementAtOrDefault(isTable ? 3 : 2);
        return new EntryPath(parts[0], parts[1], row, field is null ? null : ValuePath.Parse(field));
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"_\d+$")]
    private static partial Regex ObjectNumberPattern();
}
