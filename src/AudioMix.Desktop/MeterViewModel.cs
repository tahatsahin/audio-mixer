using AudioMix.Application;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioMix.Desktop;

internal sealed partial class MeterViewModel : ObservableObject
{
    [ObservableProperty]
    private int percent;

    [ObservableProperty]
    private AudioActivity activity;

    public void Update(MeterReading reading)
    {
        Percent = (int)Math.Round(reading.DisplayPeak * 100);
        Activity = reading.Activity;
    }
}
