#nullable enable
using System;
using System.Reflection;
using System.Threading.Tasks;
#if(!STORE)
using System.IO;
using System.Net.Http;
using System.Xml.Serialization;
using AutoUpdaterDotNET;
#endif
using Windows.ApplicationModel;
using Windows.Services.Store;

namespace Volumey.Helper;

internal static class UpdateHelper
{
	internal const string StorePage = "ms-windows-store://pdp/?productid=9MZCQ03MX0S3";

	/// <summary>
	/// The app's version: the package's in the Store build, the assembly's otherwise
	/// </summary>
	internal static Version AppVersion
	{
		get
		{
#if(STORE)
			try
			{
				var ver = Package.Current.Id.Version;
				return new Version(ver.Major, ver.Minor, ver.Build, ver.Revision);
			}
			catch { }
#endif
			return Assembly.GetExecutingAssembly().GetName().Version ?? new Version();
		}
	}

	/// <summary>
	/// Store build: whether the Store has an update for the app
	/// </summary>
	internal static async Task<bool> CheckIfUpdateIsAvailable()
	{
		var sContext = StoreContext.GetDefault();
		var updates = await sContext.GetAppAndOptionalStorePackageUpdatesAsync();
		return updates.Count > 0;
	}

#if(!STORE)
	private const string UpdateFeed = "https://raw.githubusercontent.com/G-Stas/Volumey/main/LatestUpdateInfo.xml";

	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
	private static readonly AutoUpdaterBuilder Updater = AutoUpdater.Create(UpdateFeed)
		.WithoutSkipButton()
		.WithRemindLater(TimeSpan.FromDays(1));

	internal static Task StartAutoUpdater() => Updater.StartAsync();

	// StartAsync ignores all checks while a reminder is pending. Reading the feed directly
	// leaves the timer intact until the user chooses another reminder in the standard dialog.
	internal static async Task<bool> CheckForGitHubUpdate() =>
		OfferUpdate(await Http.GetStringAsync(UpdateFeed), Updater.ShowUpdateDialog);

	internal static bool OfferUpdate(string xml, Action<UpdateInfoEventArgs> showDialog)
	{
		using var reader = new StringReader(xml);
		if(new XmlSerializer(typeof(UpdateInfoEventArgs)).Deserialize(reader) is not UpdateInfoEventArgs update ||
			!Version.TryParse(update.CurrentVersion, out var version) ||
			!Uri.TryCreate(update.DownloadURL, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
			throw new InvalidDataException("Invalid update version or download URL.");

		update.InstalledVersion = AppVersion;
		if(version <= update.InstalledVersion)
			return false;

		update.IsUpdateAvailable = true;
		showDialog(update);
		return true;
	}
#endif
}
