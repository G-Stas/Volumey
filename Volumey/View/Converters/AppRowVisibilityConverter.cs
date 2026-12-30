#nullable enable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Volumey.Model;
using Volumey.ViewModel;

namespace Volumey.View.Converters;

public sealed class AppRowVisibilityConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
		=> values is [AudioProcessModel app, true, HiddenAppsViewModel hidden, int] && !hidden.IsHidden(app)
			? Visibility.Visible : Visibility.Collapsed;

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
		=> throw new NotSupportedException();
}
