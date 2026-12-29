using System.Text.RegularExpressions;

namespace SbModKit.Core.Domain;

/// <summary>As teclas que o UE4SS conhece, como os scripts as escrevem e como mostrá-las.</summary>
public static partial class KeyNames
{
    /// <summary>A ordem em que os modificadores aparecem.</summary>
    public static IReadOnlyList<string> ModifierOrder { get; } = ["CONTROL", "SHIFT", "ALT"];

    /// <summary>Os nomes de <c>Key</c> no UE4SS, da lista no fim do <c>Keybinds/Scripts/main.lua</c> que vem com ele.</summary>
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "LEFT_MOUSE_BUTTON", "RIGHT_MOUSE_BUTTON", "CANCEL", "MIDDLE_MOUSE_BUTTON", "XBUTTON_ONE", "XBUTTON_TWO", "BACKSPACE", "TAB",
        "CLEAR", "RETURN", "PAUSE", "CAPS_LOCK", "IME_KANA", "IME_HANGUEL", "IME_HANGUL", "IME_ON", "IME_JUNJA", "IME_FINAL", "IME_HANJA",
        "IME_KANJI", "IME_OFF", "ESCAPE", "IME_CONVERT", "IME_NONCONVERT", "IME_ACCEPT", "IME_MODECHANGE", "SPACE", "PAGE_UP", "PAGE_DOWN",
        "END", "HOME", "LEFT_ARROW", "UP_ARROW", "RIGHT_ARROW", "DOWN_ARROW", "SELECT", "PRINT", "EXECUTE", "PRINT_SCREEN", "INS", "DEL",
        "HELP", "ZERO", "ONE", "TWO", "THREE", "FOUR", "FIVE", "SIX", "SEVEN", "EIGHT", "NINE", "A", "B", "C", "D", "E", "F", "G", "H",
        "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "LEFT_WIN", "RIGHT_WIN", "APPS",
        "SLEEP", "NUM_ZERO", "NUM_ONE", "NUM_TWO", "NUM_THREE", "NUM_FOUR", "NUM_FIVE", "NUM_SIX", "NUM_SEVEN", "NUM_EIGHT", "NUM_NINE",
        "MULTIPLY", "ADD", "SEPARATOR", "SUBTRACT", "DECIMAL", "DIVIDE", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10",
        "F11", "F12", "F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24", "NUM_LOCK", "SCROLL_LOCK",
        "BROWSER_BACK", "BROWSER_FORWARD", "BROWSER_REFRESH", "BROWSER_STOP", "BROWSER_SEARCH", "BROWSER_FAVORITES", "BROWSER_HOME",
        "VOLUME_MUTE", "VOLUME_DOWN", "VOLUME_UP", "MEDIA_NEXT_TRACK", "MEDIA_PREV_TRACK", "MEDIA_STOP", "MEDIA_PLAY_PAUSE", "LAUNCH_MAIL",
        "LAUNCH_MEDIA_SELECT", "LAUNCH_APP1", "LAUNCH_APP2", "OEM_ONE", "OEM_PLUS", "OEM_COMMA", "OEM_MINUS", "OEM_PERIOD", "OEM_TWO",
        "OEM_THREE", "OEM_FOUR", "OEM_FIVE", "OEM_SIX", "OEM_SEVEN", "OEM_EIGHT", "OEM_102", "IME_PROCESS", "PACKET", "ATTN", "CRSEL",
        "EXSEL", "EREOF", "PLAY", "ZOOM", "PA1", "OEM_CLEAR",
    };

    private static readonly string[] Digits = ["ZERO", "ONE", "TWO", "THREE", "FOUR", "FIVE", "SIX", "SEVEN", "EIGHT", "NINE"];

    /// <summary>Outros jeitos de escrever uma tecla, já sem espaços, <c>_</c> e <c>-</c>, em maiúsculas.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["INSERT"] = "INS", ["DELETE"] = "DEL", ["PAGEUP"] = "PAGE_UP", ["PGUP"] = "PAGE_UP", ["PAGEDOWN"] = "PAGE_DOWN", ["PGDN"] = "PAGE_DOWN",
        ["PGDOWN"] = "PAGE_DOWN", ["SCROLLLOCK"] = "SCROLL_LOCK", ["NUMLOCK"] = "NUM_LOCK", ["CAPSLOCK"] = "CAPS_LOCK", ["SPACEBAR"] = "SPACE",
        ["ENTER"] = "RETURN", ["ESC"] = "ESCAPE", ["UP"] = "UP_ARROW", ["DOWN"] = "DOWN_ARROW", ["LEFT"] = "LEFT_ARROW", ["RIGHT"] = "RIGHT_ARROW",
        ["UPARROW"] = "UP_ARROW", ["DOWNARROW"] = "DOWN_ARROW", ["LEFTARROW"] = "LEFT_ARROW", ["RIGHTARROW"] = "RIGHT_ARROW",
        ["PRINTSCREEN"] = "PRINT_SCREEN", ["PRTSC"] = "PRINT_SCREEN",
    };

    private static readonly Dictionary<string, string> ModifierAliases = new(StringComparer.Ordinal)
    {
        ["CTRL"] = "CONTROL", ["CONTROL"] = "CONTROL", ["SHIFT"] = "SHIFT", ["ALT"] = "ALT",
    };

    /// <summary>É o nome de uma tecla no UE4SS, como em <c>Key.F9</c>.</summary>
    public static bool IsKnown(string name) => Known.Contains(name);

    /// <summary>É o nome de um modificador no UE4SS, como em <c>ModifierKey.CONTROL</c>.</summary>
    public static bool IsModifier(string name) => ModifierOrder.Contains(name);

    /// <summary>Os modificadores sem repetição, na ordem em que aparecem.</summary>
    public static IReadOnlyList<string> Sort(IEnumerable<string> modifiers) => [.. ModifierOrder.Where(m => modifiers.Contains(m))];

    /// <summary>
    /// Lê uma tecla escrita como texto, como num <c>MenuKey = "F6"</c>: <c>N</c>, <c>5</c>, <c>F6</c>, <c>PageUp</c>,
    /// <c>Num5</c>, <c>Ctrl+H</c> ou o nome do UE4SS. Nulo se não é uma tecla, como um texto vazio.
    /// </summary>
    public static (string Key, IReadOnlyList<string> Modifiers)? Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Any(p => p.Length == 0)) return null;
        var modifiers = new List<string>();
        foreach (var part in parts[..^1])
        {
            if (!ModifierAliases.TryGetValue(part.ToUpperInvariant(), out var modifier)) return null;
            modifiers.Add(modifier);
        }
        return KeyOf(parts[^1]) is { } key ? (key, Sort(modifiers)) : null;
    }

    /// <summary>"Ctrl+Num 6", "F9", "Page Up".</summary>
    public static string Describe(string key, IReadOnlyList<string> modifiers)
    {
        var name = DisplayOf(key)
            ?? (Array.IndexOf(Digits, key) is >= 0 and var digit ? digit.ToString() : null)
            ?? (key.StartsWith("NUM_", StringComparison.Ordinal) && Array.IndexOf(Digits, key[4..]) is >= 0 and var num ? $"Num {num}" : key);
        return string.Concat(modifiers.Select(m => m switch { "CONTROL" => "Ctrl+", "SHIFT" => "Shift+", _ => "Alt+" })) + name;
    }

    /// <summary>O nome para mostrar de uma tecla cujo nome no UE4SS não diz muito; nulo para as outras.</summary>
    private static string? DisplayOf(string key) => key switch
    {
        "PAGE_UP" => "Page Up",
        "PAGE_DOWN" => "Page Down",
        "INS" => "Insert",
        "DEL" => "Delete",
        "HOME" => "Home",
        "END" => "End",
        "SPACE" => Tr("Space"),
        "RETURN" => "Enter",
        "ESCAPE" => "Esc",
        "TAB" => "Tab",
        "BACKSPACE" => "Backspace",
        "PAUSE" => "Pause",
        "CAPS_LOCK" => "Caps Lock",
        "NUM_LOCK" => "Num Lock",
        "SCROLL_LOCK" => "Scroll Lock",
        "PRINT_SCREEN" => "Print Screen",
        "UP_ARROW" => Tr("Up Arrow"),
        "DOWN_ARROW" => Tr("Down Arrow"),
        "LEFT_ARROW" => Tr("Left Arrow"),
        "RIGHT_ARROW" => Tr("Right Arrow"),
        "MULTIPLY" => "Num *",
        "ADD" => "Num +",
        "SUBTRACT" => "Num -",
        "DIVIDE" => "Num /",
        "DECIMAL" => Tr("Num ."),
        "LEFT_MOUSE_BUTTON" => Tr("left mouse button"),
        "RIGHT_MOUSE_BUTTON" => Tr("right mouse button"),
        "MIDDLE_MOUSE_BUTTON" => Tr("middle mouse button"),
        // As teclas OEM mudam de lugar conforme o teclado; o caractere é o do teclado americano, para quem quiser procurar.
        "OEM_ONE" => OnUsKeyboard(key, ';'),
        "OEM_TWO" => OnUsKeyboard(key, '/'),
        "OEM_THREE" => OnUsKeyboard(key, '`'),
        "OEM_FOUR" => OnUsKeyboard(key, '['),
        "OEM_FIVE" => OnUsKeyboard(key, '\\'),
        "OEM_SIX" => OnUsKeyboard(key, ']'),
        "OEM_SEVEN" => OnUsKeyboard(key, '\''),
        "OEM_PLUS" => OnUsKeyboard(key, '='),
        "OEM_MINUS" => OnUsKeyboard(key, '-'),
        "OEM_COMMA" => OnUsKeyboard(key, ','),
        "OEM_PERIOD" => OnUsKeyboard(key, '.'),
        _ => null,
    };

    private static string OnUsKeyboard(string key, char character) => Tr($"{key} ({character} on a US keyboard)");

    private static string? KeyOf(string text)
    {
        var upper = text.ToUpperInvariant();
        if (Known.Contains(upper)) return upper;
        var compact = upper.Replace(" ", "").Replace("_", "").Replace("-", "");
        if (compact.Length == 1 && char.IsAsciiDigit(compact[0])) return Digits[compact[0] - '0'];
        if (NumpadPattern().Match(compact) is { Success: true } numpad) return "NUM_" + Digits[numpad.Groups[1].Value[0] - '0'];
        return Aliases.GetValueOrDefault(compact) ?? (Known.Contains(compact) ? compact : null);
    }

    [GeneratedRegex(@"^(?:NUM|NUMPAD|KP)([0-9])$")]
    private static partial Regex NumpadPattern();
}
