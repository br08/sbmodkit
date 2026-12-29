using Avalonia;
using Avalonia.Controls.Primitives;

namespace SbModKit.App.Views;

/// <summary>O título de uma parte da tela, com quantas coisas há nela. O desenho está no <c>Styles.axaml</c>.</summary>
public sealed class SectionTitle : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<SectionTitle, string?>(nameof(Text));

    public static readonly StyledProperty<string?> NoteProperty = AvaloniaProperty.Register<SectionTitle, string?>(nameof(Note));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>"28 grupos, 1.032 mudanças"; nulo se não há o que contar.</summary>
    public string? Note
    {
        get => GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }
}
