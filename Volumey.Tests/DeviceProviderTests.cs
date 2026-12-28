using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Volumey.CoreAudioWrapper.Wrapper;
using Volumey.DataProvider;
using Volumey.Helper;
using Volumey.Model;

namespace Volumey.Tests;

[TestClass]
public class DeviceProviderTests
{
	private DeviceProvider model;
	private OutputDeviceModel defaultDevice;

	private Mock<IDeviceStateNotificationHandler> deviceStateNotifMock;

	public DeviceProviderTests()
	{
		var iDeviceEnumMock = new Mock<IDeviceEnumerator>();

		deviceStateNotifMock = new Mock<IDeviceStateNotificationHandler>();

		defaultDevice = OutputDeviceModelTests.GetDeviceMock("111", "speakers", deviceStateNotifMock.Object);
		var device = OutputDeviceModelTests.GetDeviceMock("123", "device", deviceStateNotifMock.Object);
		var devices = new List<OutputDeviceModel> { defaultDevice, device };
		iDeviceEnumMock.Setup(m => m.GetCurrentActiveDevices(deviceStateNotifMock.Object)).Returns(devices);
		iDeviceEnumMock.Setup(m => m.GetDefaultDeviceId()).Returns(defaultDevice.Id);

		model = GetDeviceProviderMock(iDeviceEnumMock.Object, deviceStateNotifMock.Object);
	}

	[TestMethod]
	public void DefaultDeviceShouldReferenceCorrectObject()
	{
		Assert.AreEqual(model.DefaultDevice, defaultDevice);
	}

	[TestMethod]
	public void ADeviceRefusedAtStartAndReadLaterCountsAsReadingDevices()
	{
		Assert.IsFalse(model.IsReadingDevices);
		bool readingWhenAdded = false;
		model.ActiveDevices.CollectionChanged += (_, _) => readingWhenAdded = model.IsReadingDevices;
		deviceStateNotifMock.Setup(m => m.IsAddingStartDevice).Returns(true);
		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, OutputDeviceModelTests.GetDeviceMock("222", "headphones", deviceStateNotifMock.Object));
		Assert.IsTrue(readingWhenAdded);

		deviceStateNotifMock.Setup(m => m.IsAddingStartDevice).Returns(false);
		Assert.IsFalse(model.IsReadingDevices);
	}

	[TestMethod]
	public void ActiveDeviceAddedEvent_NewDeviceShouldBeAdded()
	{
		var devicesCount = model.ActiveDevices.Count;
		var newDevice = OutputDeviceModelTests.GetDeviceMock("222", "headphones", deviceStateNotifMock.Object);

		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, newDevice);

		Assert.AreEqual(devicesCount + 1, model.ActiveDevices.Count);
		Assert.Contains(newDevice, model.ActiveDevices);
	}

	[TestMethod]
	public void ADeviceReportedTwiceIsListedOnce()
	{
		var devicesCount = model.ActiveDevices.Count;
		var first = OutputDeviceModelTests.GetDeviceMock("222", "headphones", deviceStateNotifMock.Object);
		var second = OutputDeviceModelTests.GetDeviceMock("222", "headphones", deviceStateNotifMock.Object);

		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, first);
		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, second);

		Assert.AreEqual(devicesCount + 1, model.ActiveDevices.Count);
		Assert.Contains(first, model.ActiveDevices);
		Assert.DoesNotContain(second, model.ActiveDevices);
	}

	[TestMethod]
	public void DeviceDisabledEvent_DisabledDeviceShouldBeRemoved()
	{
		var deviceCount = model.ActiveDevices.Count;
		var disabledDevice = defaultDevice;

		deviceStateNotifMock.Raise(m => m.DeviceDisabled += null, disabledDevice.Id);

		Assert.AreEqual(deviceCount - 1, model.ActiveDevices.Count);
		Assert.DoesNotContain(disabledDevice, model.ActiveDevices);
	}

	[TestMethod]
	public void FirstDeviceAdded_NoOutputDeviceShouldBeFalse()
	{
		//remove all active devices
		var activeDevicesCount = model.ActiveDevices.Count;
		for(int i = activeDevicesCount - 1; i >= 0; i--)
			deviceStateNotifMock.Raise(m => m.DeviceDisabled += null, model.ActiveDevices[i].Id);

		Assert.IsTrue(model.NoOutputDevices);

		var newDevice = OutputDeviceModelTests.GetDeviceMock("222", "newDevice", deviceStateNotifMock.Object);
		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, newDevice);

		Assert.IsFalse(model.NoOutputDevices);
		Assert.Contains(newDevice, model.ActiveDevices);
		Assert.AreEqual(newDevice, model.DefaultDevice);
	}

	[TestMethod]
	public void DefaultDeviceChangedEvent_DefaultDevicePropertyShouldBeChanged()
	{
		var device = OutputDeviceModelTests.GetDeviceMock("222", "headphones", deviceStateNotifMock.Object);
		deviceStateNotifMock.Raise(m => m.ActiveDeviceAdded += null, device);

		deviceStateNotifMock.Raise(m => m.DefaultDeviceChanged += null, device.Id);

		Assert.AreEqual(device, model.DefaultDevice);
	}

	[TestMethod]
	public void DefaultDeviceShouldNotBeNull_WhenDeviceEnumeratorReturnsInvalidDefaultDeviceId()
	{
		var IDeviceEnumMock = new Mock<IDeviceEnumerator>();
		var deviceStateNotificationMock = new Mock<IDeviceStateNotificationHandler>();

		var device = OutputDeviceModelTests.GetDeviceMock("111", "speakers", deviceStateNotificationMock.Object);
		var devices = new List<OutputDeviceModel> { device };
		IDeviceEnumMock.Setup(m => m.GetCurrentActiveDevices(deviceStateNotificationMock.Object)).Returns(devices);
		IDeviceEnumMock.Setup(m => m.GetDefaultDeviceId()).Returns(String.Empty);

		var model = new DeviceProvider(IDeviceEnumMock.Object, deviceStateNotificationMock.Object);

		Assert.IsNotNull(model.DefaultDevice);
	}

	[TestMethod]
	public void ReconfiguredDefaultDeviceIsRebuilt()
	{
		//spatial sound on/off
		var (provider, enumerator, sessions, handler) = CreateWithInvalidatableDefault();
		var old = provider.DefaultDevice;
		var fresh = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.Setup(m => m.CreateDeviceModel("111", handler.Object)).Returns(fresh);
		OutputDeviceModel changedTo = null;
		bool listedWhenChanged = false;
		(OutputDeviceModel, OutputDeviceModel) replaced = default;
		//both models are listed while the listeners switch: a combo box showing the old one loses its selection
		//(and writes null back) if it's replaced in place
		provider.DefaultDeviceChanged += d =>
		{
			changedTo = d;
			listedWhenChanged = provider.ActiveDevices.Contains(d) && provider.ActiveDevices.Contains(old);
		};
		provider.DeviceReplaced += (o, n) => replaced = (o, n);

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => provider.DefaultDevice == fresh, "the device wasn't rebuilt");
		Assert.AreEqual(fresh, provider.ActiveDevices[0]);
		Assert.HasCount(2, provider.ActiveDevices);
		Assert.AreEqual(fresh, changedTo);
		Assert.IsTrue(listedWhenChanged);
		Assert.AreEqual((old, fresh), replaced);
		Assert.DoesNotContain(old, provider.ActiveDevices);
	}

	[TestMethod]
	public void ReconfiguredOtherDeviceIsRebuiltWithoutChangingTheDefault()
	{
		var handler = new Mock<IDeviceStateNotificationHandler>();
		var enumerator = new Mock<IDeviceEnumerator>();
		var sessions = new Mock<ISessionProvider>();
		var speakers = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		var headphones = OutputDeviceModelTests.GetDeviceMock("123", "headphones", handler.Object, sessions);
		enumerator.Setup(m => m.GetCurrentActiveDevices(handler.Object)).Returns(new List<OutputDeviceModel> { speakers, headphones });
		enumerator.Setup(m => m.GetDefaultDeviceId()).Returns("111");
		var fresh = OutputDeviceModelTests.GetDeviceMock("123", "headphones", handler.Object);
		enumerator.Setup(m => m.CreateDeviceModel("123", handler.Object)).Returns(fresh);
		var provider = new DeviceProvider(enumerator.Object, handler.Object);
		bool defaultChanged = false;
		provider.DefaultDeviceChanged += d => defaultChanged = true;

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => provider.ActiveDevices[1] == fresh, "the device wasn't rebuilt");
		Assert.AreEqual(speakers, provider.DefaultDevice);
		Assert.IsFalse(defaultChanged);
	}

	[TestMethod]
	public void MasterStaysUntilSessionsRecover()
	{
		var handler = new Mock<IDeviceStateNotificationHandler>();
		var enumerator = new Mock<IDeviceEnumerator>();
		OutputDeviceModel MasterOnly()
		{
			var device = new Mock<IDevice>();
			device.Setup(d => d.GetId()).Returns("111");
			return new OutputDeviceModel(device.Object, handler.Object, null,
				MasterSessionModelTests.GetMasterMock("speakers", 70, false, "111", null), []);
		}
		var original = MasterOnly();
		var retry = MasterOnly();
		var recovered = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.Setup(m => m.GetCurrentActiveDevices(handler.Object)).Returns([original]);
		enumerator.SetupSequence(m => m.CreateDeviceModel("111", handler.Object)).Returns(retry).Returns(recovered);
		using var provider = new DeviceProvider(enumerator.Object, handler.Object);
		Assert.AreSame(original, provider.DefaultDevice);
		Assert.AreEqual(70, original.Master.Volume);
		WaitFor(() => retry.IsDisposed, "the failed retry replaced the working master");
		Assert.AreSame(original, provider.DefaultDevice);
		WaitFor(() => original.IsDisposed, "the full model didn't replace the master", 5000);
		Assert.AreSame(recovered, provider.DefaultDevice);
		Assert.AreEqual(1, provider.ActiveDevices.Count);
		Assert.AreEqual(1, recovered.Processes.Count);
	}

	[TestMethod]
	public void RebuildingIsRetriedWhileWindowsIsBusy()
	{
		var (provider, enumerator, sessions, handler) = CreateWithInvalidatableDefault();
		var fresh = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.SetupSequence(m => m.CreateDeviceModel("111", handler.Object)).Returns((OutputDeviceModel)null).Returns(fresh);

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => provider.DefaultDevice == fresh, "the device wasn't rebuilt on the second attempt", 5000);
		enumerator.Verify(m => m.CreateDeviceModel("111", handler.Object), Times.Exactly(2));
	}

	[TestMethod]
	public void RebuildingIsRetriedWhenWindowsRefusesTheDevice()
	{
		var (provider, enumerator, sessions, handler) = CreateWithInvalidatableDefault();
		var fresh = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		//AUDCLNT_E_UNSUPPORTED_FORMAT while Windows changes the format
		var refused = new DeviceNotReadyException(new COMException("refused", unchecked((int)0x88890008)));
		enumerator.SetupSequence(m => m.CreateDeviceModel("111", handler.Object)).Throws(refused).Returns(fresh);

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => provider.DefaultDevice == fresh, "the device wasn't rebuilt on the second attempt", 5000);
		enumerator.Verify(m => m.CreateDeviceModel("111", handler.Object), Times.Exactly(2));
	}

	[TestMethod]
	public void ADeviceReconfiguredAgainWhileItWasRebuiltIsBuiltOnceMore()
	{
		var (provider, enumerator, sessions, handler) = CreateWithInvalidatableDefault();
		var staleSessions = new Mock<ISessionProvider>();
		var stale = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object, staleSessions);
		//Windows changed the format again before the new model was listed
		staleSessions.Raise(m => m.DeviceInvalidated += null);
		var fresh = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.SetupSequence(m => m.CreateDeviceModel("111", handler.Object)).Returns(stale).Returns(fresh);

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => provider.DefaultDevice == fresh, "the device wasn't built again", 5000);
		Assert.DoesNotContain(stale, provider.ActiveDevices);
		Assert.HasCount(2, provider.ActiveDevices);
	}

	[TestMethod]
	public void ADeviceDisabledWhileItWasRebuiltIsRemoved()
	{
		var (provider, enumerator, sessions, handler) = CreateWithInvalidatableDefault();
		var old = provider.DefaultDevice;
		var fresh = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.Setup(m => m.CreateDeviceModel("111", handler.Object)).Returns(() =>
		{
			//unplugged while the new model is read: the old model, still listed, gets the notification
			handler.Raise(m => m.DeviceDisabled += null, "111");
			return fresh;
		});

		sessions.Raise(m => m.DeviceInvalidated += null);

		WaitFor(() => !provider.ActiveDevices.Contains(old), "the disabled device stayed listed");
		System.Threading.Thread.Sleep(500);
		Assert.DoesNotContain(fresh, provider.ActiveDevices);
		Assert.HasCount(1, provider.ActiveDevices);
	}

	[TestMethod]
	public void AnAddedDeviceThatWasReconfiguredBeforeItWasListedIsRebuilt()
	{
		var (provider, enumerator, _, handler) = CreateWithInvalidatableDefault();
		var addedSessions = new Mock<ISessionProvider>();
		var added = OutputDeviceModelTests.GetDeviceMock("222", "monitor", handler.Object, addedSessions);
		//built off the UI thread, reconfigured before anyone listened to it
		addedSessions.Raise(m => m.DeviceInvalidated += null);
		var fresh = OutputDeviceModelTests.GetDeviceMock("222", "monitor", handler.Object);
		enumerator.Setup(m => m.CreateDeviceModel("222", handler.Object)).Returns(fresh);

		handler.Raise(m => m.ActiveDeviceAdded += null, added);

		WaitFor(() => provider.ActiveDevices.Contains(fresh) && !provider.ActiveDevices.Contains(added), "the added device wasn't rebuilt");
	}

	[TestMethod]
	public void WindowsDefaultDeviceReadLaterBecomesTheDefault()
	{
		//the default device "222" was refused at start, so another device stood in for it
		var handler = new Mock<IDeviceStateNotificationHandler>();
		var enumerator = new Mock<IDeviceEnumerator>();
		var speakers = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object);
		enumerator.Setup(m => m.GetCurrentActiveDevices(handler.Object)).Returns(new List<OutputDeviceModel> { speakers });
		enumerator.Setup(m => m.GetDefaultDeviceId()).Returns("222");
		var provider = new DeviceProvider(enumerator.Object, handler.Object);
		Assert.AreEqual(speakers, provider.DefaultDevice);
		OutputDeviceModel announced = null;
		provider.DefaultDeviceChanged += d => announced = d;

		var other = OutputDeviceModelTests.GetDeviceMock("333", "other", handler.Object);
		handler.Raise(m => m.ActiveDeviceAdded += null, other);
		Assert.AreEqual(speakers, provider.DefaultDevice, "a device that isn't Windows' default doesn't become the default");
		Assert.IsNull(announced);

		var headphones = OutputDeviceModelTests.GetDeviceMock("222", "headphones", handler.Object);
		handler.Raise(m => m.ActiveDeviceAdded += null, headphones);
		Assert.AreEqual(headphones, provider.DefaultDevice);
		Assert.AreEqual(headphones, announced);
	}

	[TestMethod]
	public void OnlyAMissingAudioServiceCountsAsMissing()
	{
		Assert.IsTrue(DeviceProvider.IsAudioServiceMissing(new COMException("missing", unchecked((int)0x80070424))));
		//disabled: it can be started while the app runs
		Assert.IsFalse(DeviceProvider.IsAudioServiceMissing(new COMException("disabled", unchecked((int)0x80070422))));
		Assert.IsFalse(DeviceProvider.IsAudioServiceMissing(null));
	}

	[TestMethod]
	public void WindowsErrorsOfADeviceBusyForAMomentAreTransient()
	{
		//device removed, unsupported format, device invalidated
		Assert.IsTrue(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x80070651))));
		Assert.IsTrue(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x88890008))));
		Assert.IsTrue(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x88890004))));
		//element not found (the device is gone), the audio service isn't running
		Assert.IsTrue(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x80070490))));
		Assert.IsTrue(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x88890010))));
		//access denied, a general failure
		Assert.IsFalse(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x80070005))));
		Assert.IsFalse(DeviceNotReadyException.IsTransient(new COMException("", unchecked((int)0x80004005))));
	}

	private static (DeviceProvider, Mock<IDeviceEnumerator>, Mock<ISessionProvider>, Mock<IDeviceStateNotificationHandler>) CreateWithInvalidatableDefault()
	{
		var handler = new Mock<IDeviceStateNotificationHandler>();
		var enumerator = new Mock<IDeviceEnumerator>();
		var sessions = new Mock<ISessionProvider>();
		var speakers = OutputDeviceModelTests.GetDeviceMock("111", "speakers", handler.Object, sessions);
		var headphones = OutputDeviceModelTests.GetDeviceMock("123", "headphones", handler.Object);
		enumerator.Setup(m => m.GetCurrentActiveDevices(handler.Object)).Returns(new List<OutputDeviceModel> { speakers, headphones });
		enumerator.Setup(m => m.GetDefaultDeviceId()).Returns("111");
		return (new DeviceProvider(enumerator.Object, handler.Object), enumerator, sessions, handler);
	}

	private static void WaitFor(Func<bool> condition, string message, int timeoutMs = 3000)
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		while(!condition())
		{
			if(watch.ElapsedMilliseconds > timeoutMs)
				Assert.Fail(message);
			System.Threading.Thread.Sleep(20);
		}
	}

	public static DeviceProvider GetDeviceProviderMock(IDeviceEnumerator deviceEnum, IDeviceStateNotificationHandler deviceState)
	{
		return new DeviceProvider(deviceEnum, deviceState);
	}

	[TestMethod]
	public void RetryDelaysDoubleUpToTheMaximum()
	{
		Assert.AreEqual(TimeSpan.FromSeconds(1), RetryBackoff.Delay(0));
		Assert.AreEqual(TimeSpan.FromSeconds(2), RetryBackoff.Delay(1));
		Assert.AreEqual(TimeSpan.FromSeconds(4), RetryBackoff.Delay(2));
		Assert.AreEqual(TimeSpan.FromSeconds(256), RetryBackoff.Delay(8));
		Assert.AreEqual(RetryBackoff.MaxDelay, RetryBackoff.Delay(9));
		Assert.AreEqual(RetryBackoff.MaxDelay, RetryBackoff.Delay(1000));
	}

	[TestMethod]
	public void ARebuildIsTriedQuicklyThenWithGrowingDelaysForever()
	{
		Assert.AreEqual(TimeSpan.FromMilliseconds(300), DeviceProvider.RebuildDelay(0));
		Assert.AreEqual(TimeSpan.FromSeconds(4), DeviceProvider.RebuildDelay(DeviceProvider.QuickRebuildAttempts - 1));
		Assert.AreEqual(TimeSpan.FromSeconds(8), DeviceProvider.RebuildDelay(DeviceProvider.QuickRebuildAttempts));
		Assert.AreEqual(TimeSpan.FromSeconds(16), DeviceProvider.RebuildDelay(DeviceProvider.QuickRebuildAttempts + 1));
		Assert.AreEqual(RetryBackoff.MaxDelay, DeviceProvider.RebuildDelay(100));
		Assert.AreEqual(RetryBackoff.MaxDelay, DeviceProvider.RebuildDelay(int.MaxValue));
	}

	[TestMethod]
	public void ASwitchIsNeededUnlessTheDeviceIsOrIsAboutToBeTheDefault()
	{
		Assert.IsFalse(DeviceProvider.IsSwitchNeeded("a", "a", null));
		Assert.IsTrue(DeviceProvider.IsSwitchNeeded("b", "a", null));
		//a switch to b that Windows hasn't reported yet
		Assert.IsFalse(DeviceProvider.IsSwitchNeeded("b", "a", "b"));
		Assert.IsTrue(DeviceProvider.IsSwitchNeeded("a", "a", "b"));
	}

	[TestMethod]
	public void AProviderConnectedLaterShowsTheDevicesLikeAPluggedInDevice()
	{
		//Windows audio couldn't be reached at start
		var provider = new DeviceProvider();
		Assert.IsTrue(provider.NoOutputDevices);
		Assert.IsNull(provider.DefaultDevice);
		OutputDeviceModel announced = null;
		bool noDevicesWhenAnnounced = false;
		provider.DefaultDeviceChanged += device =>
		{
			announced = device;
			noDevicesWhenAnnounced = provider.NoOutputDevices;
		};

		var deviceEnum = new Mock<IDeviceEnumerator>();
		var state = new Mock<IDeviceStateNotificationHandler>();
		var other = OutputDeviceModelTests.GetDeviceMock("123", "device", state.Object);
		var speakers = OutputDeviceModelTests.GetDeviceMock("111", "speakers", state.Object);
		deviceEnum.Setup(m => m.GetCurrentActiveDevices(state.Object)).Returns(new List<OutputDeviceModel> { other, speakers });
		deviceEnum.Setup(m => m.GetDefaultDeviceId()).Returns(speakers.Id);

		provider.Connect(deviceEnum.Object, state.Object);

		Assert.AreEqual(speakers, provider.DefaultDevice);
		Assert.AreEqual(speakers, announced);
		Assert.IsTrue(noDevicesWhenAnnounced, "the listeners switch to the device before the placeholder goes away");
		Assert.IsFalse(provider.NoOutputDevices);
		Assert.HasCount(2, provider.ActiveDevices);

		//and it listens to Windows from now on
		var headphones = OutputDeviceModelTests.GetDeviceMock("222", "headphones", state.Object);
		state.Raise(m => m.ActiveDeviceAdded += null, headphones);
		Assert.Contains(headphones, provider.ActiveDevices);
	}

}
