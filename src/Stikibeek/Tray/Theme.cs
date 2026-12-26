namespace Stikibeek;

/// <summary>Colors and sizes used in the Windows part of the app.</summary>
static class Theme
{
    public static readonly Color Working = Color.FromArgb(0x2E, 0x7D, 0x32);
    public static readonly Color Attention = Color.FromArgb(0xD9, 0x7B, 0x00);
    public static readonly Color Paused = Color.FromArgb(0x75, 0x75, 0x75);
    public static readonly Color Bird = Color.White;
    public static readonly Color Beak = Color.FromArgb(0xFF, 0xC1, 0x07);
    public static readonly Color Eye = Color.FromArgb(0x1B, 0x1F, 0x24);
    public static readonly Color QrDark = Color.Black;
    public static readonly Color QrLight = Color.White;
    /// <summary>Sizes are for this DPI, and are scaled up from it.</summary>
    public const float DesignDpi = 96;
    public static readonly Size Window = new(700, 600);
    public static readonly Size SmallestWindow = new(600, 360);
    public static readonly Size Preview = new(192, 120);
    public const int ChoiceWidth = 220;
    public const float CodeScale = 1.8f;
    public static readonly Padding Gap = new(8);
    public static readonly Padding ButtonPadding = new(8, 2, 8, 2);
}
