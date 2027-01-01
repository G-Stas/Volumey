using System;
using System.IO;
using AutoUpdaterDotNET;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Volumey.Helper;

namespace Volumey.Tests;

[TestClass]
public class UpdateHelperTests
{
	[TestMethod]
	[DoNotParallelize]
	public void ManualCheckOffersUpdateWithoutClearingPendingReminder()
	{
		const string url = "https://example.invalid/Volumey.zip";
		var reminders = new Mock<IUpdaterStorage>();
		reminders.Setup(p => p.GetRemindLater()).Returns(DateTime.Now.AddDays(1));
		var checks = 0;
		var automatic = AutoUpdater.Create(null)
			.WithStorage(reminders.Object)
			.OnParseUpdateInfo(args =>
			{
				checks++;
				args.UpdateInfo = new UpdateInfoEventArgs { CurrentVersion = "99.0", DownloadURL = url };
			})
			.OnCheckForUpdate(_ => { });

		try
		{
			automatic.Start();
			reminders.Verify(p => p.GetRemindLater(), Times.Once);

			UpdateInfoEventArgs shown = null;
			var xml = $"<item><version>99.0</version><url>{url}</url><mandatory>false</mandatory></item>";
			Assert.IsTrue(UpdateHelper.OfferUpdate(xml, update => shown = update));
			Assert.IsNotNull(shown);
			Assert.IsTrue(shown.IsUpdateAvailable);
			Assert.AreEqual(UpdateHelper.AppVersion, shown.InstalledVersion);
			Assert.AreEqual(url, shown.DownloadURL);
			Assert.IsFalse(shown.Mandatory.Value);

			automatic.Start();
			Assert.AreEqual(1, checks, "The pending reminder still suppresses automatic checks.");
		}
		finally
		{
			// A mandatory check cancels the library's process-wide reminder timer.
			automatic.AsMandatory().Start();
		}
	}

	[TestMethod]
	public void ManualCheckDoesNotOfferCurrentOrOlderVersions()
	{
		foreach(var version in new[] { UpdateHelper.AppVersion, new Version(1, 0) })
		{
			var xml = $"<item><version>{version}</version><url>https://example.invalid/update.zip</url></item>";
			Assert.IsFalse(UpdateHelper.OfferUpdate(xml, _ => Assert.Fail()));
		}
	}

	[TestMethod]
	[DataRow("<item><version>99.0</version></item>")]
	[DataRow("<item><version>invalid</version><url>https://example.invalid/update.zip</url></item>")]
	[DataRow("<item><version>99.0</version><url>file:///update.zip</url></item>")]
	public void ManualCheckRejectsInvalidFeed(string xml)
	{
		Assert.Throws<InvalidDataException>(() => UpdateHelper.OfferUpdate(xml, _ => Assert.Fail()));
	}
}
