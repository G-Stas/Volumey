#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Volumey.DataProvider;
using Volumey.DataProvider.Settings;
using Volumey.Localization;
using Volumey.Model;

namespace Volumey.ViewModel;

public sealed record HiddenApp(string Name, bool IsSystemSounds, bool IsInactive);

public sealed partial class HiddenAppsViewModel : ObservableObject
{
	private readonly IDeviceProvider devices;
	private readonly GeneralSettings settings = SettingsProvider.Settings.General;
	private readonly HashSet<string> names;
	private readonly List<OutputDeviceModel> watched = [];

	internal HiddenAppsViewModel(IDeviceProvider devices)
	{
		this.devices = devices;
		names = new HashSet<string>(settings.HiddenApps, StringComparer.OrdinalIgnoreCase);
	}

	public int Count => names.Count + (settings.HideSystemSounds ? 1 : 0);

	[ObservableProperty]
	public partial bool IsOpen { get; set; }

	[ObservableProperty]
	public partial IReadOnlyList<HiddenApp> Entries { get; private set; } = [];

	internal bool IsHidden(AudioProcessModel app) => app.IsSystemSounds ? settings.HideSystemSounds : names.Contains(app.Name);

	[RelayCommand]
	private void Hide(AudioProcessModel app)
	{
		if(app.IsSystemSounds)
			settings.HideSystemSounds = true;
		else if(names.Add(app.Name))
			settings.HiddenApps = names.ToArray();
		Changed();
	}

	[RelayCommand]
	private void Unhide(HiddenApp entry)
	{
		if(entry.IsSystemSounds)
			settings.HideSystemSounds = false;
		else if(names.Remove(entry.Name))
			settings.HiddenApps = names.ToArray();
		Changed();
	}

	private void Changed()
	{
		if(Count == 0)
			IsOpen = false;
		OnPropertyChanged(nameof(Count));
		if(IsOpen)
			Refresh();
	}

	//Only the open flyout needs to track which hidden apps still have audio sessions.
	partial void OnIsOpenChanged(bool value)
	{
		if(value)
			devices.ActiveDevices.CollectionChanged += OnDevicesChanged;
		else
			devices.ActiveDevices.CollectionChanged -= OnDevicesChanged;
		WatchDevices();
	}

	private void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs e) => WatchDevices();

	private void WatchDevices()
	{
		foreach(var device in watched)
			device.Processes.CollectionChanged -= OnProcessesChanged;
		watched.Clear();
		if(!IsOpen)
		{
			Entries = [];
			return;
		}
		watched.AddRange(devices.ActiveDevices);
		foreach(var device in watched)
			device.Processes.CollectionChanged += OnProcessesChanged;
		Refresh();
	}

	private void OnProcessesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

	private void Refresh()
	{
		var apps = watched.SelectMany(device => device.Processes).Where(app => !app.HasExited).ToList();
		var active = apps.Where(app => !app.IsSystemSounds).Select(app => app.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var entries = names.Select(name => new HiddenApp(name, false, !active.Contains(name))).ToList();
		if(settings.HideSystemSounds)
		{
			var sounds = apps.FirstOrDefault(app => app.IsSystemSounds);
			string name = sounds?.Name ?? settings.SystemSoundsName ?? TranslationSource.Instance["Mixer_SystemSounds"] ?? string.Empty;
			entries.Add(new HiddenApp(name, true, sounds == null));
		}
		Entries = entries.OrderBy(entry => entry.IsInactive).ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
	}
}
