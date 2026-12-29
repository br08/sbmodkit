using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SbModKit.Edit;

namespace SbModKit.Merge;

/// <summary>
/// Decisões de um merge num arquivo que dá para preencher à mão (<c>res.json</c>). O programa o escreve com
/// as opções de cada conflito, e lê dele só <c>id</c>, <c>choice</c> e <c>value</c>.
/// </summary>
public sealed record ResolutionFile
{
    /// <summary>Em <c>choice</c>, quer dizer "fica como está no jogo".</summary>
    public const string VanillaChoice = "vanilla";

    public const string DefaultName = "res.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Help { get; init; } =
        Tr("In \"choice\", write the name of one of the mods in \"options\", or \"vanilla\" to keep what's in the game. For another value, write it in \"value\".");

    public IReadOnlyList<ResolutionEntry> Conflicts { get; init; } = [];

    /// <summary>Arquivo com todos os conflitos; os que já têm decisão saem preenchidos.</summary>
    public static ResolutionFile For(IEnumerable<Conflict> conflicts, IReadOnlyDictionary<string, Choice> choices) => new()
    {
        Conflicts =
        [
            .. conflicts.Select(c => new ResolutionEntry
            {
                Id = c.Id,
                Path = c.Path.ToString(),
                Vanilla = ConflictText.Vanilla(c),
                Options = c.Sides.Zip(ConflictText.Sides(c)).SelectMany(s => s.First.Mods.Select(m => (Mod: m, Text: s.Second))).ToDictionary(o => o.Mod, o => o.Text),
                Suggestion = c.Suggestion?.Mods[0],
                Choice = choices.GetValueOrDefault(c.Id) switch { { Kind: ChoiceKind.Mod } m => m.Value, { Kind: ChoiceKind.Vanilla } => VanillaChoice, _ => null },
                Value = choices.GetValueOrDefault(c.Id) is { Kind: ChoiceKind.Custom } typed ? typed.Value : null,
            }),
        ],
    };

    public void Save(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }

    /// <exception cref="EditException">O arquivo não existe ou não é um JSON válido.</exception>
    public static ResolutionFile Load(string path)
    {
        if (!File.Exists(path)) throw new EditException(Tr($"Couldn't find {path}."));
        try
        {
            return JsonSerializer.Deserialize<ResolutionFile>(File.ReadAllText(path), Options) ?? throw new EditException(Tr($"{path} is empty."));
        }
        catch (JsonException e)
        {
            throw new EditException(Tr($"{path} isn't a valid decisions file: {e.Message}"));
        }
    }

    /// <summary>As decisões preenchidas que correspondem a algum dos conflitos.</summary>
    /// <exception cref="EditException">Uma decisão cita um mod que não está no conflito.</exception>
    public IReadOnlyDictionary<string, Choice> ChoicesFor(IEnumerable<Conflict> conflicts)
    {
        var entries = Conflicts.Where(e => e.Value is not null || !string.IsNullOrWhiteSpace(e.Choice)).GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        var choices = new Dictionary<string, Choice>();
        foreach (var conflict in conflicts)
        {
            if (!entries.TryGetValue(conflict.Id, out var entry)) continue;
            choices.Add(conflict.Id, entry.Value is not null
                ? Choice.Typed(entry.Value)
                : entry.Choice!.Trim().Equals(VanillaChoice, StringComparison.OrdinalIgnoreCase)
                    ? Choice.Vanilla
                    : Choice.Of(ModReference.Match(entry.Choice, conflict.Sides.SelectMany(s => s.Mods)) ?? throw new EditException(Tr($"{conflict.Path}: \"{entry.Choice}\" doesn't point to one of the mods in this conflict ({string.Join(", ", conflict.Sides.SelectMany(s => s.Mods))})."))));
        }
        return choices;
    }
}

public sealed record ResolutionEntry
{
    public required string Id { get; init; }

    public string? Path { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Vanilla { get; init; }

    public IReadOnlyDictionary<string, string>? Options { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Suggestion { get; init; }

    public string? Choice { get; init; }

    public string? Value { get; init; }
}
