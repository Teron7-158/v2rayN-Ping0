using Avalonia.Data.Converters;

namespace v2rayN.Desktop.Converters;

public sealed class Ping0RiskColorConverter : IValueConverter
{
    private static readonly IBrush Low = new SolidColorBrush(Color.Parse("#13845F"));
    private static readonly IBrush Medium = new SolidColorBrush(Color.Parse("#A56410"));
    private static readonly IBrush High = new SolidColorBrush(Color.Parse("#C4383D"));
    private static readonly IBrush LowDark = new SolidColorBrush(Color.Parse("#68D8B1"));
    private static readonly IBrush MediumDark = new SolidColorBrush(Color.Parse("#F6C160"));
    private static readonly IBrush HighDark = new SolidColorBrush(Color.Parse("#FF8A8F"));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        return value is not int score ? (dark ? Brushes.Silver : Brushes.Gray) : score switch
        {
            <= 25 => dark ? LowDark : Low,
            <= 50 => dark ? MediumDark : Medium,
            _ => dark ? HighDark : High
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
