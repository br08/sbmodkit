using System.Globalization;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Core.Json;
using SbModKit.Core.Values;
using SbModKit.Install;
using SbModKit.Knowledge.Grouping;
using SbModKit.Merge;
using SbModKit.Scanner;
using SbModKit.Workspace;

namespace SbModKit.Tests.Interface;

/// <summary>Mods, mudanças e conflitos inventados, com nomes parecidos com os de verdade.</summary>
internal static class Samples
{
    public const string Effects = "/Game/Local/Data/EffectTable";
    public const string Skills = "/Game/Local/Data/SkillResultTable";

    public static readonly GameBuild Build = new(new string('a', 64), new DateTimeOffset(2025, 9, 12, 0, 0, 0, TimeSpan.Zero));

    public static ModPackage Mod(string id, params string[] tables) => new()
    {
        Id = id,
        Name = id[(id.LastIndexOf('/') + 1)..],
        Folder = "/jogo/SB/Content/Paks/~mods/" + id,
        Kind = ModKind.Zen,
        Fingerprint = "f-" + id,
        Files = [.. new[] { ".pak", ".ucas", ".utoc" }.Select(e => $"/jogo/SB/Content/Paks/~mods/{id}{e}")],
        Assets = [.. tables.Select(t => new ProvidedAsset(t, t, 1, "DataTable", false, 1000, false))],
        Archive = new SourceArchive(id + ".zip", new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero), null),
    };

    public static ModPackage Costume(string id) => Mod(id) with
    {
        Assets = [new ProvidedAsset("/Game/Art/Character/PC/CH_P_EVE_25/CH_P_EVE_25", "x", 2, "SkeletalMesh", false, 1000, true)],
    };

    public static ModPackage Script(string id) => Mod(id) with { Kind = ModKind.Ue4ssLua, Files = [], Assets = [] };

    /// <summary>Um arquivo baixado com estes mods, como se fossem dele.</summary>
    public static Download Download(string fileName, int day, params ModPackage[] mods)
    {
        var archive = ArchiveCatalog.Describe(fileName);
        return new Download
        {
            File = "/baixados/" + fileName,
            Size = 1_930_372,
            SavedAt = new DateTimeOffset(2026, 12, day, 12, 0, 0, TimeSpan.Zero),
            Title = ArchiveCatalog.TitleOf(fileName),
            Archive = archive,
            Mods = [.. mods.Select(m => m with { Folder = "/baixados/" + fileName, Enabled = false, EnabledSource = ModPackage.NotInstalled, Archive = archive, Files = [.. m.Files.Select(f => f.StartsWith('/') ? m.Id + Path.GetExtension(f) : f)] })],
        };
    }

    public static Change Set(string table, string row, string field, object vanilla, object value) => new()
    {
        Path = new EntryPath(table, EntryPath.TableExport, row, ValuePath.Parse(field)),
        Kind = ChangeKind.Modified,
        Vanilla = Node(vanilla),
        Value = Node(value),
    };

    /// <summary>Uma célula em que o autor fechou a lista antes da hora; consertada, ela acrescenta um efeito ao golpe.</summary>
    public static (Change Change, FixedCell Cell) Fix(string row, int value)
    {
        const string First = """{"Alias":"SkillDamage_Eve"}""";
        var added = $$"""{"Alias":"P_Eve_SkillTree_JustParry_StaminaDamage", "CalculationValue":{{value}}}""";
        var cell = new EntryPath(Skills, EntryPath.TableExport, row, ValuePath.Parse("ResultTargetCommonEffect"));
        var list = (ListNode)((JsonCellNode)JsonText.ToCell($"[{added}]")).Root;
        return (
            new Change { Path = cell.WithField(ValuePath.Parse("ResultTargetCommonEffect[Alias=P_Eve_SkillTree_JustParry_StaminaDamage]")), Kind = ChangeKind.Added, Value = list.Items[0] },
            new FixedCell(cell, $"[{First}],[{added}]", $"[{First}, {added}]", new Change { Path = cell, Kind = ChangeKind.Modified, Vanilla = JsonText.ToCell($"[{First}]"), Value = JsonText.ToCell($"[{First}],[{added}]") }));
    }

    /// <summary>O mesmo diff, com células consertadas na tabela de golpes.</summary>
    public static ModDiff WithFixes(ModDiff diff, params FixedCell[] cells) =>
        diff with { Assets = [.. diff.Assets.Where(a => a.GamePath != Skills), (diff.Assets.FirstOrDefault(a => a.GamePath == Skills) ?? new AssetDiff { GamePath = Skills, ClassName = "DataTable", Kind = AssetDiffKind.Values }) with { FixedCells = cells }] };

    public static Change AddRow(string table, string row) => new()
    {
        Path = new EntryPath(table, EntryPath.TableExport, row),
        Kind = ChangeKind.Added,
        Value = new StructNode("Linha", [new Member("Valor", Node(1))]),
    };

    /// <summary>Um item que o jogo tem numa lista e que o mod tira dela.</summary>
    public static Change Remove(string table, string row, string item) => new()
    {
        Path = new EntryPath(table, EntryPath.TableExport, row, ValuePath.Parse(item)),
        Kind = ChangeKind.Removed,
        Vanilla = new StructNode("Item", [new Member("Valor", Node(1))]),
    };

    public static ScalarNode Node(object value) => value switch
    {
        int i => new ScalarNode(ScalarType.Int, i.ToString(CultureInfo.InvariantCulture)),
        double d => new ScalarNode(ScalarType.Float, d.ToString("R", CultureInfo.InvariantCulture)),
        string s => new ScalarNode(ScalarType.Name, s),
        _ => throw new ArgumentException(value.ToString()),
    };

    public static ChangeGroup Group(string title, params Change[] changes) => new()
    {
        Title = title,
        Changes = changes,
        Tags = ["Combate"],
        Explanation = [new OutlineNode { Key = "o golpe causa no alvo", Value = "SkillDamage_Eve", Children = [new OutlineNode { Key = "intensidade", Before = "100", Value = "150" }] }],
    };

    public static GroupedDiff Diff(ModPackage mod, params ChangeGroup[] groups) => new(
        new ModDiff
        {
            ModId = mod.Id,
            Fingerprint = mod.Fingerprint,
            BuildId = Build.Id,
            Assets = [.. groups.SelectMany(g => g.Changes).GroupBy(c => c.Path.Asset).Select(a => new AssetDiff { GamePath = a.Key, ClassName = "DataTable", Kind = AssetDiffKind.Values, Changes = [.. a] })],
        },
        groups);

    public static Inventory Inventory(params ModPackage[] mods) => new(new GameLayout("/jogo"), Build, mods, []);

    public static Conflict Conflict(Change first, string firstMod, Change second, string secondMod) => new(first.Path, first.Vanilla, [Side(first, firstMod), Side(second, secondMod)]) { CanKeepVanilla = true };

    public static ConflictSide Side(Change change, string mod) => new() { Mods = [mod], Changes = [change], Value = change.Value };

    public static MergePlan Plan(MergeRequest request, IReadOnlyList<MergedChange> accepted, params Conflict[] conflicts) => new()
    {
        Request = request,
        Diffs = [.. request.Mods.Select(m => new ModDiff { ModId = m.Id, Fingerprint = m.Fingerprint, BuildId = Build.Id, Assets = [] })],
        Outcome = new MergeOutcome(accepted, conflicts),
        Ignored = [],
        Warnings = [],
    };

    public static BuildManifest Manifest(string package, PackageKind kind, GameBuild build, params string[] mods) => new()
    {
        Package = package,
        Kind = kind,
        CreatedAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        Game = build,
        Rules = "5",
        Tools = new Dictionary<string, string>(),
        Inputs = [.. mods.Select(m => new ManifestInput(m, "f-" + m, null, []))],
        Decisions = [],
        Assets = [],
        Outputs = [new FileRecord(package + ".utoc", 10, "h-" + package)],
    };

    /// <summary>O plano que o instalador faria: tira os mods e copia o pacote.</summary>
    public static InstallPlan InstallPlan(string package, params ModPackage[] disable) => InstallPlan(package, DisableMethod.Move, disable);

    public static InstallPlan InstallPlan(string package, DisableMethod method, params ModPackage[] disable) => new()
    {
        Package = package,
        Steps =
        [
            .. disable.SelectMany(m => m.Files.Select(f => method switch
            {
                DisableMethod.Move => new InstallStep(StepKind.Move, m.Id, f, f.Replace("~mods", "~mods_disabled", StringComparison.Ordinal) + GameLayout.DisabledSuffix),
                DisableMethod.Rename => new InstallStep(StepKind.Move, m.Id, f, f + GameLayout.DisabledSuffix),
                _ => new InstallStep(StepKind.Compress, m.Id, f, $"{f[..f.LastIndexOf('/')]}/{m.Name}.zip", "hash"),
            })),
            new InstallStep(StepKind.Copy, package, $"/saida/{package}/{package}.utoc", $"/jogo/SB/Content/Paks/~mods/{package}/{package}.utoc"),
        ],
        Disabled = [.. disable.Select(m => m.Id)],
        Method = method,
    };
}
