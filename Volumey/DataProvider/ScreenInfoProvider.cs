#nullable enable
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Volumey.Model;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;
using WpfScreenHelper;

namespace Volumey.DataProvider;

public sealed class ScreenInfoProvider : IScreenInfoProvider
{
	public IEnumerable<ScreenInfo> GetAllScreensInfo()
	{
		List<ScreenInfo> screens = new List<ScreenInfo>();

		foreach(var screen in Screen.AllScreens)
		{
			var current = new ScreenInfo(screen.DeviceName, screen.Primary, screen.WorkingArea.Width, screen.WorkingArea.Height,
											screen.Bounds.Width, screen.Bounds.Height,
											screen.WorkingArea.Left, screen.WorkingArea.Right,
											screen.WorkingArea.Top, screen.WorkingArea.Bottom, screen.ScaleFactor, GetMonitorPath(screen.DeviceName));
			screens.Add(current);
		}
		return screens;
	}

	private static string? GetMonitorPath(string displayName)
	{
		var monitor = new DISPLAY_DEVICEW { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>() };
		for(uint index = 0; PInvoke.EnumDisplayDevices(displayName, index, ref monitor, PInvoke.EDD_GET_DEVICE_INTERFACE_NAME); index++)
		{
			if((monitor.StateFlags & DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ACTIVE) == 0)
				continue;
			string path = monitor.DeviceID.ToString();
			if(path.Length > 0)
				return path;
		}
		return null;
	}
}
