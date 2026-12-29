#nullable enable
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Volumey.Controls;
using Volumey.DataProvider;
using Volumey.DataProvider.Settings;
using Volumey.Model;
using Volumey.Services;

namespace Volumey.ViewModel.Settings;

public sealed partial class DeviceVolumeHotkeysViewModel : HotkeyViewModel
{
	private OutputDeviceModel? defaultDevice;

	[ObservableProperty]
	public partial HotKey VolumeUp { get; set; }

	[ObservableProperty]
	public partial HotKey VolumeDown { get; set; }

	[ObservableProperty]
	public partial HotKey MuteKey { get; set; }

	/// <summary>
	/// Why turning the volume hotkeys on failed, under the box that has the problem; a box's error goes away when it changes
	/// </summary>
	public HotkeyPairErrors VolumeErrors { get; } = new HotkeyPairErrors();

	partial void OnVolumeUpChanged(HotKey value) => VolumeErrors.ClearUp();

	partial void OnVolumeDownChanged(HotKey value) => VolumeErrors.ClearDown();

	/// <summary>
	/// Why turning the mute hotkey on failed (its own error, so it isn't mistaken for the volume hotkeys')
	/// </summary>
	[ObservableProperty]
	public partial string MuteError { get; private set; }

	private ErrorMessageType muteErrorType = ErrorMessageType.None;

	private void SetMuteError(ErrorMessageType type)
	{
		muteErrorIsRefusal = false;
		ShowMuteError(type);
	}

	private void ShowMuteError(ErrorMessageType type)
	{
		muteErrorType = type;
		MuteError = type == ErrorMessageType.None ? string.Empty : ErrorDictionary.Instance[type];
	}

	private bool muteErrorIsRefusal;

	/// <summary>
	/// Shows an error under each box whose hotkey the system refuses for now (see <see cref="RefusalError"/>)
	/// </summary>
	private void ShowRefused()
	{
		VolumeErrors.ShowRefused(hotkey => volumeHotkeysRegistered && hotkeys.IsRefused(hotkey), VolumeUp, VolumeDown, null,
			ErrorMessageType.VolumeReg);
		(var type, muteErrorIsRefusal) = RefusalError.Next(muteErrorType, muteErrorIsRefusal,
			muteHotkeyRegistered && hotkeys.IsRefused(MuteKey), ErrorMessageType.OpenReg);
		ShowMuteError(type);
	}

	partial void OnMuteKeyChanged(HotKey value) => SetMuteError(ErrorMessageType.None);

	private bool volumeHotkeysRegistered;
	public bool VolumeHotkeysRegistered
	{
		get => volumeHotkeysRegistered;
		set
		{
			if(value)
			{
				volumeHotkeysRegistered = SaveVolumeHotkeys();
			}
			else
			{
				volumeHotkeysRegistered = false;
				ResetVolumeHotkeys();
			}
			OnPropertyChanged();
		}
	}

	private bool muteHotkeyRegistered;
	public bool MuteHotkeyRegistered
	{
		get => muteHotkeyRegistered;
		set
		{
			if(value)
			{
				muteHotkeyRegistered = SaveMuteHotkey();
			}
			else
			{
				muteHotkeyRegistered = false;
				ResetMuteHotkey();
			}
			OnPropertyChanged();
		}
	}

	[ObservableProperty]
	public partial bool PreventResettingVolumeBalance { get; set; }

	partial void OnPreventResettingVolumeBalanceChanged(bool value)
		=> SettingsProvider.Settings.Hotkeys.PreventResettingVolumeBalance = value;

	//shows the OSD when a hotkey changes a volume (the models' state mediator)
	private readonly INotificationService notifications;

	internal DeviceVolumeHotkeysViewModel(IDeviceProvider deviceProvider, IHotkeyService hotkeys, INotificationService notifications)
		: base(hotkeys)
	{
		this.notifications = notifications;
		ErrorDictionary.LanguageChanged += () =>
		{
			VolumeErrors.Refresh();
			ShowMuteError(muteErrorType);
		};
		hotkeys.RefusedHotkeysChanged += ShowRefused;
		deviceProvider.DefaultDeviceChanged += OnDefaultDeviceChanged;
		defaultDevice = deviceProvider.DefaultDevice;

		var settings = SettingsProvider.Settings;
		PreventResettingVolumeBalance = settings.Hotkeys.PreventResettingVolumeBalance;
		var anyHotkeysRegistered = false;

		//set volume hotkeys if they are exist in settings
		if(settings.Hotkeys.DeviceVolumeUp is HotKey volUp && settings.Hotkeys.DeviceVolumeDown is HotKey volDown)
		{
			anyHotkeysRegistered = true;
			VolumeUp = volUp;
			VolumeDown = volDown;
			volumeHotkeysRegistered = true;
		}

		if(settings.Hotkeys.DeviceMute is HotKey mute)
		{
			anyHotkeysRegistered = true;
			MuteKey = mute;
			muteHotkeyRegistered = true;
		}

		//register hotkeys if there are any if the hotkey manager is set or wait for activation via event
		if(anyHotkeysRegistered)
			RegisterWhenHotkeysActive(RegisterLoadedHotkeys);
		SettingsProvider.Settings.Notifications.PropertyChanged += OnNotificationSettingsChanged;
	}


	private void RegisterLoadedHotkeys()
	{
		if(defaultDevice != null)
			ApplyHotkeys(defaultDevice);
	}

	/// <summary>
	/// Registers the saved hotkeys for <paramref name="device"/> (on start and when the default device changes).
	/// A hotkey another app holds shows an error instead of silently doing nothing; it stays on and saved, and is tried again.
	/// </summary>
	private void ApplyHotkeys(OutputDeviceModel device)
	{
		if(volumeHotkeysRegistered)
		{
			if(device.SetVolumeHotkeys(VolumeUp, VolumeDown, out var failed))
				VolumeErrors.Clear();
			else
				VolumeErrors.SetFor(failed, VolumeUp, ErrorMessageType.VolumeReg);
		}
		if(muteHotkeyRegistered)
			SetMuteError(device.SetMuteHotkey(MuteKey) ? ErrorMessageType.None : ErrorMessageType.OpenReg);
		ShowRefused();
		if((volumeHotkeysRegistered || muteHotkeyRegistered) && SettingsProvider.Settings.Notifications.Enabled)
			device.SetStateNotificationMediator(notifications);
		device.Disabled += OnDefaultDeviceDisabled;
	}

	private (bool up, bool down) MuteConflicts()
		=> (MuteKey != null && MuteKey.Equals(VolumeUp), MuteKey != null && MuteKey.Equals(VolumeDown));

	private bool SaveVolumeHotkeys()
	{
		var up = VolumeUp;
		var down = VolumeDown;

		var errors = hotkeys.CheckHotkeysPair(up, down);
		if(muteHotkeyRegistered)
		{
			var conflicts = MuteConflicts();
			if(conflicts.up)
				errors.up = ErrorMessageType.Diff;
			if(conflicts.down)
				errors.down = ErrorMessageType.Diff;
		}
		VolumeErrors.Set(errors);
		if(VolumeErrors.Any)
			return false;

		if(defaultDevice != null)
		{
			if(defaultDevice.SetVolumeHotkeys(up, down, out var failed))
			{
				if(SettingsProvider.Settings.Notifications.Enabled)
					defaultDevice.SetStateNotificationMediator(notifications);
				defaultDevice.Disabled += OnDefaultDeviceDisabled;
			}
			else
			{
				//the hotkey service logs why
				VolumeErrors.SetFor(failed, up, ErrorMessageType.VolumeReg);
				return false;
			}
		}

		SettingsProvider.Settings.Hotkeys.DeviceVolumeUp = VolumeUp;
		SettingsProvider.Settings.Hotkeys.DeviceVolumeDown = VolumeDown;
		Logger.Info($"Registered device hotkeys, +vol: [{VolumeUp}], -vol: [{VolumeDown}]");
		return true;
	}

	private void ResetVolumeHotkeys()
	{
		VolumeErrors.Clear();
		if(defaultDevice != null)
		{
			defaultDevice.ResetVolumeHotkeys();
			if(!muteHotkeyRegistered)
			{
				defaultDevice.Disabled -= OnDefaultDeviceDisabled;
				defaultDevice.ResetStateNotificationMediator();
			}
		}
		SettingsProvider.Settings.Hotkeys.DeviceVolumeUp = null;
		SettingsProvider.Settings.Hotkeys.DeviceVolumeDown = null;
	}

	private bool SaveMuteHotkey()
	{
		var key = MuteKey;
		var error = key == null ? ErrorMessageType.Missing : hotkeys.HotkeyIsValid(key);
		if(volumeHotkeysRegistered && MuteConflicts() != (false, false))
			error = ErrorMessageType.Diff;
		SetMuteError(error);
		if(error != ErrorMessageType.None)
			return false;

		if(defaultDevice != null)
		{
			if(defaultDevice.SetMuteHotkey(key))
			{
				defaultDevice.Disabled += OnDefaultDeviceDisabled;
				if(SettingsProvider.Settings.Notifications.Enabled)
					defaultDevice.SetStateNotificationMediator(notifications);
			}
			else
			{
				SetMuteError(ErrorMessageType.OpenReg);
				return false;
			}
		}

		SettingsProvider.Settings.Hotkeys.DeviceMute = key;
		Logger.Info($"Registered device mute hotkey: [{key}]");
		return true;
	}

	private void ResetMuteHotkey()
	{
		SetMuteError(ErrorMessageType.None);
		if(defaultDevice != null)
		{
			defaultDevice.ResetMuteHotkeys();
			if(!volumeHotkeysRegistered)
				defaultDevice.Disabled -= OnDefaultDeviceDisabled;
		}
		SettingsProvider.Settings.Hotkeys.DeviceMute = null;
	}

	private void OnNotificationSettingsChanged(object? sender, PropertyChangedEventArgs e)
	{
		//no device (none is active, or the default one was disabled): the next default device gets the mediator when it's set
		if(e.PropertyName == nameof(NotificationSettings.Enabled) && defaultDevice != null)
		{
			if(SettingsProvider.Settings.Notifications.Enabled)
				defaultDevice.SetStateNotificationMediator(notifications);
			else
				defaultDevice.ResetStateNotificationMediator();
		}
	}

	private void OnDefaultDeviceDisabled(OutputDeviceModel disabledDevice)
	{
		if(volumeHotkeysRegistered)
			disabledDevice.ResetVolumeHotkeys();
		if(muteHotkeyRegistered)
			disabledDevice.ResetMuteHotkeys();
		disabledDevice.ResetStateNotificationMediator();
		disabledDevice.Disabled -= OnDefaultDeviceDisabled;
		defaultDevice = null;
	}

	private void OnDefaultDeviceChanged(OutputDeviceModel? newDevice)
	{
		if(defaultDevice != null)
		{
			if(volumeHotkeysRegistered)
				defaultDevice.ResetVolumeHotkeys();
			if(muteHotkeyRegistered)
				defaultDevice.ResetMuteHotkeys();
			defaultDevice.ResetStateNotificationMediator();
			defaultDevice.Disabled -= OnDefaultDeviceDisabled;
		}

		if(newDevice != null)
			ApplyHotkeys(newDevice);
		defaultDevice = newDevice;
	}
}
