using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace VoiceStudio.App.Views;

/// <summary>Vệt nốt đang hát, trôi từ phải sang trái trên các dòng kẻ là những nốt thuộc giọng bài hát.</summary>
public sealed class PitchTrail : FrameworkElement
{
    private const int Capacity = 110;
    private static readonly string[] Vi = ["Đô", "Đô thăng", "Rê", "Rê thăng", "Mi", "Fa", "Fa thăng", "Son", "Son thăng", "La", "La thăng", "Si"];
    private static readonly string[] En = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] Minor = [0, 2, 3, 5, 7, 8, 10];

    public static readonly DependencyProperty KeyProperty = Register(nameof(Key), "C");
    public static readonly DependencyProperty ScaleProperty = Register(nameof(Scale), "chromatic");
    public static readonly DependencyProperty IsEnglishProperty = Register(nameof(IsEnglish), false);
    public static readonly DependencyProperty LineBrushProperty = Register<Brush?>(nameof(LineBrush), null);
    public static readonly DependencyProperty TextBrushProperty = Register<Brush?>(nameof(TextBrush), null);
    public static readonly DependencyProperty GoodBrushProperty = Register<Brush?>(nameof(GoodBrush), null);
    public static readonly DependencyProperty OffBrushProperty = Register<Brush?>(nameof(OffBrush), null);

    private readonly List<(double Midi, bool Good)> _points = [];
    private double _center = 60;

    public string Key { get => (string)GetValue(KeyProperty); set => SetValue(KeyProperty, value); }
    public string Scale { get => (string)GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public bool IsEnglish { get => (bool)GetValue(IsEnglishProperty); set => SetValue(IsEnglishProperty, value); }
    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush? TextBrush { get => (Brush?)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush? GoodBrush { get => (Brush?)GetValue(GoodBrushProperty); set => SetValue(GoodBrushProperty, value); }
    public Brush? OffBrush { get => (Brush?)GetValue(OffBrushProperty); set => SetValue(OffBrushProperty, value); }

    public static string NoteName(int midi, bool english) => (english ? En : Vi)[((midi % 12) + 12) % 12];

    public static bool IsInScale(int midi, string key, string scale)
    {
        if (scale is not ("major" or "minor"))
        {
            return true;
        }
        var root = Math.Max(0, Array.IndexOf(En, key));
        return (scale == "minor" ? Minor : Major).Contains((((midi - root) % 12) + 12) % 12);
    }

    /// <summary>Thêm một điểm. NaN là lúc nghỉ hơi.</summary>
    public void Push(double midi, bool good)
    {
        _points.Add((midi, good));
        if (_points.Count > Capacity)
        {
            _points.RemoveAt(0);
        }
        if (!double.IsNaN(midi))
        {
            // Khung nhìn trôi theo giọng, chỉ khi giọng ra gần mép.
            var gap = midi - _center;
            if (Math.Abs(gap) > 5)
            {
                _center += (gap - (Math.Sign(gap) * 5)) * 0.2;
            }
        }
        InvalidateVisual();
    }

    public void Clear()
    {
        _points.Clear();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double gutter = 66;
        const double span = 15;
        if (ActualHeight <= 20 || ActualWidth <= gutter + 20)
        {
            return;
        }

        double Y(double midi) => (ActualHeight / 2) - ((midi - _center) * ActualHeight / span);
        double X(int i) => gutter + ((i + (Capacity - _points.Count)) * (ActualWidth - gutter - 8) / Capacity);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface((FontFamily)GetValue(System.Windows.Documents.TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        var last = double.NegativeInfinity;
        for (var midi = (int)Math.Floor(_center + (span / 2)); midi >= _center - (span / 2); midi--)
        {
            if (!IsInScale(midi, Key, Scale))
            {
                continue;
            }
            var y = Y(midi);
            var natural = !En[((midi % 12) + 12) % 12].Contains('#');
            if (natural || Scale is "major" or "minor")
            {
                dc.DrawRectangle(LineBrush, null, new Rect(gutter, y - 0.5, ActualWidth - gutter, 1));
                if (y - last > 14 && y > 8 && y < ActualHeight - 8)
                {
                    var text = new FormattedText(NoteName(midi, IsEnglish), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 12, TextBrush, dpi);
                    dc.DrawText(text, new Point(gutter - 10 - text.Width, y - (text.Height / 2)));
                    last = y;
                }
            }
        }

        for (var i = 1; i < _points.Count; i++)
        {
            var (m0, _) = _points[i - 1];
            var (m1, good) = _points[i];
            if (double.IsNaN(m0) || double.IsNaN(m1) || Math.Abs(m1 - m0) > 4)
            {
                continue;
            }
            dc.DrawLine(new Pen(good ? GoodBrush : OffBrush, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(X(i - 1), Y(m0)), new Point(X(i), Y(m1)));
        }
        if (_points.Count > 0 && _points[^1] is { Midi: var now, Good: var nowGood } && !double.IsNaN(now))
        {
            dc.DrawEllipse(nowGood ? GoodBrush : OffBrush, null, new Point(X(_points.Count - 1), Y(now)), 7, 7);
        }
        dc.Pop();
    }

    private static DependencyProperty Register<T>(string name, T initial) =>
        DependencyProperty.Register(name, typeof(T), typeof(PitchTrail), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
