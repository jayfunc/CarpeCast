using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.Extensions.DependencyInjection;
using CarpeCast.ViewModels;

namespace CarpeCast.Views;

public sealed partial class PlayerPage : Page
{
    public PlayerViewModel ViewModel { get; }

    private readonly DispatcherTimer _seekDebounce;
    private bool _hasPendingSeek;
    private double _pendingSeekPosition;

    public PlayerPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<PlayerViewModel>();
        this.InitializeComponent();

        ViewModel.StartNetworking();

        _seekDebounce = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _seekDebounce.Tick += SeekDebounce_Tick;

        ProgressSlider.AddHandler(
            UIElement.PointerPressedEvent,
            new PointerEventHandler(ProgressSlider_PointerPressed),
            true);
        ProgressSlider.AddHandler(
            UIElement.PointerReleasedEvent,
            new PointerEventHandler(ProgressSlider_PointerReleased),
            true);
        ProgressSlider.PointerCaptureLost += (_, _) => EndSeeking(commit: true);

        Unloaded += (_, _) =>
        {
            _seekDebounce.Stop();
            _hasPendingSeek = false;
            ViewModel.IsUserSeeking = false;
        };
    }

    private void ProgressSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel == null || ViewModel.IsUserSeeking) return;

        // Ignore programmatic updates from the timer or SeekCommand itself
        if (Math.Abs(e.NewValue - ViewModel.CurrentPosition) <= 1.0) return;

        _pendingSeekPosition = e.NewValue;
        _hasPendingSeek = true;
        _seekDebounce.Stop();
        _seekDebounce.Start();
    }

    private void ProgressSlider_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // Freeze timeline extrapolation so the timer cannot move the thumb mid-drag.
        _seekDebounce.Stop();
        _hasPendingSeek = false;
        ViewModel.IsUserSeeking = true;
    }

    private void ProgressSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        EndSeeking(commit: true);
    }

    private void EndSeeking(bool commit)
    {
        if (!ViewModel.IsUserSeeking)
        {
            return;
        }

        ViewModel.IsUserSeeking = false;
        if (commit)
        {
            CommitSeek(ProgressSlider.Value);
        }
    }

    private void SeekDebounce_Tick(object? sender, object e)
    {
        _seekDebounce.Stop();
        if (!_hasPendingSeek)
        {
            return;
        }

        _hasPendingSeek = false;
        CommitSeek(_pendingSeekPosition);
    }

    private void CommitSeek(double position)
    {
        if (ViewModel == null) return;
        if (Math.Abs(position - ViewModel.CurrentPosition) <= 1.0) return;
        ViewModel.SeekCommand.Execute(position);
    }
}
