#nullable enable
using System;
using System.Diagnostics;
using System.Text;
using System.Windows.Threading;
using Volumey.DataProvider;
using Windows.Win32;
using Windows.Win32.System.ProcessStatus;
using Windows.Win32.System.Threading;

namespace Volumey.Helper;

internal sealed class CrashResources
{
	private readonly string?[] history = new string[12];
	private int next;
	private IDeviceProvider? audio;
	private DispatcherTimer? timer;

	internal void Start(IDeviceProvider devices)
	{
		audio = devices;
		timer = new DispatcherTimer(TimeSpan.FromMinutes(5), DispatcherPriority.Background, (_, _) => Sample(), Dispatcher.CurrentDispatcher);
		Sample();
	}

	internal void Stop()
	{
		timer?.Stop();
		audio = null;
	}

	private void Sample()
	{
		try { Record(Snapshot()); }
		catch { } //diagnostics must never interrupt the mixer
	}

	internal void Record(string sample)
	{
		history[next] = sample;
		next = (next + 1) % history.Length;
	}

	private string Snapshot()
	{
		int devices = -1, sessions = -1;
		//A failing worker must never wait for the UI thread.
		if(audio is { } provider && timer?.Dispatcher.CheckAccess() == true)
		{
			devices = provider.ActiveDevices.Count;
			sessions = 0;
			foreach(var device in provider.ActiveDevices)
				foreach(var app in device.Processes)
					sessions += app.Sessions.Count;
		}
		using var process = Process.GetCurrentProcess();
		const long mb = 1024 * 1024;
		var handle = PInvoke.GetCurrentProcess();
		var user = PInvoke.GetGuiResources(handle, GET_GUI_RESOURCES_FLAGS.GR_USEROBJECTS);
		var gdi = PInvoke.GetGuiResources(handle, GET_GUI_RESOURCES_FLAGS.GR_GDIOBJECTS);
		var system = "-1 -1 -1";
		var info = new PERFORMANCE_INFORMATION();
		if(PInvoke.GetPerformanceInfo(ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf<PERFORMANCE_INFORMATION>()))
			system = $"{info.PhysicalAvailable * info.PageSize / mb} {info.CommitTotal * info.PageSize / mb} {info.CommitLimit * info.PageSize / mb}";
		return $"{DateTime.UtcNow:HH:mm:ss} {process.PrivateMemorySize64 / mb} {GC.GetTotalMemory(false) / mb} {process.Threads.Count} {process.HandleCount} {user} {gdi} {system} {devices} {sessions}";
	}

	internal string Report(Exception? error)
	{
		for(var e = error; e != null; e = e.InnerException)
		{
			if(e is not OutOfMemoryException && e.HResult != unchecked((int)0x88980406))
				continue;

			var text = new StringBuilder(1200);
			text.AppendLine("\nResources [UTC privateMiB managedMiB threads handles USER GDI availableMiB commitMiB limitMiB devices sessions (-1 unavailable)");
			int start = next;
			for(int i = 0; i < history.Length; i++)
				if(history[(start + i) % history.Length] is { } sample)
					text.AppendLine(sample);
			try { text.Append("Crash ").Append(Snapshot()); }
			catch { } //keep earlier samples if resources have run out
			return text.Append(']').ToString();
		}
		return string.Empty;
	}
}
