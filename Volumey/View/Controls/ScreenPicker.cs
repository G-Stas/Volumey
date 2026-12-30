#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Volumey.View.Controls;

/// <summary>
/// Picking the current item can replace a display name with a monitor path, but WPF
/// only writes the two-way binding automatically when the selection changes.
/// </summary>
public sealed class ScreenPicker : ComboBox
{
	protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		base.OnPreviewMouseLeftButtonUp(e);
		if(IsDropDownOpen && e.OriginalSource is DependencyObject source
			&& ContainerFromElement(this, source) is ComboBoxItem { IsSelected: true })
			GetBindingExpression(SelectedItemProperty)?.UpdateSource();
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		bool confirm = IsDropDownOpen && e.Key == Key.Enter;
		int previous = SelectedIndex;
		base.OnKeyDown(e);
		if(confirm && !IsDropDownOpen && SelectedIndex == previous)
			GetBindingExpression(SelectedItemProperty)?.UpdateSource();
	}
}
