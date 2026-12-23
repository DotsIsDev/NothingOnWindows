using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using NothingOnWindows.Core;

namespace NothingOnWindows;

public partial class MainWindow
{
    private readonly DispatcherTimer visualizerTimer = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    private readonly float[] visualizerLevels = new float[AudioSpectrum.BarCount];
    private AudioSpectrum? visualizerSpectrum;
    private AudioLoopbackCapture? visualizerCapture;

    private void InitializeAudioVisualizer()
    {
        visualizerTimer.Tick += (_, _) =>
        {
            visualizerSpectrum?.CopyLevels(visualizerLevels);
            FooterVisualizer.UpdateLevels(visualizerLevels);
        };
        Loaded += (_, _) => UpdateVisualizerCapture();
        IsVisibleChanged += (_, _) => UpdateVisualizerCapture();
        StateChanged += (_, _) => UpdateVisualizerCapture();
        Closed += (_, _) => StopVisualizerCapture();
        ApplyVisualizerPreferences();
    }

    private void ApplyVisualizerPreferences()
    {
        VisualizerToggle.IsChecked = preferences.AudioVisualizerEnabled;
        VisualizerToggle.ToolTip = preferences.AudioVisualizerEnabled ? "Turn audio visualizer off" : "Turn audio visualizer on";
        FooterVisualizer.Visibility = preferences.AudioVisualizerEnabled ? Visibility.Visible : Visibility.Collapsed;
        StatusLabel.Visibility = preferences.AudioVisualizerEnabled ? Visibility.Collapsed : Visibility.Visible;
        FooterVisualizer.SetGradient(preferences.AudioVisualizerGradient);
        GradientSwatch.Background = FooterVisualizer.GradientBrush;
        GradientButton.ToolTip = $"Color gradient · {FooterVisualizer.GradientName}\nClick to change";
        AutomationProperties.SetName(GradientButton, $"Audio visualizer color gradient, {FooterVisualizer.GradientName}");
        UpdateVisualizerCapture();
    }

    private void VisualizerToggle_Click(object sender, RoutedEventArgs e)
    {
        SaveVisualizerPreferences(preferences with { AudioVisualizerEnabled = VisualizerToggle.IsChecked == true });
    }

    private void GradientButton_Click(object sender, RoutedEventArgs e)
    {
        SaveVisualizerPreferences(preferences with { AudioVisualizerGradient = FooterVisualizer.NextGradientName });
    }

    private void SaveVisualizerPreferences(AppPreferences updated)
    {
        try
        {
            preferencesStore.Save(updated);
            preferences = updated;
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "Could not save audio visualizer preferences: " + ex.Message;
        }
        ApplyVisualizerPreferences();
    }

    private void UpdateVisualizerCapture()
    {
        if (!preferences.AudioVisualizerEnabled || !IsLoaded || !IsVisible || WindowState == WindowState.Minimized || windowClosed)
        {
            StopVisualizerCapture();
            return;
        }
        if (visualizerCapture != null) return;

        var spectrum = new AudioSpectrum();
        visualizerSpectrum = spectrum;
        visualizerCapture = new AudioLoopbackCapture(spectrum.AddSamples);
        visualizerTimer.Start();
    }

    private void StopVisualizerCapture()
    {
        visualizerTimer.Stop();
        visualizerCapture?.Dispose();
        visualizerCapture = null;
        visualizerSpectrum = null;
        Array.Clear(visualizerLevels);
        FooterVisualizer.Reset();
    }
}
