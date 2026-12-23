using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VoiceStudio.App.Services;

namespace VoiceStudio.App.Views;

/// <summary>
/// Gương mặt của giọng đang chọn. Miệng mở theo tiếng, mắt nhắm khi mic tắt.
/// Trên sân khấu, mặt cũng là chỗ chỉnh: kéo lên xuống đổi cao thấp, kéo ngang đổi ấm hay sáng.
/// </summary>
public sealed class VoiceFace : FrameworkElement
{
    private const double PitchRange = 12.0;
    private const double TimbreRange = 6.0;

    public static readonly DependencyProperty LookProperty = Register<VoiceLook?>(nameof(Look), null, (f, _) => f.Pop());
    public static readonly DependencyProperty PitchProperty = RegisterTwoWay(nameof(Pitch));
    public static readonly DependencyProperty TimbreProperty = RegisterTwoWay(nameof(Timbre));
    public static readonly DependencyProperty HomePitchProperty = Register(nameof(HomePitch), 0.0);
    public static readonly DependencyProperty HomeTimbreProperty = Register(nameof(HomeTimbre), 0.0);
    public static readonly DependencyProperty EchoProperty = Register(nameof(Echo), 0.0, (f, _) => f.Wake());
    public static readonly DependencyProperty LevelProperty = Register(nameof(Level), 0.0, (f, _) => f.Wake());
    public static readonly DependencyProperty IsAwakeProperty = Register(nameof(IsAwake), true, (f, _) => f.Wake());
    public static readonly DependencyProperty IsMutedProperty = Register(nameof(IsMuted), false, (f, _) => f.Wake());
    public static readonly DependencyProperty IsStillProperty = Register(nameof(IsStill), false, (f, _) => f.Wake());
    public static readonly DependencyProperty CanDragProperty = Register(nameof(CanDrag), false, (f, _) =>
    {
        f.Focusable = f.CanDrag;
        f.Cursor = f.CanDrag ? Cursors.SizeAll : null;
    });

    private readonly DispatcherTimer _blinkTimer = new(DispatcherPriority.Background);
    private readonly Random _random = new();
    private bool _rendering;
    private TimeSpan _lastFrame;
    private double _pitch;
    private double _timbre;
    private double _mouth;
    private double _eye = 1;
    private double _pop = 1;
    private double _popSpeed;
    private double _blink;
    private Vector _gaze;
    private Vector _gazeTarget;
    private Point? _dragFrom;
    private double _dragPitch;
    private double _dragTimbre;

    public VoiceFace()
    {
        _blinkTimer.Interval = TimeSpan.FromSeconds(3);
        _blinkTimer.Tick += (_, _) =>
        {
            _blinkTimer.Interval = TimeSpan.FromSeconds(2.4 + (_random.NextDouble() * 3.6));
            if (IsAwake && !IsStill)
            {
                _blink = 1;
                Wake();
            }
        };
        IsVisibleChanged += (_, _) => SyncLife();
        Loaded += (_, _) => { Snap(); SyncLife(); };
        Unloaded += (_, _) => { _blinkTimer.Stop(); StopRendering(); };
        FocusVisualStyle = null;
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
    }

    public VoiceLook? Look { get => (VoiceLook?)GetValue(LookProperty); set => SetValue(LookProperty, value); }
    public double Pitch { get => (double)GetValue(PitchProperty); set => SetValue(PitchProperty, value); }
    public double Timbre { get => (double)GetValue(TimbreProperty); set => SetValue(TimbreProperty, value); }
    public double HomePitch { get => (double)GetValue(HomePitchProperty); set => SetValue(HomePitchProperty, value); }
    public double HomeTimbre { get => (double)GetValue(HomeTimbreProperty); set => SetValue(HomeTimbreProperty, value); }
    public double Echo { get => (double)GetValue(EchoProperty); set => SetValue(EchoProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool IsAwake { get => (bool)GetValue(IsAwakeProperty); set => SetValue(IsAwakeProperty, value); }
    public bool IsMuted { get => (bool)GetValue(IsMutedProperty); set => SetValue(IsMutedProperty, value); }

    /// <summary>Không chuyển động gì, dùng cho ô chọn giọng và khi người dùng bật giảm chuyển động.</summary>
    public bool IsStill { get => (bool)GetValue(IsStillProperty); set => SetValue(IsStillProperty, value); }
    public bool CanDrag { get => (bool)GetValue(CanDragProperty); set => SetValue(CanDragProperty, value); }

    /// <summary>Cho mắt liếc về phía con trỏ. Tọa độ tính theo chính gương mặt.</summary>
    public void LookAt(Point point)
    {
        if (IsStill || ActualWidth <= 0)
        {
            return;
        }
        var v = new Vector((point.X - (ActualWidth / 2)) / ActualWidth, (point.Y - (ActualHeight / 2)) / ActualHeight);
        if (v.Length > 1)
        {
            v.Normalize();
        }
        _gazeTarget = v;
        Wake();
    }

    private double Unit => CanDrag
        ? Math.Min(ActualWidth / 2.7, ActualHeight / 2.95)
        : Math.Min(ActualWidth / 2.5, ActualHeight / 2.5);

    private double TravelY => CanDrag ? Math.Max(0, (ActualHeight / 2) - (Unit * 1.18)) : 0;
    private double TravelX => CanDrag ? Math.Max(0, Math.Min(ActualWidth * 0.2, (ActualWidth / 2) - (Unit * 1.05))) : 0;

    private void Pop()
    {
        if (!IsLoaded || IsStill || !CanDrag)
        {
            InvalidateVisual();
            return;
        }
        _pop = 0.84;
        _popSpeed = 0;
        Wake();
    }

    private void Snap()
    {
        _pitch = Pitch;
        _timbre = Timbre;
        _mouth = IsMuted ? 0 : Math.Clamp(Level, 0, 1);
        _eye = IsAwake ? 1 : 0;
        _pop = 1;
        _blink = 0;
        InvalidateVisual();
    }

    private void Wake()
    {
        if (!IsLoaded || !IsVisible || IsStill)
        {
            Snap();
            return;
        }
        if (_rendering)
        {
            return;
        }
        _rendering = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void SyncLife()
    {
        if (IsVisible && CanDrag)
        {
            _blinkTimer.Start();
        }
        else
        {
            _blinkTimer.Stop();
            StopRendering();
        }
    }

    private void StopRendering()
    {
        if (_rendering)
        {
            _rendering = false;
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame)
        {
            return;
        }
        var dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;

        var follow = _dragFrom is not null ? 1.0 : 1 - Math.Exp(-dt * 14);
        _pitch += (Pitch - _pitch) * follow;
        _timbre += (Timbre - _timbre) * follow;
        var level = IsMuted ? 0 : Math.Clamp(Level, 0, 1);
        _mouth += (level - _mouth) * (1 - Math.Exp(-dt * (level > _mouth ? 34 : 16)));
        _eye += ((IsAwake ? 1 : 0) - _eye) * (1 - Math.Exp(-dt * 16));
        _blink = Math.Max(0, _blink - (dt * 6.5));
        _gaze += (_gazeTarget - _gaze) * (1 - Math.Exp(-dt * 9));
        _popSpeed += (((1 - _pop) * 420) - (_popSpeed * 22)) * dt;
        _pop += _popSpeed * dt;

        InvalidateVisual();

        if (Math.Abs(Pitch - _pitch) + Math.Abs(Timbre - _timbre) < 0.01 && Math.Abs(level - _mouth) < 0.004 &&
            Math.Abs((IsAwake ? 1 : 0) - _eye) < 0.004 && _blink <= 0 && (_gazeTarget - _gaze).Length < 0.004 &&
            Math.Abs(1 - _pop) < 0.001 && Math.Abs(_popSpeed) < 0.01 && _dragFrom is null)
        {
            StopRendering();
        }
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
        CanDrag ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 80 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 80 : availableSize.Height);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!CanDrag)
        {
            return;
        }
        Focus();
        if (e.ClickCount == 2)
        {
            GoHome();
        }
        else if (CaptureMouse())
        {
            _dragFrom = e.GetPosition(this);
            _dragPitch = Pitch;
            _dragTimbre = Timbre;
            Wake();
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragFrom is not { } from)
        {
            return;
        }
        var p = e.GetPosition(this);
        // Mặt đi theo tay gần như một đối một, nhích từng nửa nấc cho dễ dừng đúng chỗ.
        SetPoint(
            _dragPitch - ((p.Y - from.Y) / Math.Max(60, TravelY * 1.6) * PitchRange),
            _dragTimbre + ((p.X - from.X) / Math.Max(60, TravelX * 1.6) * TimbreRange));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _dragFrom = null;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!CanDrag)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Up: SetPoint(Pitch + 0.5, Timbre); break;
            case Key.Down: SetPoint(Pitch - 0.5, Timbre); break;
            case Key.Right: SetPoint(Pitch, Timbre + 0.5); break;
            case Key.Left: SetPoint(Pitch, Timbre - 0.5); break;
            case Key.Home: GoHome(); break;
            default: return;
        }
        e.Handled = true;
    }

    private void GoHome() => SetPoint(HomePitch, HomeTimbre);

    private void SetPoint(double pitch, double timbre)
    {
        SetCurrentValue(PitchProperty, Math.Clamp(Math.Round(pitch * 2) / 2, -PitchRange, PitchRange));
        SetCurrentValue(TimbreProperty, Math.Clamp(Math.Round(timbre * 2) / 2, -TimbreRange, TimbreRange));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FacePeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        var u = Unit;
        if (u <= 4 || Look is not { } look)
        {
            return;
        }

        var brush = new Paint(look);
        var center = new Point(
            (ActualWidth / 2) + (_timbre / TimbreRange * TravelX),
            (ActualHeight / 2) - (_pitch / PitchRange * TravelY) + (CanDrag ? 0 : u * 0.06));

        if (CanDrag && (_dragFrom is not null || IsKeyboardFocused))
        {
            DrawGuides(dc, look);
        }

        var wide = 1 - (_pitch * 0.017);
        var tall = 1 - (_pitch * 0.011);
        var speak = _mouth * 0.035;
        dc.PushTransform(new TranslateTransform(center.X, center.Y));
        dc.PushTransform(new ScaleTransform(u * wide * _pop * (1 - (speak * 0.4)), u * tall * (2 - _pop) * (1 + speak)));
        Draw(dc, look, brush);
        dc.Pop();
        dc.Pop();
    }

    private void DrawGuides(DrawingContext dc, VoiceLook look)
    {
        var pen = new Pen(new SolidColorBrush(look.Ink) { Opacity = 0.34 }, 1.5) { DashStyle = new DashStyle([2, 4], 0), DashCap = PenLineCap.Round };
        var x = ActualWidth / 2;
        var y = ActualHeight / 2;
        dc.DrawLine(pen, new Point(x, 2), new Point(x, ActualHeight - 2));
        dc.DrawLine(pen, new Point(4, y), new Point(ActualWidth - 4, y));
    }

    private void Draw(DrawingContext dc, VoiceLook look, Paint p)
    {
        var head = HeadShape(look.Kind);

        // Tiếng vang: bóng của mặt nhân ra phía sau, vang nhiều thì bóng rõ hơn.
        if (Echo > 0.05)
        {
            for (var i = 3; i >= 1; i--)
            {
                var spread = 1 + (i * (0.13 + (_mouth * 0.05)));
                dc.PushOpacity(Math.Clamp(Echo * 1.5 / (i + 0.4), 0, 0.6));
                dc.PushTransform(new ScaleTransform(spread, spread));
                dc.DrawGeometry(null, new Pen(p.Skin, 0.035), head);
                dc.Pop();
                dc.Pop();
            }
        }

        DrawBehind(dc, look, p);
        dc.DrawGeometry(p.Skin, null, head);
        dc.PushClip(head);
        DrawOnSkin(dc, look, p);
        dc.Pop();
        DrawEyes(dc, look, p);
        DrawMouth(dc, look, p);
        DrawFront(dc, look, p);
    }

    private static Geometry HeadShape(FaceKind kind) => kind switch
    {
        FaceKind.Deep => Blob(0.86, 1.0, 0.78),
        FaceKind.Bright => new EllipseGeometry(default, 0.88, 0.92),
        FaceKind.Robot => new RectangleGeometry(new Rect(-0.92, -0.78, 1.84, 1.62), 0.24, 0.24),
        FaceKind.Radio => Blob(0.84, 0.96, 0.7),
        FaceKind.Singer => Blob(0.82, 0.98, 0.62),
        FaceKind.Squirrel => Blob(0.96, 0.86, 0.72),
        FaceKind.Giant => Blob(1.12, 1.0, 0.95),
        FaceKind.Cave => Blob(0.9, 0.86, 0.6),
        _ => Blob(0.86, 0.96, 0.66)
    };

    /// <summary>Đầu tròn trên, cằm vuông dần theo <paramref name="jaw"/>.</summary>
    private static Geometry Blob(double w, double h, double jaw)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, -h), true, true);
            c.BezierTo(new Point(w * 0.62, -h), new Point(w, -h * 0.58), new Point(w, -h * 0.02), true, true);
            c.BezierTo(new Point(w, h * jaw), new Point(w * jaw, h), new Point(0, h), true, true);
            c.BezierTo(new Point(-w * jaw, h), new Point(-w, h * jaw), new Point(-w, -h * 0.02), true, true);
            c.BezierTo(new Point(-w, -h * 0.58), new Point(-w * 0.62, -h), new Point(0, -h), true, true);
        }
        g.Freeze();
        return g;
    }

    private void DrawBehind(DrawingContext dc, VoiceLook look, Paint p)
    {
        switch (look.Kind)
        {
            case FaceKind.Person:
            case FaceKind.Deep:
                Dot(dc, p.Skin, -0.86, 0.06, 0.17, 0.2);
                Dot(dc, p.Skin, 0.86, 0.06, 0.17, 0.2);
                if (look.Variant == 2)
                {
                    foreach (var (x, y, r) in new[] { (-0.72, -0.62, 0.36), (-0.3, -0.92, 0.38), (0.22, -0.95, 0.4), (0.7, -0.64, 0.36), (-0.92, -0.22, 0.27), (0.92, -0.22, 0.27) })
                    {
                        Dot(dc, p.Feature, x, y, r, r);
                    }
                }
                break;
            case FaceKind.Bright:
                Dot(dc, p.Feature, -0.72, -0.78, 0.36, 0.36);
                Dot(dc, p.Feature, 0.72, -0.78, 0.36, 0.36);
                break;
            case FaceKind.Robot:
                dc.DrawLine(new Pen(p.Skin, 0.08), new Point(0, -0.78), new Point(0, -1.08));
                Dot(dc, p.Accent, 0, -1.12, 0.12 + (_mouth * 0.06), 0.12 + (_mouth * 0.06));
                dc.DrawRoundedRectangle(p.Skin, null, new Rect(-1.08, -0.2, 0.3, 0.46), 0.09, 0.09);
                dc.DrawRoundedRectangle(p.Skin, null, new Rect(0.78, -0.2, 0.3, 0.46), 0.09, 0.09);
                break;
            case FaceKind.Radio:
                dc.DrawGeometry(null, Round(p.Feature, 0.13), Curve(-0.9, -0.05, -0.98, -1.2, 0.98, -1.2, 0.9, -0.05));
                break;
            case FaceKind.Singer:
                Dot(dc, p.Skin, -0.82, 0.08, 0.15, 0.19);
                Dot(dc, p.Skin, 0.82, 0.08, 0.15, 0.19);
                break;
            case FaceKind.Squirrel:
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    dc.DrawGeometry(p.Skin, Round(p.Skin, 0.1), Shape(s * 0.36, -0.72, s * 0.78, -1.16, s * 0.86, -0.46));
                    dc.DrawGeometry(p.Feature, Round(p.Feature, 0.05), Shape(s * 0.54, -0.78, s * 0.74, -0.98, s * 0.77, -0.6));
                }
                break;
            case FaceKind.Giant:
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    dc.DrawGeometry(p.Accent, Round(p.Accent, 0.06), Shape(s * 0.42, -0.82, s * 0.68, -1.14, s * 0.76, -0.66));
                    Dot(dc, p.Skin, s * 1.1, 0.0, 0.17, 0.22);
                }
                break;
            case FaceKind.Cave:
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    dc.DrawGeometry(p.Skin, Round(p.Skin, 0.08), Shape(s * 0.16, -0.7, s * 0.74, -1.2, s * 0.88, -0.2));
                    dc.DrawGeometry(p.Feature, Round(p.Feature, 0.04), Shape(s * 0.42, -0.76, s * 0.7, -1.02, s * 0.76, -0.46));
                }
                break;
        }
    }

    private static void DrawOnSkin(DrawingContext dc, VoiceLook look, Paint p)
    {
        switch (look.Kind)
        {
            case FaceKind.Person:
                switch (look.Variant)
                {
                    case 1: // mũ lưỡi trai
                        dc.DrawRectangle(p.Accent, null, new Rect(-1.2, -1.1, 2.4, 0.62));
                        break;
                    case 2: // tóc xoăn
                        foreach (var x in new[] { -0.6, -0.2, 0.2, 0.6 })
                        {
                            Dot(dc, p.Feature, x, -0.86, 0.32, 0.34);
                        }
                        break;
                    case 3: // rẽ ngôi giữa
                        Dot(dc, p.Feature, -0.72, -0.84, 0.72, 0.56);
                        Dot(dc, p.Feature, 0.72, -0.84, 0.72, 0.56);
                        break;
                    case 4: // cắt ngắn
                        dc.DrawRectangle(p.Feature, null, new Rect(-1.2, -1.1, 2.4, 0.5));
                        break;
                    default: // mái lệch
                        Dot(dc, p.Feature, -0.42, -0.98, 0.98, 0.56);
                        Dot(dc, p.Feature, 0.78, -0.82, 0.42, 0.42);
                        break;
                }
                break;
            case FaceKind.Deep:
                Dot(dc, p.Feature, 0, -1.12, 1.1, 0.56);
                dc.DrawRectangle(p.Feature, null, new Rect(-0.9, -0.76, 0.16, 0.62));
                dc.DrawRectangle(p.Feature, null, new Rect(0.74, -0.76, 0.16, 0.62));
                break;
            case FaceKind.Bright:
                Dot(dc, p.Feature, -0.5, -0.92, 0.62, 0.46);
                Dot(dc, p.Feature, 0.5, -0.92, 0.62, 0.46);
                Dot(dc, p.Accent, -0.56, 0.24, 0.17, 0.12);
                Dot(dc, p.Accent, 0.56, 0.24, 0.17, 0.12);
                break;
            case FaceKind.Radio:
                dc.DrawRectangle(p.Feature, null, new Rect(-1.2, -1.1, 2.4, 0.46));
                break;
            case FaceKind.Squirrel:
                Dot(dc, p.Accent, -0.34, 0.5, 0.52, 0.5);
                Dot(dc, p.Accent, 0.34, 0.5, 0.52, 0.5);
                break;
            case FaceKind.Giant:
                Dot(dc, p.Feature, -0.8, 0.5, 0.05, 0.05);
                Dot(dc, p.Feature, -0.68, 0.62, 0.04, 0.04);
                Dot(dc, p.Feature, 0.8, -0.5, 0.06, 0.06);
                break;
        }
    }

    private void DrawEyes(DrawingContext dc, VoiceLook look, Paint p)
    {
        var (x, y, rx, ry) = look.Kind switch
        {
            FaceKind.Robot => (0.42, -0.18, 0.19, 0.19),
            FaceKind.Squirrel => (0.44, -0.12, 0.13, 0.17),
            FaceKind.Giant => (0.26, -0.14, 0.09, 0.11),
            FaceKind.Cave => (0.36, -0.1, 0.2, 0.17),
            FaceKind.Bright => (0.36, -0.06, 0.1, 0.15),
            FaceKind.Deep => (0.34, -0.12, 0.09, 0.1),
            _ => (0.34, -0.08, 0.09, 0.13)
        };

        if (look.Kind == FaceKind.Radio)
        {
            // Kính phi công, hai mắt hắt sáng khi mic bật.
            dc.DrawLine(Round(p.Feature, 0.07), new Point(-0.8, -0.18), new Point(0.8, -0.18));
            foreach (var s in new[] { -1.0, 1.0 })
            {
                dc.DrawGeometry(p.Feature, Round(p.Feature, 0.08), Curve(s * 0.1, -0.2, s * 0.12, 0.3, s * 0.68, 0.3, s * 0.66, -0.2, true));
                if (_eye > 0.5)
                {
                    dc.DrawLine(Round(p.Accent, 0.06), new Point((s * 0.38) - 0.1 + (_gaze.X * 0.1), 0.0), new Point((s * 0.38) + 0.03 + (_gaze.X * 0.1), -0.13));
                }
            }
            return;
        }

        if (look.Kind == FaceKind.Singer)
        {
            dc.DrawLine(Round(p.Accent, 0.06), new Point(-0.8, -0.1), new Point(0.8, -0.1));
            foreach (var s in new[] { -1.0, 1.0 })
            {
                dc.DrawGeometry(p.Accent, Round(p.Accent, 0.08), Star(s * 0.38, -0.08, 0.33));
            }
        }

        var open = Math.Clamp(_eye * (1 - Math.Sin(Math.Min(1, _blink) * Math.PI)), 0, 1);
        var gx = _gaze.X * 0.07;
        var gy = _gaze.Y * 0.05;
        foreach (var s in new[] { -1.0, 1.0 })
        {
            var cx = (s * x) + gx;
            var cy = y + gy;
            if (open < 0.18)
            {
                dc.DrawGeometry(null, Round(look.Kind == FaceKind.Cave ? p.Accent : p.Feature, 0.06), Curve(cx - (rx * 1.15), cy, cx - (rx * 0.5), cy + (ry * 0.62), cx + (rx * 0.5), cy + (ry * 0.62), cx + (rx * 1.15), cy));
                continue;
            }

            switch (look.Kind)
            {
                case FaceKind.Robot:
                    dc.DrawRoundedRectangle(p.Feature, null, new Rect(cx - rx, cy - (ry * open), rx * 2, ry * 2 * open), 0.05, 0.05);
                    dc.DrawRoundedRectangle(p.Accent, null, new Rect(cx - 0.06 + (gx * 0.6), cy - (0.06 * open), 0.12, 0.12 * open), 0.02, 0.02);
                    break;
                case FaceKind.Cave:
                    Dot(dc, p.Accent, cx - gx, cy - gy, rx, ry * open);
                    Dot(dc, p.Feature, cx + (gx * 0.5), cy, 0.055, 0.13 * open);
                    break;
                case FaceKind.Squirrel:
                    Dot(dc, p.Feature, cx, cy, rx, ry * open);
                    Dot(dc, p.Accent, cx + 0.04, cy - (0.06 * open), 0.04, 0.045 * open);
                    break;
                default:
                    Dot(dc, p.Feature, cx, cy, rx, ry * open);
                    break;
            }
        }

        switch (look.Kind)
        {
            case FaceKind.Bright:
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    dc.DrawLine(Round(p.Feature, 0.045), new Point((s * 0.45) + gx, y - 0.08), new Point((s * 0.56) + gx, y - 0.17));
                    dc.DrawLine(Round(p.Feature, 0.045), new Point((s * 0.46) + gx, y - 0.01), new Point((s * 0.6) + gx, y - 0.05));
                }
                break;
            case FaceKind.Deep:
                dc.DrawLine(Round(p.Feature, 0.12), new Point(-0.52, -0.32), new Point(-0.2, -0.29));
                dc.DrawLine(Round(p.Feature, 0.12), new Point(0.52, -0.32), new Point(0.2, -0.29));
                break;
            case FaceKind.Giant:
                dc.DrawGeometry(null, Round(p.Feature, 0.16), Curve(-0.52, -0.38, -0.2, -0.28, 0.2, -0.28, 0.52, -0.38));
                break;
        }
    }

    private void DrawMouth(DrawingContext dc, VoiceLook look, Paint p)
    {
        var y = look.Kind switch
        {
            FaceKind.Squirrel => 0.36,
            FaceKind.Giant => 0.4,
            FaceKind.Deep => 0.52,
            FaceKind.Cave => 0.36,
            FaceKind.Bright => 0.38,
            _ => 0.44
        };

        if (look.Kind == FaceKind.Robot)
        {
            dc.DrawRoundedRectangle(p.Feature, null, new Rect(-0.52, 0.28, 1.04, 0.36), 0.08, 0.08);
            for (var i = 0; i < 7; i++)
            {
                var wave = IsMuted ? 0.02 : 0.03 + (_mouth * 0.12 * (0.45 + (0.55 * Math.Abs(Math.Cos((i - 3) * 0.72)))));
                dc.DrawLine(Round(p.Accent, 0.06), new Point((i - 3) * 0.135, 0.46 - wave), new Point((i - 3) * 0.135, 0.46 + wave));
            }
            return;
        }

        if (look.Kind == FaceKind.Squirrel)
        {
            Dot(dc, p.Feature, 0, 0.12, 0.1, 0.07);
        }

        if (IsMuted)
        {
            // Miệng khâu chỉ: đang im lặng.
            var pen = Round(p.Feature, 0.055);
            dc.DrawLine(pen, new Point(-0.32, y), new Point(0.32, y));
            for (var i = -2; i <= 2; i++)
            {
                dc.DrawLine(pen, new Point(i * 0.13, y - 0.08), new Point(i * 0.13, y + 0.08));
            }
        }
        else if (_mouth < 0.05)
        {
            var (w, dip) = look.Kind switch
            {
                FaceKind.Giant => (0.42, -0.05),
                FaceKind.Radio => (0.24, 0.0),
                FaceKind.Deep => (0.22, 0.05),
                FaceKind.Squirrel => (0.18, 0.1),
                FaceKind.Cave => (0.3, 0.12),
                _ => (0.3, 0.15)
            };
            dc.DrawGeometry(null, Round(p.Feature, 0.065), Curve(-w, y, -w * 0.5, y + dip, w * 0.5, y + dip, w, y));
        }
        else
        {
            var w = (look.Kind == FaceKind.Giant ? 0.42 : 0.3) * (1 - (_mouth * 0.18));
            var h = 0.08 + (_mouth * 0.42);
            var hole = Curve(-w, y - 0.03, -w * 0.9, y + h, w * 0.9, y + h, w, y - 0.03, true);
            dc.DrawGeometry(p.Feature, Round(p.Feature, 0.06), hole);
            dc.PushClip(hole);
            Dot(dc, look.Kind is FaceKind.Squirrel or FaceKind.Giant or FaceKind.Cave or FaceKind.Radio or FaceKind.Singer ? p.Tongue : p.Accent, 0, y + h, w * 0.7, h * 0.42);
            dc.Pop();
        }

        switch (look.Kind)
        {
            case FaceKind.Squirrel:
                dc.DrawRoundedRectangle(p.White, new Pen(p.Feature, 0.02), new Rect(-0.12, y + 0.05, 0.12, 0.18), 0.03, 0.03);
                dc.DrawRoundedRectangle(p.White, new Pen(p.Feature, 0.02), new Rect(0, y + 0.05, 0.12, 0.18), 0.03, 0.03);
                break;
            case FaceKind.Giant:
                dc.DrawGeometry(p.Accent, Round(p.Accent, 0.03), Shape(-0.36, y + 0.03, -0.3, y - 0.2, -0.22, y + 0.03));
                dc.DrawGeometry(p.Accent, Round(p.Accent, 0.03), Shape(0.36, y + 0.03, 0.3, y - 0.2, 0.22, y + 0.03));
                break;
            case FaceKind.Cave:
                dc.DrawGeometry(p.White, null, Shape(-0.2, y + 0.04, -0.15, y + 0.2, -0.08, y + 0.06));
                dc.DrawGeometry(p.White, null, Shape(0.2, y + 0.04, 0.15, y + 0.2, 0.08, y + 0.06));
                break;
            case FaceKind.Deep:
                foreach (var s in new[] { -1.0, 1.0 })
                {
                    var m = new StreamGeometry();
                    using (var c = m.Open())
                    {
                        c.BeginFigure(new Point(0, 0.2), true, true);
                        c.BezierTo(new Point(s * 0.16, 0.12), new Point(s * 0.42, 0.18), new Point(s * 0.56, 0.4), true, true);
                        c.BezierTo(new Point(s * 0.4, 0.44), new Point(s * 0.12, 0.44), new Point(0, 0.34), true, true);
                    }
                    dc.DrawGeometry(p.Feature, Round(p.Feature, 0.05), m);
                }
                break;
        }
    }

    private void DrawFront(DrawingContext dc, VoiceLook look, Paint p)
    {
        switch (look.Kind)
        {
            case FaceKind.Person when look.Variant == 1:
                dc.DrawRoundedRectangle(p.Accent, null, new Rect(-0.3, -0.56, 1.36, 0.17), 0.085, 0.085);
                break;
            case FaceKind.Radio:
                dc.DrawRoundedRectangle(p.Feature, null, new Rect(-1.06, -0.26, 0.32, 0.6), 0.13, 0.13);
                dc.DrawRoundedRectangle(p.Feature, null, new Rect(0.74, -0.26, 0.32, 0.6), 0.13, 0.13);
                dc.DrawGeometry(null, Round(p.Feature, 0.07), Curve(-0.9, 0.3, -0.9, 0.72, -0.7, 0.72, -0.42, 0.66));
                dc.DrawRoundedRectangle(p.Accent, null, new Rect(-0.5, 0.57, 0.24, 0.17), 0.08, 0.08);
                break;
            case FaceKind.Singer:
            {
                // Mái vuốt ngược và chiếc mic cầm tay.
                var hair = new StreamGeometry();
                using (var c = hair.Open())
                {
                    c.BeginFigure(new Point(-0.8, -0.38), true, true);
                    c.BezierTo(new Point(-1.0, -1.05), new Point(-0.3, -1.4), new Point(0.3, -1.22), true, true);
                    c.BezierTo(new Point(0.86, -1.1), new Point(0.96, -0.7), new Point(0.8, -0.38), true, true);
                    c.BezierTo(new Point(0.62, -0.7), new Point(0.2, -0.52), new Point(-0.1, -0.58), true, true);
                    c.BezierTo(new Point(-0.42, -0.62), new Point(-0.66, -0.6), new Point(-0.8, -0.38), true, true);
                }
                dc.DrawGeometry(p.Feature, null, hair);
                dc.PushTransform(new TranslateTransform(0, _mouth * 0.05));
                dc.DrawLine(Round(p.Feature, 0.2), new Point(0.66, 0.98), new Point(0.98, 1.3));
                Dot(dc, p.Accent, 0.56, 0.86, 0.24, 0.24);
                dc.Pop();
                break;
            }
        }
    }

    private static void Dot(DrawingContext dc, Brush brush, double x, double y, double rx, double ry) =>
        dc.DrawEllipse(brush, null, new Point(x, y), rx, ry);

    private static Pen Round(Brush brush, double width) =>
        new(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static StreamGeometry Curve(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, bool closed = false)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x0, y0), closed, closed);
            c.BezierTo(new Point(x1, y1), new Point(x2, y2), new Point(x3, y3), true, true);
        }
        g.Freeze();
        return g;
    }

    private static StreamGeometry Shape(params double[] xy)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(xy[0], xy[1]), true, true);
            for (var i = 2; i < xy.Length; i += 2)
            {
                c.LineTo(new Point(xy[i], xy[i + 1]), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    private static StreamGeometry Star(double x, double y, double r)
    {
        var xy = new double[20];
        for (var i = 0; i < 10; i++)
        {
            var a = (-90 + (i * 36)) * Math.PI / 180;
            var d = i % 2 == 0 ? r : r * 0.52;
            xy[i * 2] = x + (Math.Cos(a) * d);
            xy[(i * 2) + 1] = y + (Math.Sin(a) * d);
        }
        return Shape(xy);
    }

    private static DependencyProperty Register<T>(string name, T initial, Action<VoiceFace, DependencyPropertyChangedEventArgs>? changed = null) =>
        DependencyProperty.Register(name, typeof(T), typeof(VoiceFace), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => changed?.Invoke((VoiceFace)d, e)));

    private static DependencyProperty RegisterTwoWay(string name) =>
        DependencyProperty.Register(name, typeof(double), typeof(VoiceFace), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((VoiceFace)d).Wake()));

    private sealed class Paint
    {
        public Paint(VoiceLook look)
        {
            Skin = Solid(look.Skin);
            Feature = Solid(look.Feature);
            Accent = Solid(look.Accent);
            Tongue = Solid(VoiceLook.Rgb(0xE4573D));
        }

        public Brush Skin { get; }
        public Brush Feature { get; }
        public Brush Accent { get; }
        public Brush Tongue { get; }
        public Brush White { get; } = Brushes.White;

        private static SolidColorBrush Solid(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }
    }

    private sealed class FacePeer(VoiceFace owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(VoiceFace);
        protected override AutomationControlType GetAutomationControlTypeCore() => owner.CanDrag ? AutomationControlType.Slider : AutomationControlType.Image;
        protected override bool IsContentElementCore() => owner.CanDrag;
        protected override bool IsControlElementCore() => owner.CanDrag;
        protected override string GetNameCore() => AutomationProperties.GetName(owner);
    }
}
