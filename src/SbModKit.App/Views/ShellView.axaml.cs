using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

/// <summary>Tudo o que há na janela. Os textos dos layouts são lidos ao criá-los: ao trocar de idioma, a janela cria outra.</summary>
public sealed partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();
        foreach (var (key, text) in ThemeMenus) Resources[key] = text;
    }

    /// <summary>Com o teclado nas abas, ele acompanha a que abriu: senão, as setas partiriam da antiga.</summary>
    private void OnPageChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Tabs.IsKeyboardFocusWithin && Tabs.SelectedItem is { } page) Tabs.ContainerFromItem(page)?.Focus(NavigationMethod.Directional);
    }

    /// <summary>A contagem leva aos perfis. Não é uma ligação do layout porque, ao trocar de idioma, o layout antigo ficaria sem os dados e com um erro.</summary>
    private void OnStatusClick(object? sender, RoutedEventArgs e) => ((ShellViewModel)DataContext!).ShowProfiles();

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
