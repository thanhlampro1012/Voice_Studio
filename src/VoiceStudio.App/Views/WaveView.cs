using System.Windows;
using System.Windows.Media;

namespace VoiceStudio.App.Views;

/// <summary>Sóng âm của một bản thu. Phần đã nghe tô đậm.</summary>
public sealed class WaveView : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = Register<IReadOnlyList<float>?>(nameof(Peaks), null);
    public static readonly DependencyProperty ProgressProperty = Register(nameof(Progress), 0.0);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty RestProperty = Register<Brush?>(nameof(Rest), null);

    public IReadOnlyList<float>? Peaks { get => (IReadOnlyList<float>?)GetValue(PeaksProperty); set => SetValue(PeaksProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Rest { get => (Brush?)GetValue(RestProperty); set => SetValue(RestProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        const double bar = 3;
        const double pitch = 5;
        var count = (int)(ActualWidth / pitch);
        if (count <= 0)
        {
            return;
        }

        var peaks = Peaks;
        var top = peaks is { Count: > 0 } ? Math.Max(0.08f, peaks.Max()) : 1f;
        for (var i = 0; i < count; i++)
        {
            var value = 0f;
            if (peaks is { Count: > 0 })
            {
                var from = i * peaks.Count / count;
                var to = Math.Max(from + 1, (i + 1) * peaks.Count / count);
                for (var k = from; k < to; k++)
                {
                    value = Math.Max(value, peaks[k]);
                }
            }
            var h = Math.Max(3, Math.Sqrt(value / top) * ActualHeight);
            var played = Progress > 0 && (i + 0.5) / count <= Progress;
            dc.DrawRoundedRectangle(played ? Fill : Rest, null, new Rect(i * pitch, (ActualHeight - h) / 2, bar, h), 1.5, 1.5);
        }
    }

    private static DependencyProperty Register<T>(string name, T initial) =>
        DependencyProperty.Register(name, typeof(T), typeof(WaveView), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
