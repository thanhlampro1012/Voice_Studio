using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VoiceStudio.App.Views;

/// <summary>Đơn vị của một thanh kéo, quyết định chữ hiện bên phải.</summary>
public enum FaderUnit
{
    Percent = 0,
    Decibel,
    Pitch,
    Tone,
    Milliseconds,
    Ratio
}

/// <summary>Một dòng chỉnh: tên, thanh kéo, giá trị nói bằng lời, và nút trả về mức ban đầu chỉ hiện khi đã lệch.</summary>
public sealed class Fader : Grid
{
    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), string.Empty);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Fader),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((Fader)d).Sync()));
    public static readonly DependencyProperty MinimumProperty = Register(nameof(Minimum), 0.0);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 1.0);
    public static readonly DependencyProperty StepProperty = Register(nameof(Step), 0.01);
    public static readonly DependencyProperty HomeProperty = Register(nameof(Home), double.NaN);
    public static readonly DependencyProperty UnitProperty = Register(nameof(Unit), FaderUnit.Percent);
    public static readonly DependencyProperty IsEnglishProperty = Register(nameof(IsEnglish), false);

    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Slider _slider = new() { VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Button _reset = new() { Margin = new Thickness(2, 0, 0, 0) };
    private bool _syncing;

    public Fader()
    {
        MinHeight = 38;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 90 });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        SetColumn(_slider, 1);
        SetColumn(_text, 2);
        SetColumn(_reset, 3);
        Children.Add(_label);
        Children.Add(_slider);
        Children.Add(_text);
        Children.Add(_reset);

        _slider.SetResourceReference(StyleProperty, "FaderSlider");
        _reset.SetResourceReference(StyleProperty, "ResetButton");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        _slider.ValueChanged += (_, e) =>
        {
            if (!_syncing)
            {
                SetCurrentValue(ValueProperty, e.NewValue);
            }
        };
        _slider.MouseDoubleClick += (_, _) => GoHome();
        _reset.Click += (_, _) => GoHome();
        Loaded += (_, _) => Sync();
    }

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Step { get => (double)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    /// <summary>Mức ban đầu của giọng đang chọn. NaN nghĩa là không có nút trả về.</summary>
    public double Home { get => (double)GetValue(HomeProperty); set => SetValue(HomeProperty, value); }
    public FaderUnit Unit { get => (FaderUnit)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public bool IsEnglish { get => (bool)GetValue(IsEnglishProperty); set => SetValue(IsEnglishProperty, value); }

    private void GoHome()
    {
        if (!double.IsNaN(Home))
        {
            SetCurrentValue(ValueProperty, Home);
            _slider.Focus();
        }
    }

    private void Sync()
    {
        // Lúc đọc XAML các thuộc tính được gán lần lượt, đợi đủ rồi mới tính.
        if (Maximum <= Minimum)
        {
            return;
        }
        _syncing = true;
        _slider.Minimum = Minimum;
        _slider.Maximum = Maximum;
        _slider.TickFrequency = Step;
        _slider.IsSnapToTickEnabled = true;
        _slider.SmallChange = Step;
        _slider.LargeChange = (Maximum - Minimum) / 10;
        _slider.Value = Value;
        _syncing = false;

        _label.Text = Label;
        _text.Text = Describe(Unit, Value, IsEnglish);
        _reset.Visibility = !double.IsNaN(Home) && Math.Abs(Home - Value) > (Step * 0.6) ? Visibility.Visible : Visibility.Hidden;
        _reset.ToolTip = IsEnglish ? "Back to the original" : "Trả về như cũ";
        AutomationProperties.SetName(_slider, Label);
        AutomationProperties.SetItemStatus(_slider, _text.Text);
        AutomationProperties.SetName(_reset, IsEnglish ? $"Reset {Label}" : $"Trả {Label} về như cũ");
    }

    public static string Describe(FaderUnit unit, double value, bool english) => unit switch
    {
        FaderUnit.Pitch => DescribePitch(value, english),
        FaderUnit.Tone => DescribeTone(value, english),
        FaderUnit.Decibel => Math.Abs(value) < 0.05 ? "0 dB" : $"{Number(value, "+0.#;-0.#", english)} dB",
        FaderUnit.Milliseconds => english ? $"{value / 1000:0.00} s" : $"{Number(value / 1000, "0.00", false)} giây",
        FaderUnit.Ratio => value < 1.05 ? (english ? "Off" : "Không") : (english ? $"{Number(value, "0.#", true)} to 1" : $"{Number(value, "0.#", false)} lần"),
        _ => $"{Math.Round(value * 100)}%"
    };

    /// <summary>Số theo cách viết của ngôn ngữ đang chọn: tiếng Việt dùng dấu phẩy.</summary>
    private static string Number(double value, string format, bool english)
    {
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        return english ? text : text.Replace('.', ',');
    }

    public static string DescribePitch(double value, bool english)
    {
        if (Math.Abs(value) < 0.05)
        {
            return english ? "As it is" : "Như thật";
        }
        var steps = Number(Math.Abs(value), "0.#", english);
        return value > 0
            ? (english ? $"{steps} higher" : $"Cao hơn {steps} nấc")
            : (english ? $"{steps} lower" : $"Thấp hơn {steps} nấc");
    }

    public static string DescribeTone(double value, bool english)
    {
        var size = Math.Abs(value);
        if (size < 0.05)
        {
            return english ? "Even" : "Vừa";
        }
        var warm = value < 0;
        return size switch
        {
            < 2.05 => warm ? (english ? "A bit warm" : "Hơi ấm") : (english ? "A bit bright" : "Hơi sáng"),
            < 4.05 => warm ? (english ? "Warm" : "Ấm") : (english ? "Bright" : "Sáng"),
            _ => warm ? (english ? "Very warm" : "Rất ấm") : (english ? "Very bright" : "Rất sáng")
        };
    }

    private static DependencyProperty Register<T>(string name, T initial) =>
        DependencyProperty.Register(name, typeof(T), typeof(Fader), new PropertyMetadata(initial, (d, _) => ((Fader)d).Sync()));
}

/// <summary>Vạch của thanh kéo: phần tô đậm bắt đầu từ số 0 nếu thanh có hai phía.</summary>
public sealed class FaderTrack : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty MinimumProperty = Register(nameof(Minimum), 0.0);
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 1.0);
    public static readonly DependencyProperty RailProperty = Register<Brush?>(nameof(Rail), null);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public Brush? Rail { get => (Brush?)GetValue(RailProperty); set => SetValue(RailProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        const double thumb = 20;
        const double thick = 6;
        var span = Maximum - Minimum;
        if (span <= 0 || ActualWidth <= thumb)
        {
            return;
        }
        double X(double v) => (thumb / 2) + (Math.Clamp((v - Minimum) / span, 0, 1) * (ActualWidth - thumb));
        var y = (ActualHeight - thick) / 2;
        dc.DrawRoundedRectangle(Rail, null, new Rect(2, y, ActualWidth - 4, thick), thick / 2, thick / 2);
        var twoSided = Minimum < 0 && Maximum > 0;
        var from = twoSided ? X(0) : 2;
        var to = X(Value);
        dc.DrawRoundedRectangle(Fill, null, new Rect(Math.Min(from, to), y, Math.Abs(to - from), thick), thick / 2, thick / 2);
        if (twoSided)
        {
            dc.DrawRoundedRectangle(Fill, null, new Rect(X(0) - 1.5, (ActualHeight / 2) - 7, 3, 14), 1.5, 1.5);
        }
    }

    private static DependencyProperty Register<T>(string name, T initial) =>
        DependencyProperty.Register(name, typeof(T), typeof(FaderTrack), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
