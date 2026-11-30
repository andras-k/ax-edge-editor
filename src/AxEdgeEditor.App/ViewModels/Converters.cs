using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AxEdgeEditor.App.ViewModels;

public static class Converters
{
    public static readonly IValueConverter BoolToSemiBold =
        new FuncValueConverter<bool, FontWeight>(b => b ? FontWeight.SemiBold : FontWeight.Normal);

    public static readonly IValueConverter BoolToAccentBorder =
        new FuncValueConverter<bool, IBrush>(b => b ? new SolidColorBrush(Color.Parse("#F28C38")) : new SolidColorBrush(Color.Parse("#2E333B")));

    public static readonly IValueConverter BoolToOpacity =
        new FuncValueConverter<bool, double>(b => b ? 1.0 : 0.55);
}
