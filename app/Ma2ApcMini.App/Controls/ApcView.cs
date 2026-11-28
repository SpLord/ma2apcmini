using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.App.Controls;

/// <summary>
/// Drawn replica of the APC mini (mk1 or mk2). Shows exactly what the real
/// device shows and sends presses and fader moves like the real device does.
/// </summary>
public sealed class ApcView : Control
{
    public static readonly StyledProperty<DeviceState?> StateProperty =
        AvaloniaProperty.Register<ApcView, DeviceState?>(nameof(State));
    public static readonly StyledProperty<IReadOnlyDictionary<int, string>?> LabelsProperty =
        AvaloniaProperty.Register<ApcView, IReadOnlyDictionary<int, string>?>(nameof(Labels));
    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<ApcView, bool>(nameof(ShowLabels), true);
    public static readonly StyledProperty<string> BadgeProperty =
        AvaloniaProperty.Register<ApcView, string>(nameof(Badge), "");

    private const double Pad = 56, Gap = 10, Edge = 28, Header = 58;
    private const double GridSize = 8 * Pad + 7 * Gap;
    private const double SceneGap = 18, SceneSize = 34;
    private const double TrackGap = 16, TrackHeight = 22;
    private const double FaderGap = 26, FaderTravel = 180;
    private const double DesignWidth = Edge * 2 + GridSize + SceneGap + SceneSize;
    private const double DesignHeight = Header + GridSize + TrackGap + TrackHeight + FaderGap + FaderTravel + 34;
    private const double SceneX = Edge + GridSize + SceneGap;
    private const double TrackY = Header + GridSize + TrackGap;
    private const double FaderTop = TrackY + TrackHeight + FaderGap;

    private static readonly Color PadOff = Color.Parse("#25262B");
    private static readonly IBrush Body = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#1D1E22"), 0), new GradientStop(Color.Parse("#141518"), 1) },
    };
    private static readonly IPen BodyPen = new Pen(new SolidColorBrush(Color.Parse("#2E3036")), 1.5);
    private static readonly IPen PadPen = new Pen(new SolidColorBrush(Color.Parse("#34363D")), 1);
    private static readonly IPen PressedPen = new Pen(Brushes.White, 2.5);
    private static readonly IPen HoverPen = new Pen(new SolidColorBrush(Color.Parse("#8A8F99")), 1.5);
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface Regular = new(FontFamily.Default);

    private readonly HashSet<int> _pressed = new();
    private readonly DispatcherTimer _animation;
    private int? _hoverNote;
    private int? _dragFader;
    private Matrix _toDesign = Matrix.Identity;

    public ApcView()
    {
        ClipToBounds = true;
        Focusable = true;
        _animation = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, (_, _) => InvalidateVisual());
    }

    /// <summary>Press, release or fader move made with the mouse.</summary>
    public event Action<InputEvent>? Input;

    public DeviceState? State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }
    public IReadOnlyDictionary<int, string>? Labels { get => GetValue(LabelsProperty); set => SetValue(LabelsProperty, value); }
    public bool ShowLabels { get => GetValue(ShowLabelsProperty); set => SetValue(ShowLabelsProperty, value); }
    /// <summary>Small text top right, e.g. "USB" or "VORSCHAU".</summary>
    public string Badge { get => GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }

    static ApcView()
    {
        AffectsRender<ApcView>(StateProperty, LabelsProperty, ShowLabelsProperty, BadgeProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) UpdateAnimation();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var scale = Math.Min(availableSize.Width / DesignWidth, availableSize.Height / DesignHeight);
        if (double.IsInfinity(scale) || double.IsNaN(scale)) scale = 1;
        return new Size(DesignWidth * scale, DesignHeight * scale);
    }

    public override void Render(DrawingContext context)
    {
        var scale = Math.Min(Bounds.Width / DesignWidth, Bounds.Height / DesignHeight);
        if (scale <= 0) return;
        var offset = new Vector((Bounds.Width - DesignWidth * scale) / 2, (Bounds.Height - DesignHeight * scale) / 2);
        var toScreen = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset);
        _toDesign = toScreen.Invert();

        using (context.PushTransform(toScreen))
        {
            context.DrawRectangle(Body, BodyPen, new RoundedRect(new Rect(0, 0, DesignWidth, DesignHeight), 22),
                new BoxShadows(new BoxShadow { OffsetY = 10, Blur = 40, Color = Color.FromArgb(120, 0, 0, 0) }));
            DrawHeader(context);
            var profile = Profile;
            for (var row = 0; row < 8; row++)
            {
                for (var col = 0; col < 8; col++) DrawPad(context, profile, (7 - row) * 8 + col, PadRect(row, col));
                DrawRoundButton(context, profile, profile.SceneBase + row, SceneRect(row), profile.Model == DeviceModel.Mk1);
            }
            for (var col = 0; col < 8; col++) DrawRoundButton(context, profile, profile.TrackBase + col, TrackRect(col), false);
            DrawRoundButton(context, profile, profile.ShiftNote, ShiftRect(), false, "SHIFT");
            for (var f = 0; f < 9; f++) DrawFader(context, f);
        }
    }

    private DeviceProfile Profile => DeviceProfile.For(State?.Model ?? DeviceModel.Mk2);

    private static Rect PadRect(int row, int col) => new(Edge + col * (Pad + Gap), Header + row * (Pad + Gap), Pad, Pad);
    private static Rect SceneRect(int row) => new(SceneX, Header + row * (Pad + Gap) + (Pad - SceneSize) / 2, SceneSize, SceneSize);
    private static Rect TrackRect(int col) => new(Edge + col * (Pad + Gap) + 6, TrackY, Pad - 12, TrackHeight);
    private static Rect ShiftRect() => new(SceneX - 4, TrackY, SceneSize + 8, TrackHeight);
    private static double FaderX(int f) => f < 8 ? Edge + f * (Pad + Gap) + Pad / 2 : SceneX + SceneSize / 2;

    private void DrawHeader(DrawingContext context)
    {
        var akai = Text("AKAI", 20, Bold, Brushes.White);
        context.DrawText(akai, new Point(Edge, 18));
        var name = Text(Profile.DisplayName, 15, Regular, new SolidColorBrush(Color.Parse("#B8BCC6")));
        context.DrawText(name, new Point(Edge + akai.Width + 10, 22));
        if (!string.IsNullOrEmpty(Badge))
        {
            var badge = Text(Badge, 11, Bold, new SolidColorBrush(Color.Parse("#0B0B0D")));
            var r = new Rect(DesignWidth - Edge - badge.Width - 16, 20, badge.Width + 16, 20);
            var color = Badge == "USB" ? "#22C55E" : "#F59E0B";
            context.DrawRectangle(new SolidColorBrush(Color.Parse(color)), null, new RoundedRect(r, 10));
            context.DrawText(badge, new Point(r.X + 8, r.Y + (20 - badge.Height) / 2));
        }
    }

    private void DrawPad(DrawingContext context, DeviceProfile profile, int note, Rect rect)
    {
        var look = LedDisplay.Look(profile, note, State?.Led(note) ?? LedCommand.Off);
        var level = Level(look);
        var radius = profile.Model == DeviceModel.Mk1 ? 4 : 7;
        var led = Color.Parse(look.Color);
        var fill = level > 0 ? Mix(PadOff, Boost(led), 0.25 + 0.75 * level) : PadOff;
        var shadows = level > 0.05
            ? new BoxShadows(new BoxShadow { Blur = 18, Spread = 1, Color = Color.FromArgb((byte)(150 * level), led.R, led.G, led.B) })
            : default;
        var pen = _pressed.Contains(note) ? PressedPen : _hoverNote == note ? HoverPen : PadPen;
        context.DrawRectangle(new SolidColorBrush(fill), pen, new RoundedRect(rect, radius), shadows);

        if (ShowLabels && Labels is { } labels && labels.TryGetValue(note, out var label))
        {
            var dark = level > 0 && Luminance(fill) > 0.55;
            var brush = new SolidColorBrush(dark ? Color.FromArgb(200, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255));
            var text = Text(label, 12, Regular, brush);
            context.DrawText(text, new Point(rect.X + 6, rect.Bottom - text.Height - 4));
        }
    }

    private void DrawRoundButton(DrawingContext context, DeviceProfile profile, int note, Rect rect, bool round, string? caption = null)
    {
        var look = LedDisplay.Look(profile, note, State?.Led(note) ?? LedCommand.Off);
        var level = Level(look);
        var led = Color.Parse(look.Color);
        var fill = level > 0 ? Mix(Color.Parse("#2C2E34"), Boost(led), 0.3 + 0.7 * level) : Color.Parse("#2C2E34");
        var pen = _pressed.Contains(note) ? PressedPen : _hoverNote == note ? HoverPen : PadPen;
        var shadows = level > 0.05
            ? new BoxShadows(new BoxShadow { Blur = 12, Color = Color.FromArgb((byte)(140 * level), led.R, led.G, led.B) })
            : default;
        var radius = round ? rect.Height / 2 : 5;
        context.DrawRectangle(new SolidColorBrush(fill), pen, new RoundedRect(rect, radius), shadows);
        if (caption is not null)
        {
            var text = Text(caption, 9, Bold, new SolidColorBrush(Color.Parse("#9AA0AA")));
            context.DrawText(text, new Point(rect.X + (rect.Width - text.Width) / 2, rect.Y + (rect.Height - text.Height) / 2));
        }
    }

    private void DrawFader(DrawingContext context, int f)
    {
        var x = FaderX(f);
        var slot = new Rect(x - 4, FaderTop, 8, FaderTravel);
        context.DrawRectangle(new SolidColorBrush(Color.Parse("#0B0C0E")), PadPen, new RoundedRect(slot, 4));
        var value = State?.FaderPositions is { Count: > 8 } p ? p[f] : 0;
        var y = FaderTop + FaderTravel * (1 - value / 127.0);
        var knobWidth = f < 8 ? 44 : 34;
        var knob = new Rect(x - knobWidth / 2, y - 12, knobWidth, 24);
        var active = _dragFader == f;
        context.DrawRectangle(new SolidColorBrush(Color.Parse(active ? "#E6E8EC" : "#C9CCD3")),
            new Pen(new SolidColorBrush(Color.Parse("#5A5E66")), 1), new RoundedRect(knob, 4),
            new BoxShadows(new BoxShadow { OffsetY = 3, Blur = 8, Color = Color.FromArgb(140, 0, 0, 0) }));
        context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#20232A")), 2), new Point(knob.X + 6, y), new Point(knob.Right - 6, y));
    }

    private static double Level(LedLook look)
    {
        if (!look.IsLit) return 0;
        var t = Environment.TickCount64 / 1000.0;
        return look.Effect switch
        {
            LedEffect.Pulse => look.Brightness * (0.3 + 0.7 * (0.5 + 0.5 * Math.Sin(t * Math.PI * 2))),
            LedEffect.Blink => (t % 0.8) < 0.4 ? look.Brightness : 0,
            _ => look.Brightness,
        };
    }

    // LEDs look brighter than their RGB value on screen; lift dark colors a little
    private static Color Boost(Color c)
    {
        var max = Math.Max(c.R, Math.Max(c.G, c.B));
        if (max == 0 || max >= 200) return c;
        var f = Math.Min(200.0 / max, 2.2);
        return Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));
    }

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    private static double Luminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

    private static FormattedText Text(string text, double size, Typeface face, IBrush brush) =>
        new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);

    private void UpdateAnimation()
    {
        var animated = false;
        if (State is { } s)
        {
            var profile = DeviceProfile.For(s.Model);
            animated = s.Leds.Any(kv => LedDisplay.Look(profile, kv.Key, kv.Value).Effect != LedEffect.Solid);
        }
        if (animated && !_animation.IsEnabled) _animation.Start();
        else if (!animated && _animation.IsEnabled) _animation.Stop();
    }

    // ---- input ----

    private int? HitNote(Point p)
    {
        var profile = Profile;
        for (var row = 0; row < 8; row++)
        {
            for (var col = 0; col < 8; col++)
            {
                if (PadRect(row, col).Contains(p)) return (7 - row) * 8 + col;
            }
            if (SceneRect(row).Inflate(4).Contains(p)) return profile.SceneBase + row;
        }
        for (var col = 0; col < 8; col++)
        {
            if (TrackRect(col).Inflate(4).Contains(p)) return profile.TrackBase + col;
        }
        return ShiftRect().Inflate(4).Contains(p) ? profile.ShiftNote : null;
    }

    private static int? HitFader(Point p)
    {
        if (p.Y < FaderTop - 16 || p.Y > FaderTop + FaderTravel + 16) return null;
        for (var f = 0; f < 9; f++)
        {
            if (Math.Abs(p.X - FaderX(f)) <= 26) return f;
        }
        return null;
    }

    private static int FaderValue(Point p) => (int)Math.Round(Math.Clamp(1 - (p.Y - FaderTop) / FaderTravel, 0, 1) * 127);

    private Point ToDesign(PointerEventArgs e) => e.GetPosition(this).Transform(_toDesign);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = ToDesign(e);
        if (HitFader(p) is { } f)
        {
            _dragFader = f;
            e.Pointer.Capture(this);
            Input?.Invoke(InputEvent.Fader(DeviceProfile.FaderCcBase + f, FaderValue(p)));
        }
        else if (HitNote(p) is { } note)
        {
            _pressed.Add(note);
            e.Pointer.Capture(this);
            Input?.Invoke(InputEvent.Press(note));
        }
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = ToDesign(e);
        if (_dragFader is { } f)
        {
            Input?.Invoke(InputEvent.Fader(DeviceProfile.FaderCcBase + f, FaderValue(p)));
            return;
        }
        var hover = HitNote(p);
        if (hover != _hoverNote)
        {
            _hoverNote = hover;
            Cursor = hover is not null || HitFader(p) is not null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        ReleaseAll();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        ReleaseAll();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverNote = null;
        InvalidateVisual();
    }

    private void ReleaseAll()
    {
        foreach (var note in _pressed) Input?.Invoke(InputEvent.Release(note));
        _pressed.Clear();
        _dragFader = null;
        InvalidateVisual();
    }
}
