using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Edit;

namespace SbModKit.Workspace;

/// <summary>
/// Interpreta como o usuário aponta uma entrada: o código que aparece no diff, o endereço completo ou a
/// forma curta <c>Tabela/Linha/Campo</c>. Fora das tabelas, a forma curta é <c>Arquivo/Objeto/Campo</c>, e
/// vale só para os arquivos em que o mod mexe.
/// </summary>
/// <param name="changes">Mudanças a que os códigos se referem.</param>
/// <param name="tables">Tabelas do jogo.</param>
internal sealed class EntryQuery(IReadOnlyCollection<Change> changes, IEnumerable<string> tables)
{
    private const string Separator = " / ";

    private readonly Dictionary<string, EntryPath> _byId = changes.DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => c.Path, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _tables = tables.ToDictionary(GamePath.ShortName, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _files = changes.Where(c => c.Path is { Row: null, Export: not null }).Select(c => c.Path.Asset).Distinct(StringComparer.OrdinalIgnoreCase)
        .DistinctBy(GamePath.ShortName, StringComparer.OrdinalIgnoreCase).ToDictionary(GamePath.ShortName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Interpreta <c>&lt;entrada&gt;=&lt;valor&gt;</c>.</summary>
    public CustomValue ParseAssignment(string text)
    {
        var split = AssignmentOf(text);
        if (split < 0) throw new EditException(Tr($"\"{text}\": the value is missing. Write <entry>=<value>."));
        return new CustomValue(Parse(text[..split].Trim()), text[(split + 1)..].Trim());
    }

    private EntryPath Parse(string text)
    {
        if (_byId.TryGetValue(text, out var path)) return path;
        try
        {
            if (text.StartsWith('/')) return EntryPath.Parse(text);
            // Com espaços em volta, a barra também pode fazer parte do nome da linha.
            var parts = text.Contains(Separator, StringComparison.Ordinal) ? text.Split(Separator, 3) : text.Split('/', 3);
            if (parts.Length < 3) throw new EditException(Tr($"\"{text}\" is neither a change code nor an address. Write Table/Row/Field."));
            if (_tables.TryGetValue(parts[0], out var table)) return new EntryPath(table, EntryPath.TableExport, parts[1], ValuePath.Parse(parts[2]));
            if (!_files.TryGetValue(parts[0], out var file)) throw new EditException(Tr($"The game doesn't have the table \"{parts[0]}\", and the mod doesn't change any file with that name."));
            var root = GamePath.ShortName(file);
            return new EntryPath(file, parts[1].StartsWith(root, StringComparison.OrdinalIgnoreCase) ? parts[1] : $"{root}.{parts[1]}", null, ValuePath.Parse(parts[2]));
        }
        catch (FormatException e)
        {
            throw new EditException(e.Message);
        }
    }

    /// <summary>Posição do "=" que separa a entrada do valor; os que ficam dentro de colchetes são das chaves de array.</summary>
    private static int AssignmentOf(string text)
    {
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\\':
                    i++;
                    break;
                case '[' or '{':
                    depth++;
                    break;
                case ']' or '}':
                    depth--;
                    break;
                case '=' when depth == 0:
                    return i;
            }
        }
        return -1;
    }
}
