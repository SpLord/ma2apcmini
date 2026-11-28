using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.App.ViewModels;

public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Choices shown in the settings, with German labels.</summary>
public static class Options
{
    public static IReadOnlyList<Option<LayoutPreset>> Layouts { get; } =
        Layout.All.Select(l => new Option<LayoutPreset>(l.Preset, l.Title)).ToList();

    public static IReadOnlyList<Option<PageSelectMode>> PageSelect { get; } =
    [
        new(PageSelectMode.Off, "Aus"),
        new(PageSelectMode.ButtonPage, "Nur Button-Seite"),
        new(PageSelectMode.ButtonAndFaderPage, "Button- und Fader-Seite"),
    ];

    public static IReadOnlyList<Option<ColorMode>> ColorModes { get; } =
    [
        new(ColorMode.Mixed, "Gemischt: Appearance-Farben, sonst zwei Farben"),
        new(ColorMode.FullRgb, "Appearance-Farben exakt (RGB)"),
        new(ColorMode.Palette, "Appearance-Farben aus der Gerätepalette"),
        new(ColorMode.TwoColor, "Zwei Farben (programmiert / läuft)"),
    ];

    public static IReadOnlyList<Option<ColorScheme>> ColorSchemes { get; } =
    [
        new(ColorScheme.AmberGreen, "Orange / Grün"),
        new(ColorScheme.GrayGreen, "Grau / Grün"),
        new(ColorScheme.BlueRed, "Blau / Rot"),
    ];

    public static IReadOnlyList<Option<DeviceChoice>> Devices { get; } =
    [
        new(DeviceChoice.Auto, "Automatisch erkennen"),
        new(DeviceChoice.Mk2, "APC mini mk2"),
        new(DeviceChoice.Mk1, "APC mini (mk1)"),
    ];

    public static Option<T> Find<T>(IReadOnlyList<Option<T>> list, T value) =>
        list.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? list[0];
}
