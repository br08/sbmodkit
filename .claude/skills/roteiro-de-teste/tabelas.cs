#:property TargetFramework=net10.0
#:property PublishAot=false
#:property ConcurrentGarbageCollection=false
#:project ../../../src/SbModKit.Toolchain/SbModKit.Toolchain.csproj

// Consulta as tabelas do jogo guardadas no cache, para escrever um roteiro de teste. Só lê.
// dotnet run .claude/skills/roteiro-de-teste/tabelas.cs -- <comando> <texto>
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using SbModKit.Core.Values;
using SbModKit.Toolchain;
using UAssetAPI;
using UAssetAPI.Unversioned;

const int MaxMatches = 12;
var root = Path.GetFullPath(Path.Combine(ScriptFolder(), "../../.."));
var cache = Environment.GetEnvironmentVariable("SBMODKIT_CACHE") ?? Path.Combine(root, "cache/dev");
var build = Directory.Exists($"{cache}/builds") ? new DirectoryInfo($"{cache}/builds").GetDirectories().MaxBy(d => d.LastWriteTimeUtc) : null;
if (build is null) return Fail($"Não há nenhuma versão do jogo em {cache}/builds. Rode sbmod vanilla build, ou aponte SBMODKIT_CACHE para o cache certo.");

// Pela memória, porque o UAssetAPI abre o arquivo só para si, e duas consultas ao mesmo tempo falhariam
var mappings = new Usmap();
mappings.ReadUSMAP(new UsmapBinaryReader(new MemoryStream(File.ReadAllBytes(Path.Combine(root, "tools/StellarBlade.usmap"))), mappings));
var loader = new AssetLoader(mappings);
var texts = new Lazy<IReadOnlyDictionary<string, string>>(() =>
{
    using var file = File.OpenRead($"{build.FullName}/textos/pt-BR.locres");
    return LocalizationFile.Read(file);
});

try
{
    return args switch
    {
        ["golpe", var name] => Attack(name),
        ["inimigo", var name] => Enemy(name),
        ["linhas", var table, .. var rest] => Rows(table, rest),
        ["texto", .. { Length: > 0 } words] => Texts(words),
        _ => Fail("""
            golpe <linha>                       que comando do jogador chega a uma linha de SkillResultTable, SkillActiveStepTable,
                                                ProjectileTable, SkillTable ou SkillCommandTable
            inimigo <nome ou alias>             nome no Códex, vida, escudo, Equilíbrio, linha de morte e em que zonas aparece
            linhas <Tabela> <texto…> [--so A,B] linhas com todos os textos no nome ou nos valores; --so escolhe as colunas
            texto <texto…>                      textos em pt-BR com todos os textos na chave ou no valor
            """),
    };
}
catch (Exception e) when (e is IOException or InvalidDataException)
{
    return Fail(e.Message);
}

int Attack(string name)
{
    var commands = Table("SkillCommandTable");
    var skills = Table("SkillTable");
    var steps = Table("SkillActiveStepTable");
    var projectiles = Table("ProjectileTable");
    var results = Table("SkillResultTable");

    // Quem leva a quem, de trás para a frente. O campo decide a tabela: o mesmo nome costuma existir em várias
    var cameFrom = new Dictionary<Node, HashSet<Node>>();
    void Link(string table, TableTree rows, Func<string, bool> field, string targetTable, TableTree targets)
    {
        foreach (var row in rows.RowNames)
            foreach (var (column, value) in Leaves(rows[row]!))
            {
                if (!field(column) || table == targetTable && value == row) continue;
                // Um passo que não existe com esse nome tem variantes: o jogo escolhe pelo pé, pelo golpe anterior ou pela contagem de usos
                IEnumerable<string> reached = targets.Contains(value) ? [value]
                    : targetTable == "passo" ? targets.RowNames.Where(r => r.StartsWith(value + "_", StringComparison.OrdinalIgnoreCase)) : [];
                foreach (var target in reached)
                    (cameFrom.TryGetValue(new(targetTable, target), out var from) ? from : cameFrom[new(targetTable, target)] = []).Add(new(table, row));
            }
    }
    Link("comando", commands, c => c == "SkillAlias", "skill", skills);
    Link("skill", skills, c => c.Contains("Active"), "passo", steps);
    Link("passo", steps, c => c.StartsWith("NextStep") || c.StartsWith("ConditionEnd"), "passo", steps);
    Link("passo", steps, c => c.StartsWith("SkillResult"), "resultado", results);
    Link("passo", steps, c => c.Contains("Projectile"), "projétil", projectiles);
    Link("projétil", projectiles, c => c.Contains("SkillResult"), "resultado", results);
    Link("projétil", projectiles, c => c.Contains("Projectile"), "projétil", projectiles);

    (string Kind, TableTree Rows)[] all = [("resultado", results), ("projétil", projectiles), ("passo", steps), ("skill", skills), ("comando", commands)];
    var found = all.SelectMany(t => t.Rows.RowNames.Where(r => Same(r, name)).Select(r => new Node(t.Kind, r))).Take(1).ToList();
    if (found.Count == 0) found = [.. all.SelectMany(t => t.Rows.RowNames.Where(r => Has(r, name)).Select(r => new Node(t.Kind, r)))];
    if (found.Count == 0) return Fail($"Nenhuma linha de golpe tem \"{name}\" no nome.");
    if (found.Count > MaxMatches)
    {
        // As skills bastam para escolher; os passos e resultados delas têm o mesmo começo de nome
        var choices = found.Where(n => n.Kind == "skill").ToList();
        foreach (var node in (choices.Count > 0 ? choices : found).Take(60)) Console.WriteLine($"{node.Kind,-10} {node.Row}");
        return Fail($"{found.Count} linhas têm \"{name}\" no nome. Escolha uma skill, ou o nome inteiro de outra linha.");
    }

    var acquisition = Table("AcquisitionSkillTable");
    foreach (var start in found)
    {
        Console.WriteLine($"\n{start.Kind.ToUpperInvariant()} {start.Row}");
        var next = new Dictionary<Node, Node?> { [start] = null };
        var queue = new Queue<Node>([start]);
        while (queue.TryDequeue(out var node))
        {
            if (node.Kind is "skill" or "comando") continue;
            foreach (var from in cameFrom.GetValueOrDefault(node) ?? []) if (next.TryAdd(from, node)) queue.Enqueue(from);
        }
        var reached = start.Kind == "comando"
            ? Leaves(commands[start.Row]!).Where(l => l.Column == "SkillAlias" && skills.Contains(l.Value)).Select(l => new Node("skill", l.Value)).Distinct().ToList()
            : next.Keys.Where(n => n.Kind == "skill").ToList();
        if (reached.Count == 0) Console.WriteLine("  Nenhuma skill chega a esta linha: pode ser de um efeito, ou não ser usada. Procure o nome com linhas EffectTable.");
        foreach (var skill in reached.Take(MaxMatches)) DescribeSkill(skill, next);
        if (reached.Count > MaxMatches) Console.WriteLine($"  … e mais {reached.Count - MaxMatches} skills");
    }
    return 0;

    void DescribeSkill(Node skill, Dictionary<Node, Node?> next)
    {
        var row = skills[skill.Row]!;
        Console.WriteLine($"  SKILL {skill.Row}");
        var path = new List<string>();
        for (var node = next.GetValueOrDefault(skill); node is not null; node = next[node])
        {
            var rate = node.Kind == "passo" ? Cell(steps[node.Row]!, "SkillAttackDamageRate") : "";
            path.Add(rate.Length > 0 ? $"{node.Row} (parte do dano: {rate})" : node.Kind == "projétil" ? $"projétil {node.Row} (tipo de morte: {Or(Cell(projectiles[node.Row]!, "TargetDeadType"), "nenhum")})" : node.Row);
        }
        if (path.Count > 0) Console.WriteLine($"    caminho: {string.Join(" → ", path)}");
        Console.WriteLine($"    tipo de morte: {Or(Cell(row, "TargetDeadType"), "nenhum na SkillTable")}{(path.Any(p => p.StartsWith("projétil")) ? "; o projétil tem o dele, no caminho" : "")}");
        var node2 = Cell(row, "AcquisitionSkillAlias");
        if (node2.Length > 0 && acquisition[node2] is { } learned)
        {
            Console.WriteLine($"    no jogo: {Text(Cell(learned, "TitleName"))} — {Text(Cell(learned, "Command"))}");
            Console.WriteLine($"    treino: {Or(Cell(learned, "TrainingRoom"), "não tem")}");
        }
        var direct = cameFrom.GetValueOrDefault(skill) ?? [];
        if (direct.Count == 0) Console.WriteLine("    Nenhum comando aciona esta skill direto: é de um inimigo, de um efeito ou de outra skill.");
        foreach (var command in direct.Take(6))
        {
            Console.WriteLine($"    COMANDO {command.Row}: {Input(commands[command.Row]!)}");
            var before = commands.RowNames.Where(r => r != command.Row && Leaves(commands[r]!).Any(l => l.Column == "NextComboCommandArray" && Same(l.Value, command.Row))).ToList();
            foreach (var b in before.Take(6)) Console.WriteLine($"      depois de {b}: {Input(commands[b]!)}");
            if (before.Count > 6) Console.WriteLine($"      … e mais {before.Count - 6}");
        }
    }
}

string Input(StructNode command)
{
    var parts = new List<string> { Action(Cell(command, "Command")) };
    if (Cell(command, "PressCheckCommand") is { Length: > 0 } first && Action(first) != parts[0]) parts.Insert(0, Action(first) + " +");
    // Conferido com as descrições das habilidades: HoldAndRelease é o toque, que vale se a tecla for solta antes do tempo
    var hold = Cell(command, "HoldDuration");
    var seconds = double.TryParse(hold, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
    parts.Add(Short(Cell(command, "InputType")) switch
    {
        "Hold" when seconds >= 0.1 => $"(segurar por {hold} s)",
        "HoldAndRelease" when seconds >= 0.1 => $"(toque, solto em menos de {hold} s)",
        "HoldKeep" => "(manter apertado)",
        "Release" => "(ao soltar)",
        _ => "(toque)",
    });
    if (Cell(command, "CheckActiveEffectAliasArray") is { Length: > 0 } needs) parts.Add($"com o efeito {needs}");
    if (Cell(command, "CheckActiveNoneEffectAliasArray") is { Length: > 0 } without) parts.Add($"sem o efeito {without}");
    return string.Join(" ", parts.Where(p => p.Length > 0));
}

// Os nomes de Controles, no menu do jogo
string Action(string state) => Short(state) switch
{
    "AttackLight" => Text("UI_KeyBind_LightAttack"),
    "AttackStrong" => Text("UI_KeyBind_StrongAttack"),
    "SpecialCommand1" or "SpecialCommand2" => Text("UI_KeyBind_Continuation"),
    "TachyModeTwoKey1" or "TachyModeTwoKey2" => Text("UI_KeyBind_TachyMode"),
    "BetaSkillPreCommand" => Text("UI_KeyBind_BetaSkillMode"),
    "BurstSkillPreCommand" => Text("UI_KeyBind_BurstSkillReady"),
    "Evade" => Text("UI_KeyBind_EvadeOnly"),
    "TPSFire" => Text("UI_KeyBind_TPS_Fire"),
    var other => texts.Value.GetValueOrDefault($"UI_KeyBind_{other}") ?? other,
};

int Enemy(string name)
{
    var campsIn = CampsByZone(); // Antes das outras, para a tabela maior já ter saído da memória
    var characters = Table("CharacterTable");
    var achievements = Table("AchievementTable");
    var album = Table("AlbumTable");
    var titles = album.RowNames.Select(r => album[r]!).Where(r => Cell(r, "AchievementUnlocked").Length > 0)
        .GroupBy(r => Cell(r, "AchievementUnlocked"), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => Text(Cell(g.First(), "Name")), StringComparer.OrdinalIgnoreCase);
    var codex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var row in achievements.RowNames.Where(r => r.StartsWith("Kill_Character_", StringComparison.OrdinalIgnoreCase)).Select(r => achievements[r]!))
        if (titles.TryGetValue(Cell(row, "ProgressAchievementOnCompleted"), out var title)) codex.TryAdd(Cell(row, "ParamValue1"), title);

    var found = characters.RowNames.Where(r => Has(r, name) || Has(codex.GetValueOrDefault(r, ""), name)).ToList();
    if (found.Count == 0) return Fail($"Nenhum inimigo tem \"{name}\" no nome do Códex nem no alias.");

    var spawns = Spawns("EventSpawnTable", "").Concat(Spawns("EventNewGamePlusSpawnTable", " (só no Novo Jogo+)"))
        .Where(s => !Regex.IsMatch(s.Zone, "test|_SYS", RegexOptions.IgnoreCase)).ToLookup(s => s.Alias, StringComparer.OrdinalIgnoreCase);
    var camps = Table("ZoneCampTable");
    var zones = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var group in found.GroupBy(r => (Title: codex.GetValueOrDefault(r, "sem nome no Códex"), Dead: Cell(characters[r]!, "DeadAlias"))).OrderBy(g => g.Key.Title, StringComparer.CurrentCulture))
    {
        var present = group.Where(r => spawns.Contains(r)).ToList();
        Console.WriteLine($"\n{group.Key.Title.ToUpperInvariant()} — linha da CharacterDeadTable: {Or(group.Key.Dead, "nenhuma")}");
        foreach (var alias in present)
        {
            var row = characters[alias]!;
            Console.WriteLine($"  {alias}: vida {Or(Cell(row, "MaxHP"), "0")}, escudo {Or(Cell(row, "MaxShield"), "0")}, Equilíbrio {Or(Cell(row, "MaxStamina"), "não tem")}");
        }
        foreach (var zone in present.SelectMany(r => spawns[r]).GroupBy(s => s.Zone + s.Note).OrderByDescending(z => z.Count()))
        {
            Console.WriteLine($"  {zone.Count(),4} em {zone.Key}");
            zones.Add(zone.First().Zone);
        }
        var absent = group.Except(present).ToList();
        if (absent.Count > 0) Console.WriteLine($"  fora da EventSpawnTable: {string.Join(", ", absent.Take(MaxMatches))}{(absent.Count > MaxMatches ? $" e mais {absent.Count - MaxMatches}" : "")}");
    }
    if (zones.Count > 0) Console.WriteLine("\nZONAS, com os acampamentos");
    foreach (var zone in zones) Console.WriteLine($"  {zone}: {Place(zone)}");
    return 0;

    IEnumerable<(string Alias, string Zone, string Note)> Spawns(string table, string note)
    {
        var rows = Table(table);
        return rows.RowNames.Select(r => rows[r]!).SelectMany(r => Leaves(r).Where(l => l.Column == "CharacterAlias").Select(l => (l.Value, Cell(r, "Zone"), note)));
    }

    // Os acampamentos da zona, por região, sem os pontos em que o jogo só salva
    string Place(string zone)
    {
        var here = campsIn[zone].Distinct(StringComparer.OrdinalIgnoreCase).Select(c => camps[c]).OfType<StructNode>()
            .GroupBy(c => Text(Cell(c, "RegionName")))
            .Select(g => (Region: g.Key, Camps: g.Where(c => !Cell(c, "CampType").EndsWith("SaveVolume")).Select(c => Text(Cell(c, "CampName"))).Distinct().ToList()))
            .Select(g => g.Camps.Count > 0 ? $"{g.Region} ({string.Join(", ", g.Camps)})" : g.Region).ToList();
        return here.Count > 0 ? string.Join("; ", here) : "sem acampamento; pode ser um trecho da história ou uma área de teste dos desenvolvedores";
    }
}

ILookup<string, string> CampsByZone()
{
    var objects = Table("ZoneEnvSpawnTable");
    return objects.RowNames.Select(r => objects[r]!).Where(r => Cell(r, "TargetCamp").Length > 0)
        .SelectMany(r => Leaves(r).Where(l => l.Column == "ZoneList").Select(l => (Zone: l.Value, Camp: Cell(r, "TargetCamp"))))
        .ToLookup(c => c.Zone, c => c.Camp, StringComparer.OrdinalIgnoreCase);
}

int Rows(string table, string[] words)
{
    var at = Array.IndexOf(words, "--so");
    var only = at >= 0 && at + 1 < words.Length ? words[at + 1].Split(',') : null;
    if (at >= 0) words = words[..at];
    var rows = Table(table);
    var count = 0;
    foreach (var name in rows.RowNames)
    {
        var row = rows[name]!;
        var haystack = name + "\n" + string.Join("\n", Leaves(row).Select(l => l.Value));
        if (!words.All(w => Has(haystack, w)) || ++count > 40) continue;
        Console.WriteLine($"\n{name}");
        foreach (var member in row.Members.Where(m => only?.Contains(m.Name, StringComparer.OrdinalIgnoreCase) ?? !StructNode.IsUninteresting(m.Value)))
            Console.WriteLine($"  {member.Name} = {member.Value.ToDisplay(400)}");
    }
    Console.WriteLine($"\n{count} de {rows.RowNames.Count} linhas{(count > 40 ? "; mostrei 40" : "")}");
    return 0;
}

int Texts(string[] words)
{
    var found = texts.Value.Where(t => words.All(w => Has(t.Key, w) || Has(t.Value, w))).OrderBy(t => t.Key, StringComparer.Ordinal).ToList();
    foreach (var (key, value) in found.Take(60)) Console.WriteLine($"{key} = {Regex.Replace(value, @"\s+", " ")}");
    Console.WriteLine($"\n{found.Count} textos{(found.Count > 60 ? "; mostrei 60" : "")}");
    return 0;
}

TableTree Table(string name)
{
    var path = $"{build.FullName}/legacy/SB/Content/Local/Data/{name}.uasset";
    if (!File.Exists(path)) throw new FileNotFoundException($"A {name} não está no cache. Confira o nome, ou rode sbmod vanilla build.");
    var tree = AssetTreeReader.Read(loader.Load(path));
    return tree.Table ?? throw new InvalidDataException($"{name}: {tree.OpaqueReason}");
}

// Todos os valores da linha, inclusive os de dentro de listas e de JSON, com a coluna em que estão
static IEnumerable<(string Column, string Value)> Leaves(StructNode row) => row.Members.SelectMany(m => Values(m.Value).Select(v => (m.Name, v)));

static IEnumerable<string> Values(ValueNode node) => node switch
{
    ScalarNode s when !StructNode.IsUninteresting(s) => [s.Text],
    StructNode s => s.Members.SelectMany(m => Values(m.Value)),
    ListNode l => l.Items.SelectMany(Values),
    MapNode m => m.Entries.SelectMany(e => Values(e.Key).Concat(Values(e.Value))),
    JsonCellNode j => Values(j.Root),
    _ => [],
};

static string Cell(StructNode row, string column) => row[column] is { } value ? string.Join(", ", Values(value)) : "";
string Text(string key) => Regex.Replace(texts.Value.GetValueOrDefault(key) ?? $"[{key}]", @"\s+", " ");
static string Short(string value) => value[(value.LastIndexOf('_') + 1)..];
static string Or(string value, string fallback) => value.Length > 0 ? value : fallback;
static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
static bool Has(string text, string part) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, part, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
static string ScriptFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

internal sealed record Node(string Kind, string Row);
