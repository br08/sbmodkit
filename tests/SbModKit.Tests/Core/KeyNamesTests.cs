using SbModKit.Core.Domain;

namespace SbModKit.Tests.Core;

/// <summary>As teclas escritas como texto nas configurações dos scripts, e como o programa as mostra.</summary>
public class KeyNamesTests
{
    [Theory]
    [InlineData("N", "N", "")]
    [InlineData("n", "N", "")]
    [InlineData("5", "FIVE", "")]
    [InlineData("F6", "F6", "")]
    [InlineData("f24", "F24", "")]
    [InlineData("PageUp", "PAGE_UP", "")]
    [InlineData("Page Down", "PAGE_DOWN", "")]
    [InlineData("Insert", "INS", "")]
    [InlineData("ScrollLock", "SCROLL_LOCK", "")]
    [InlineData("Num5", "NUM_FIVE", "")]
    [InlineData("Numpad0", "NUM_ZERO", "")]
    [InlineData("NUM_SIX", "NUM_SIX", "")]
    [InlineData("OEM_FOUR", "OEM_FOUR", "")]
    [InlineData("Ctrl+H", "H", "CONTROL")]
    [InlineData("Shift + Alt + F1", "F1", "SHIFT+ALT")]
    [InlineData("alt+ctrl+del", "DEL", "CONTROL+ALT")]
    public void Le_uma_tecla_escrita_como_texto(string text, string key, string modifiers)
    {
        var parsed = KeyNames.Parse(text);

        Assert.NotNull(parsed);
        Assert.Equal((key, modifiers), (parsed.Value.Key, string.Join('+', parsed.Value.Modifiers)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é tecla")]
    [InlineData("F25")]
    [InlineData("Ctrl+")]
    [InlineData("Win+N")]
    [InlineData("NN")]
    public void Recusa_o_que_nao_e_tecla(string text) => Assert.Null(KeyNames.Parse(text));

    [Fact]
    public void Mostra_as_teclas_com_nomes_conhecidos()
    {
        Assert.Equal("Ctrl+Num 6", KeyNames.Describe("NUM_SIX", ["CONTROL"]));
        Assert.Equal("Insert", KeyNames.Describe("INS", []));
        Assert.Equal("Page Up", KeyNames.Describe("PAGE_UP", []));
        Assert.Equal("Shift+7", KeyNames.Describe("SEVEN", ["SHIFT"]));
        Assert.Equal("OEM_FOUR ([ no teclado americano)", KeyNames.Describe("OEM_FOUR", []));
        Assert.Equal("F9", KeyNames.Describe("F9", []));
    }
}
