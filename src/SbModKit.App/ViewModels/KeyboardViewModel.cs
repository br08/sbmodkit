using SbModKit.Core.Domain;

namespace SbModKit.App.ViewModels;

/// <summary>De quem é uma tecla no desenho.</summary>
public enum KeyUse
{
    None,
    /// <summary>De outro mod do UE4SS que está ligado.</summary>
    Other,
    /// <summary>Do script aberto.</summary>
    Mine,
    /// <summary>Do script aberto e, com os mesmos modificadores, de outro mod que está ligado.</summary>
    Disputed,
}

/// <summary>Uma tecla no desenho.</summary>
/// <param name="Name">O nome dela no UE4SS; vazio nas que ele não conhece ou que mudam de um teclado para outro.</param>
/// <param name="Label">O que está escrito nela.</param>
/// <param name="Room">O lugar dela, em pontos, no bloco em que ela fica.</param>
public sealed record KeyCap(string Name, string Label, Avalonia.Rect Room, KeyUse Use = KeyUse.None)
{
    public bool IsMine => Use == KeyUse.Mine;

    public bool IsOther => Use == KeyUse.Other;

    public bool IsDisputed => Use == KeyUse.Disputed;

    public bool IsLong => Label.Length > 3;
}

/// <summary>Uma parte do teclado, que fica inteira numa linha.</summary>
public sealed record KeyBlock(IReadOnlyList<KeyCap> Keys)
{
    public Avalonia.Size Size { get; } = new(Keys.Max(k => k.Room.Right), Keys.Max(k => k.Room.Bottom));
}

/// <summary>Uma linha da lista embaixo do desenho.</summary>
/// <param name="Caps">"Ctrl" e "Num 6"; vazia para as teclas que o script escolhe ao rodar.</param>
public sealed record ShortcutItem(IReadOnlyList<string> Caps, string Text, bool IsDisputed);

/// <summary>As teclas de um script: num teclado desenhado, com as dos outros mods ligados, e numa lista, que tem todas.</summary>
public sealed class KeyboardViewModel
{
    private KeyboardViewModel(ScriptConfig config, IReadOnlyList<(ScriptKey Key, ModPackage Mod)> others)
    {
        var mine = config.KnownKeys.DistinctBy(k => k.Identity).ToList();
        var uses = new Dictionary<string, KeyUse>(StringComparer.Ordinal);
        foreach (var (key, _) in others) Mark(key, KeyUse.Other);
        foreach (var key in mine) Mark(key, others.Any(o => o.Key.IsSameAs(key)) ? KeyUse.Disputed : KeyUse.Mine);
        Blocks = [.. KeyboardLayout.Blocks.Select(block => new KeyBlock([.. block.Select(cap => cap.Name.Length > 0 && uses.TryGetValue(cap.Name, out var use) ? cap with { Use = use } : cap)]))];

        Shortcuts = [.. mine.Select(key => Clash(key) is { Count: > 0 } mods ? new ShortcutItem(CapsOf(key), SharedText(key, mods), true) : new ShortcutItem(CapsOf(key), Tr("no other mod that's on uses it"), false))];
        if (config.Keys.Any(k => k.IsRuntime)) Shortcuts = [.. Shortcuts, new ShortcutItem([], mine.Count == 0 ? Tr("keys that the script picks while running") : Tr("others that the script picks while running"), false)];

        HasDrawing = mine.Count > 0;
        Count = mine.Count == 0 ? null : Plural(mine.Count, "{0} shortcut", "{0} shortcuts");
        var loose = others.Where(o => !mine.Exists(o.Key.IsSameAs)).DistinctBy(o => (o.Key.Identity, o.Mod.Id)).ToList();
        OthersText = loose.Count == 0 ? null : Tr($"another mod that's on: {string.Join(", ", loose.Select(o => Tr($"{o.Key.Text} from {o.Mod.Label}")))}");
        var disputed = mine.Where(k => Clash(k).Count > 0).Select(k => k.Text).ToList();
        DisputedText = disputed.Count == 0 ? Tr("disputed: none") : Tr($"disputed: {ListOf(disputed)}");
        var absent = mine.Where(k => !KeyboardLayout.Has(k.Key!)).Select(k => KeyNames.Describe(k.Key!, [])).Distinct().ToList();
        AbsentText = absent.Count == 0 ? null : Plural(absent.Count, "Not on the drawing: {1}.", "Not on the drawing: {1}.", ListOf(absent));

        List<ModPackage> Clash(ScriptKey key) => [.. others.Where(o => o.Key.IsSameAs(key)).Select(o => o.Mod).DistinctBy(m => m.Id)];

        // Um modificador serve a várias teclas: a disputa é da tecla que ele acompanha.
        void Mark(ScriptKey key, KeyUse use)
        {
            uses[key.Key!] = Stronger(uses.GetValueOrDefault(key.Key!), use);
            foreach (var modifier in key.Modifiers) uses[modifier] = Stronger(uses.GetValueOrDefault(modifier), use == KeyUse.Other ? use : KeyUse.Mine);
        }

        static KeyUse Stronger(KeyUse a, KeyUse b) => a > b ? a : b;
    }

    /// <summary>O teclado de um script; nulo se ele não usa nenhuma tecla.</summary>
    /// <param name="others">As teclas dos outros mods do UE4SS que estão ligados.</param>
    public static KeyboardViewModel? Of(ScriptConfig? config, IReadOnlyList<(ScriptKey Key, ModPackage Mod)> others) => config is { Keys.Count: > 0 } ? new KeyboardViewModel(config, others) : null;

    /// <summary>"F9 também é usada pelo Azul, que está ligado."</summary>
    public static string SharedText(ScriptKey key, IReadOnlyList<ModPackage> mods) =>
        Plural(mods.Count, "{1} is also used by {2}, which is on.", "{1} is also used by {2}, which are on.", key.Text, ListOf(mods.Select(m => m.Label)));

    /// <summary>"Ctrl" e "J": cada tecla do atalho, na ordem em que se apertam.</summary>
    public static IReadOnlyList<string> CapsOf(ScriptKey key) => [.. key.Modifiers.Select(m => KeyNames.Describe("", [m]).TrimEnd('+')), KeyNames.Describe(key.Key!, [])];

    /// <summary>As partes do teclado: as letras, as setas e os números. Numa janela estreita, as duas últimas vão para baixo.</summary>
    public IReadOnlyList<KeyBlock> Blocks { get; }

    /// <summary>Se todas as teclas são escolhidas ao rodar, não há o que marcar num teclado.</summary>
    public bool HasDrawing { get; }

    /// <summary>Todas as teclas do script, inclusive as que não estão no desenho.</summary>
    public IReadOnlyList<ShortcutItem> Shortcuts { get; }

    /// <summary>"3 atalhos"; nulo se o script escolhe todos ao rodar, e não se sabe quantos são.</summary>
    public string? Count { get; }

    /// <summary>"de outro mod ligado: F3 do LineTraceMod"; nulo se nenhum outro usa teclas.</summary>
    public string? OthersText { get; }

    /// <summary>"disputada: F9".</summary>
    public string DisputedText { get; }

    /// <summary>As teclas que o desenho não mostra, como um botão do mouse; nulo se ele mostra todas.</summary>
    public string? AbsentText { get; }
}

/// <summary>
/// O lugar de cada tecla. As de pontuação ficam sem nome: o sinal delas muda do teclado brasileiro para o americano, e o UE4SS as
/// chama pelo lugar que têm no americano.
/// </summary>
public static class KeyboardLayout
{
    /// <summary>O lado de uma tecla comum, em pontos: com ele, as letras cabem ao lado da lista de mods na menor janela.</summary>
    private const double Side = 33;

    private const double Gap = 3;

    public static IReadOnlyList<IReadOnlyList<KeyCap>> Blocks { get; } =
    [
        [
            .. Row(0, [("ESCAPE", "Esc", 1), Space(0.75), .. Functions(1), Space(0.5), .. Functions(5), Space(0.5), .. Functions(9)]),
            .. Row(1, [Blank, ("ONE", "1", 1), ("TWO", "2", 1), ("THREE", "3", 1), ("FOUR", "4", 1), ("FIVE", "5", 1), ("SIX", "6", 1), ("SEVEN", "7", 1), ("EIGHT", "8", 1), ("NINE", "9", 1), ("ZERO", "0", 1), Blank, Blank, ("BACKSPACE", "←", 1.75)]),
            .. Row(2, [("TAB", "Tab", 1.5), .. Letters("QWERTYUIOP"), Blank, Blank, ("", "", 1.25)]),
            .. Row(3, [("CAPS_LOCK", "Caps", 1.75), .. Letters("ASDFGHJKL"), Blank, Blank, ("RETURN", "Enter", 2)]),
            .. Row(4, [("SHIFT", "Shift", 2.25), .. Letters("ZXCVBNM"), Blank, Blank, Blank, ("", "Shift", 2.5)]),
            .. Row(5, [("CONTROL", "Ctrl", 1.25), ("LEFT_WIN", "Win", 1.25), ("ALT", "Alt", 1.25), ("SPACE", "", 6.25), ("", "Alt", 1.25), ("APPS", "Menu", 1.25), ("", "Ctrl", 2.25)]),
        ],
        [
            .. Row(0, [("PRINT_SCREEN", "PrtSc", 1), ("SCROLL_LOCK", "ScrLk", 1), ("PAUSE", "Pause", 1)]),
            .. Row(1, [("INS", "Ins", 1), ("HOME", "Home", 1), ("PAGE_UP", "PgUp", 1)]),
            .. Row(2, [("DEL", "Del", 1), ("END", "End", 1), ("PAGE_DOWN", "PgDn", 1)]),
            .. Row(4, [Space(1), ("UP_ARROW", "↑", 1)]),
            .. Row(5, [("LEFT_ARROW", "←", 1), ("DOWN_ARROW", "↓", 1), ("RIGHT_ARROW", "→", 1)]),
        ],
        [
            .. Row(1, [("NUM_LOCK", "Num", 1), ("DIVIDE", "/", 1), ("MULTIPLY", "*", 1), ("SUBTRACT", "-", 1)]),
            .. Row(2, [("NUM_SEVEN", "7", 1), ("NUM_EIGHT", "8", 1), ("NUM_NINE", "9", 1)]),
            .. Row(3, [("NUM_FOUR", "4", 1), ("NUM_FIVE", "5", 1), ("NUM_SIX", "6", 1)]),
            .. Row(4, [("NUM_ONE", "1", 1), ("NUM_TWO", "2", 1), ("NUM_THREE", "3", 1)]),
            .. Row(5, [("NUM_ZERO", "0", 2), ("DECIMAL", "", 1)]),
            Tall("ADD", "+", 2),
            Tall("", "Enter", 4),
        ],
    ];

    /// <summary>A tecla está no desenho, no mesmo lugar em qualquer teclado.</summary>
    public static bool Has(string name) => Names.Contains(name);

    private static readonly HashSet<string> Names = [.. Blocks.SelectMany(b => b).Select(k => k.Name).Where(n => n.Length > 0)];

    private static (string, string?, double) Blank => ("", "", 1);

    /// <summary>Um vão entre duas teclas.</summary>
    private static (string, string?, double) Space(double width) => ("", null, width);

    private static IEnumerable<(string, string?, double)> Functions(int first) => Enumerable.Range(first, 4).Select(i => ($"F{i}", (string?)$"F{i}", 1.0));

    private static IEnumerable<(string, string?, double)> Letters(string letters) => letters.Select(l => (l.ToString(), (string?)l.ToString(), 1.0));

    private static IEnumerable<KeyCap> Row(int row, IEnumerable<(string Name, string? Label, double Width)> keys)
    {
        var x = 0.0;
        foreach (var (name, label, width) in keys)
        {
            if (label is not null) yield return new KeyCap(name, label, new Avalonia.Rect(x, TopOf(row), (width * Side) - Gap, Side - Gap));
            x += width * Side;
        }
    }

    /// <summary>Uma tecla de duas linhas, na última coluna dos números.</summary>
    private static KeyCap Tall(string name, string label, int row) => new(name, label, new Avalonia.Rect(3 * Side, TopOf(row), Side - Gap, (2 * Side) - Gap));

    /// <summary>A linha de F1 a F12 fica um pouco afastada das outras.</summary>
    private static double TopOf(int row) => row == 0 ? 0 : (row * Side) + 10;
}
