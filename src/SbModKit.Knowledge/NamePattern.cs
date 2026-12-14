using System.IO.Enumeration;

namespace SbModKit.Knowledge;

/// <summary>Padrão de nome com <c>*</c> e <c>?</c>, opcionalmente limitado a uma tabela: <c>Tabela:Padrão</c>.</summary>
public sealed class NamePattern
{
    private readonly string? _table;
    private readonly string _name;

    public NamePattern(string text)
    {
        Text = text;
        var separator = text.IndexOf(':');
        _table = separator < 0 ? null : text[..separator];
        _name = separator < 0 ? text : text[(separator + 1)..];
    }

    public string Text { get; }

    public bool Matches(string table, string name) =>
        (_table is null || string.Equals(_table, table, StringComparison.OrdinalIgnoreCase)) && FileSystemName.MatchesSimpleExpression(_name, name);

    public override string ToString() => Text;
}
