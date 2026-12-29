#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Volumey.Model;
using Volumey.ViewModel;

namespace Volumey.View;

public sealed partial class SessionsListView
{
	//the apps' device boxes on screen, with the app each one shows
	private readonly Dictionary<ComboBox, AudioProcessModel> outputBoxes = new();
	private DeviceProviderViewModel? watched;
	private readonly ObservableCollection<AudioProcessModel> visible = [];
	private OutputDeviceModel? selected;
	private bool filling;

	public SessionsListView()
	{
		InitializeComponent();
		ItemsControl.ItemsSource = visible;
		DataContextChanged += (_, _) => Watch(DataContext as DeviceProviderViewModel);
	}

	private DeviceProviderViewModel? Devices => DataContext as DeviceProviderViewModel;

	//the boxes list the active devices and name the default device
	private void Watch(DeviceProviderViewModel? devices)
	{
		if(watched != null)
		{
			watched.PropertyChanged -= OnDevicesPropertyChanged;
			watched.HiddenApps.PropertyChanged -= OnHiddenAppsChanged;
			watched.DeviceProvider.ActiveDevices.CollectionChanged -= OnActiveDevicesChanged;
		}
		watched = devices;
		if(devices != null)
		{
			devices.PropertyChanged += OnDevicesPropertyChanged;
			devices.HiddenApps.PropertyChanged += OnHiddenAppsChanged;
			devices.DeviceProvider.ActiveDevices.CollectionChanged += OnActiveDevicesChanged;
		}
		ShowDevice();
	}

	private void ShowDevice()
	{
		if(selected != null)
			selected.Processes.CollectionChanged -= OnProcessesChanged;
		selected = watched?.SelectedDevice;
		if(selected != null)
			selected.Processes.CollectionChanged += OnProcessesChanged;
		UpdateRows();
	}

	private void OnProcessesChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateRows();

	//A collection reset would recreate the other rows and lose their expanded state.
	private void UpdateRows()
	{
		if(selected == null || watched == null)
		{
			visible.Clear();
			return;
		}

		var hidden = watched.HiddenApps;
		var rows = selected.Processes.Where(app => !hidden.IsHidden(app)).ToHashSet();
		for(int i = visible.Count - 1; i >= 0; i--)
		{
			if(!rows.Contains(visible[i]))
				visible.RemoveAt(i);
		}
		int index = 0;
		foreach(var app in selected.Processes)
		{
			if(!rows.Contains(app))
				continue;
			if(index == visible.Count || visible[index] != app)
			{
				int previous = visible.IndexOf(app);
				if(previous < 0)
					visible.Insert(index, app);
				else
					visible.Move(previous, index);
			}
			index++;
		}
	}

	private void OnHiddenAppsChanged(object? sender, PropertyChangedEventArgs e)
	{
		if(e.PropertyName == nameof(HiddenAppsViewModel.Count))
			UpdateRows();
	}

	private void OnDevicesPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if(e.PropertyName == nameof(DeviceProviderViewModel.SelectedDevice))
			ShowDevice();
		if(e.PropertyName == nameof(DeviceProviderViewModel.DefaultDevice))
			FillAll();
	}

	private void OnActiveDevicesChanged(object? sender, NotifyCollectionChangedEventArgs e) => FillAll();

	private void FillAll()
	{
		foreach(var box in outputBoxes.Keys)
			Fill(box);
	}

	private void OnOutputBoxLoaded(object sender, RoutedEventArgs e)
	{
		if(sender is not ComboBox { DataContext: AudioProcessModel app } box || outputBoxes.ContainsKey(box))
			return;
		outputBoxes[box] = app;
		app.PropertyChanged += OnAppPropertyChanged;
		Fill(box);
	}

	private void OnOutputBoxUnloaded(object sender, RoutedEventArgs e)
	{
		if(sender is ComboBox box && outputBoxes.Remove(box, out var app))
			app.PropertyChanged -= OnAppPropertyChanged;
	}

	//the app's route changed: after a move, or when Windows was read again
	private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if(e.PropertyName is not (nameof(AudioProcessModel.Route) or nameof(AudioProcessModel.RouteDeviceName)))
			return;
		foreach(var (box, app) in outputBoxes)
			if(app == sender)
				Fill(box);
	}

	private void Fill(ComboBox box)
	{
		if(Devices == null || !outputBoxes.TryGetValue(box, out var app))
			return;
		var (options, selected) = Devices.OutputOptionsOf(app);
		filling = true;
		try
		{
			box.ItemsSource = options;
			box.SelectedIndex = selected;
		}
		finally
		{
			filling = false;
		}
	}

	private async void OnOutputPicked(object sender, SelectionChangedEventArgs e)
	{
		if(filling || Devices == null || sender is not ComboBox { SelectedItem: AppOutputOption option } box
		   || !outputBoxes.TryGetValue(box, out var app))
			return;
		try
		{
			await Devices.PickOutputAsync(app, option);
		}
		catch(OperationCanceledException)
		{
			//the app is closing
		}
		//a refused move leaves the route as it was: the box shows the choice that holds
		Fill(box);
	}
}
