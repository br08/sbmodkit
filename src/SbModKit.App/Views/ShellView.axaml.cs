using Avalonia.Controls;

namespace SbModKit.App.Views;

/// <summary>Tudo o que há na janela. Os textos dos layouts são lidos ao criá-los: ao trocar de idioma, a janela cria outra.</summary>
public sealed partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();
        foreach (var (key, text) in ThemeMenus) Resources[key] = text;
    }

    /// <summary>Os menus que o tema abre com o botão direito, numa caixa de texto e numa barra de rolagem. Sem estes, saem sempre em inglês.</summary>
    private static Dictionary<string, string> ThemeMenus => new()
    {
        ["StringTextFlyoutCutText"] = Tr("Cut"),
        ["StringTextFlyoutCopyText"] = Tr("Copy"),
        ["StringTextFlyoutPasteText"] = Tr("Paste"),
        ["StringScrollBarScrollHere"] = Tr("Scroll here"),
        ["StringScrollBarTop"] = Tr("Top"),
        ["StringScrollBarBottom"] = Tr("Bottom"),
        ["StringScrollBarPageUp"] = Tr("Page up"),
        ["StringScrollBarPageDown"] = Tr("Page down"),
        ["StringScrollBarScrollUp"] = Tr("Scroll up"),
        ["StringScrollBarScrollDown"] = Tr("Scroll down"),
        ["StringScrollBarLeftEdge"] = Tr("Left edge"),
        ["StringScrollBarRightEdge"] = Tr("Right edge"),
        ["StringScrollBarPageLeft"] = Tr("Page left"),
        ["StringScrollBarPageRight"] = Tr("Page right"),
        ["StringScrollBarScrollLeft"] = Tr("Scroll left"),
        ["StringScrollBarScrollRight"] = Tr("Scroll right"),
    };
}
