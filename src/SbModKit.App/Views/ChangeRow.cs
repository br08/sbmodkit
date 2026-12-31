using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace SbModKit.App.Views;

/// <summary>Uma linha do que muda no jogo: o sinal do que entra ou sai, o nome e o que acontece com ele. O desenho está no <c>Styles.axaml</c>.</summary>
public sealed class ChangeRow : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<ChangeRow, string?>(nameof(Text));

    public static readonly StyledProperty<string?> NoteProperty = AvaloniaProperty.Register<ChangeRow, string?>(nameof(Note));

    /// <summary>Verdadeiro se entra no jogo, falso se sai, e nulo se nem um nem outro: aí não há sinal.</summary>
    public static readonly StyledProperty<bool?> EntersProperty = AvaloniaProperty.Register<ChangeRow, bool?>(nameof(Enters));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? Note
    {
        get => GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    public bool? Enters
    {
        get => GetValue(EntersProperty);
        set => SetValue(EntersProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != EntersProperty) return;
        PseudoClasses.Set(":enters", Enters == true);
        PseudoClasses.Set(":leaves", Enters == false);
    }
}
