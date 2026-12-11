using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ChargebackCore.Models;
using ChargebackCore.Services;

namespace ChargebackUI.Converters;

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
        => value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
        => value is int count && count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class ZoneToColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            DecisionZone.Green => new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
            DecisionZone.Red => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)),
            DecisionZone.Gray => new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)),
            _ => Brushes.Black
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

// Gri + Bekliyor + temsil süresi kritik eşiğe yaklaşan satırları kırmızımsı arka planla vurgular.
public class UrgencyToBackgroundConverter : IMultiValueConverter
{
    private static readonly SolidColorBrush UrgentBrush = new(Color.FromArgb(0x40, 0xDC, 0x26, 0x26));

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 3
            || values[0] is not DecisionZone zone
            || values[1] is not PredictedOutcome outcome
            || values[2] is not int daysLeft)
        {
            return Brushes.Transparent;
        }

        if (zone != DecisionZone.Gray || outcome != PredictedOutcome.Pending)
        {
            return Brushes.Transparent;
        }

        var thresholds = ThresholdService.Load();
        return daysLeft <= thresholds.CriticalRepresentmentDays + 3 ? UrgentBrush : Brushes.Transparent;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class UrgencyToVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 3
            || values[0] is not DecisionZone zone
            || values[1] is not PredictedOutcome outcome
            || values[2] is not int daysLeft)
        {
            return Visibility.Collapsed;
        }

        if (zone != DecisionZone.Gray || outcome != PredictedOutcome.Pending)
        {
            return Visibility.Collapsed;
        }

        var thresholds = ThresholdService.Load();
        return daysLeft <= thresholds.CriticalRepresentmentDays + 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class OutcomeToColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            PredictedOutcome.InFavor => new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
            PredictedOutcome.Against => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)),
            PredictedOutcome.Pending => new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF)),
            _ => Brushes.Black
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
