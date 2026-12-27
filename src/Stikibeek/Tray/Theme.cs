namespace Stikibeek;

/// <summary>Colors and sizes used in the Windows part of the app.</summary>
static class Theme
{
    public static readonly Color Working = Color.FromArgb(0x2E, 0x7D, 0x32);
    static readonly Color BrightGreen = Color.FromArgb(0x66, 0xBB, 0x6A);
    public static readonly Color Attention = Color.FromArgb(0xD9, 0x7B, 0x00);
    public static readonly Color Paused = Color.FromArgb(0x75, 0x75, 0x75);
    public static readonly Color Bird = Color.White;
    public static readonly Color Beak = Color.FromArgb(0xFF, 0xC1, 0x07);
    public static readonly Color Eye = Color.FromArgb(0x1B, 0x1F, 0x24);
    public static readonly Color QrDark = Color.Black;
    public static readonly Color QrLight = Color.White;
    /// <summary>Sizes are for this DPI, and are scaled up from it.</summary>
    public const float DesignDpi = 96;
    public static readonly Size Window = new(880, 640);
    public static readonly Size SmallestWindow = new(840, 400);
    public static readonly Size NavItem = new(168, 40);
    public static readonly Padding NavGap = new(8, 2, 8, 2);
    public static readonly Padding NavEdge = new(0, 10, 0, 10);
    public static readonly Padding PageEdge = new(16, 8, 8, 8);
    public static readonly Size Progress = new(360, 6);
    public const float TitleScale = 1.8f, HeadingScale = 1.15f;
    public const string SymbolFont = "Segoe Fluent Icons"; // Part of Windows 11.
    /// <summary>These follow Windows' light or dark mode.</summary>
    public static Color Accent => Application.IsDarkModeEnabled ? BrightGreen : Working;
    public static Color Quiet => Mix(SystemColors.ControlText, SystemColors.Control, 0.68);
    public static Color Border => Mix(SystemColors.ControlText, SystemColors.Control, 0.35);
    public static Color NavBack => Mix(SystemColors.ControlText, SystemColors.Control, 0.04);
    public static Color NavHover => Mix(SystemColors.ControlText, SystemColors.Control, 0.09);
    public static Color NavSelected => Mix(SystemColors.ControlText, SystemColors.Control, 0.15);
    public static readonly Size Preview = new(192, 120);
    public const int ChoiceWidth = 220;
    public const float CodeScale = 1.8f;
    public static readonly Padding Gap = new(8);
    public static readonly Padding ButtonPadding = new(8, 2, 8, 2);
    public static readonly Padding TextEdge = new(5, 4, 5, 4);
    public static readonly Padding HeadingGap = new(8, 20, 8, 4);
    /// <summary>Lines up with the words of the tick box above.</summary>
    public static readonly Padding DetailGap = new(26, 0, 8, 12);

    public static SystemColorMode ModeFor(Appearance choice) => choice switch
    {
        Appearance.Light => SystemColorMode.Classic,
        Appearance.Dark => SystemColorMode.Dark,
        _ => SystemColorMode.System
    };

    static Color Mix(Color front, Color back, double share)
    {
        int Part(byte f, byte b) => (int)Math.Round(f * share + b * (1 - share));
        return Color.FromArgb(Part(front.R, back.R), Part(front.G, back.G), Part(front.B, back.B));
    }
}
