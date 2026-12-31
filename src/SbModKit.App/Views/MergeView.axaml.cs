using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SbModKit.App.ViewModels;

namespace SbModKit.App.Views;

public sealed partial class MergeView : UserControl
{
    private MergeViewModel? _merge;

    /// <summary>A posição da roda à vista; -1 enquanto as rodas são refeitas, quando nenhuma desliza.</summary>
    private int _place = -1;

    public MergeView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _merge?.PropertyChanged -= OnMergeChanged;
        _merge?.TypingStarted -= OnTypingStarted;
        _merge = DataContext as MergeViewModel;
        _merge?.PropertyChanged += OnMergeChanged;
        _merge?.TypingStarted += OnTypingStarted;
        _place = PlaceNow;
    }

    private int PlaceNow => _merge?.Wheel is { } wheel ? _merge.Wheels.IndexOf(wheel) : -1;

    private void OnMergeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MergeViewModel.Wheel)) return;
        var before = _place;
        _place = PlaceNow;
        if (before >= 0 && _place >= 0) WheelNow.Enter(Math.Sign(_place - before));
    }

    /// <summary>O campo só recebe o cursor depois de desenhado como o escolhido.</summary>
    private void OnTypingStarted() => Dispatcher.UIThread.Post(() => Conflict.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.IsVisible)?.Focus(), DispatcherPriority.Loaded);
}
