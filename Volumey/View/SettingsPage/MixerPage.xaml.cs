#nullable enable
using Volumey.ViewModel.Pages;
using Wpf.Ui.Controls;

namespace Volumey.View.SettingsPage;

public sealed partial class MixerPage
{
	internal MixerPage(MixerPageViewModel vm)
	{
		DataContext = vm;
		InitializeComponent();
		//read the screens again when the page opens
		Loaded += (_, _) => vm.Window.LoadedCommand.Execute(null);
	}

	private void OnNumberBoxValueChanged(object sender, NumberBoxValueChangedEventArgs args)
	{
		if(args.NewValue == null && args.OldValue != null && sender is NumberBox box)
			box.SetCurrentValue(NumberBox.ValueProperty, args.OldValue);
	}
}
