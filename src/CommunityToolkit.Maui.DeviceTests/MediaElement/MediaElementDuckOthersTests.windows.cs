using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

// Windows reports nothing about the lowering, so these tests measure it: a second process plays a tone, and the meter of the playback device
// shows how loud it still is.
public partial class MediaElementDuckOthersTests
{
	// Loud enough to be measured on its own, and quiet enough not to hide that the other app was lowered
	const double ownVolume = 0.1;

	// Audible for MediaElement, and too quiet to add to what the meter reads of another player at ownVolume
	const double nearlySilentVolume = 0.001;

	static readonly TimeSpan peakTimeout = TimeSpan.FromSeconds(8);

	// Our own media must not be lowered, so what it plays alone is the level that it keeps
	[Fact]
	public async Task OwnMediaKeepsItsLevelWhileOtherAppsAreLowered()
	{
		// Arrange
		await RequireAudioDuckingAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, static element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			element.Volume = ownVolume;
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			var levelAlone = await PlaybackDeviceMeter.WaitForSteadyPeakAsync();
			await PauseAsync(mediaElement);
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

			// Act
			var levelOfTheFirstPlay = await MeasureOwnLevelAfterLoweringAsync(() => PlayAsync(mediaElement));

			// Assert
			Assert.InRange(levelOfTheFirstPlay, levelAlone * 0.9f, levelAlone * 1.1f);

			// Arrange
			await PauseAsync(mediaElement);

			// Act
			var levelAfterPlayingAgain = await MeasureOwnLevelAfterLoweringAsync(() => PlayAsync(mediaElement));

			// Assert
			Assert.InRange(levelAfterPlayingAgain, levelAlone * 0.9f, levelAlone * 1.1f);

			// Arrange
			mediaElement.ShouldMute = true;

			// Act
			var levelAfterUnmuting = await MeasureOwnLevelAfterLoweringAsync(() =>
			{
				mediaElement.ShouldMute = false;
				return Task.CompletedTask;
			});

			// Assert
			Assert.InRange(levelAfterUnmuting, levelAlone * 0.9f, levelAlone * 1.1f);
		});
	}

	// Windows protects our own audio from the lowering once, when it starts. So the second MediaElement is created only after the lowering is on:
	// its audio must be as loud as alone
	[Theory]
	[InlineData(AudioInterruptionMode.DuckOthers)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	public async Task SecondMediaElementThatStartsWhileOtherAppsAreLoweredKeepsItsLevel(AudioInterruptionMode modeOfTheSecond)
	{
		// Arrange
		await RequireAudioDuckingAsync();
		SetupWindowsBuilder();
		var mediaElementPlayingAlone = await CreateDuckingMediaElementAsync(toneResource, static element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			element.Volume = ownVolume;
		});
		var levelAlone = 0f;
		await RunHostedAsync([mediaElementPlayingAlone], async () =>
		{
			await PlayAsync(mediaElementPlayingAlone);
			levelAlone = await PlaybackDeviceMeter.WaitForSteadyPeakAsync();
		});

		var firstMediaElement = await CreateDuckingMediaElementAsync(toneResource, static element => element.Volume = nearlySilentVolume);
		var secondMediaElement = await CreateDuckingMediaElementAsync(toneResource, element =>
		{
			element.AudioInterruptionMode = modeOfTheSecond;
			element.Volume = ownVolume;
		});

		await RunHostedAsync([firstMediaElement], async () =>
		{
			var panel = Assert.IsType<StackPanel>(Assert.IsType<WinMediaHandler>(firstMediaElement.Handler).MauiView.Parent);

			// The other process ends before our own media is measured, and the lowering stays on while our media plays
			await using (var otherAppsAudio = await StartOtherAppAsync())
			{
				await PlayAsync(firstMediaElement);
				await otherAppsAudio.WaitUntilLoweredAsync();

				// Act
				panel.Children.Add((await ConnectAsync(secondMediaElement)).MauiView);
				await PlayAsync(secondMediaElement);
			}

			// The second element can report Playing a moment before it can be heard, and the first one is too quiet to satisfy this wait
			await PlaybackDeviceMeter.WaitForSteadyPeakAsync();
			var levelWhileLowering = await MeasureLowestPeakAsync();

			// Assert
			Assert.InRange(levelWhileLowering, levelAlone * 0.9f, levelAlone * 1.1f);
		});
	}

	[Fact]
	public async Task MixWithOthersAfterDuckOthersLowersNothing()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			await PauseAsync(mediaElement);
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);
		});
	}

	// Windows can't be made to remove a device here, so the test names the devices and lists them, in place of Windows
	[Fact]
	public async Task RemovingTheAudioDeviceOfDuckOthersMediaPausesItAndBringsOtherAppsBack()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await AssertionExtensions.AssertEventually(() => mediaElement.CurrentState is MediaElementState.Playing, playerTimeout, 25, "MediaElement did not report Playing.");
			await otherAppsAudio.WaitUntilLoweredAsync();
			var manager = Assert.IsType<WinMediaHandler>(mediaElement.Handler).Manager ?? throw new InvalidOperationException("The handler has no MediaManager.");

			// A move to headphones never pauses, whatever the machine's own device is
			manager.FollowDefaultAudioDevice();
			await manager.PauseIfAudioDeviceWasRemoved("headphones", ListDevices(new("headphones", IsHeadphones: true)));

			// Act
			await manager.PauseIfAudioDeviceWasRemoved("speakers", ListDevices(new("speakers", IsHeadphones: false)));

			// Assert
			await AssertionExtensions.AssertEventually(() => !IsPlayingNatively(mediaElement), playerTimeout, 25, "The platform's player did not pause.");
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});

		static Func<Task<IReadOnlyList<MediaManager.AudioOutputDevice>>> ListDevices(MediaManager.AudioOutputDevice device) =>
			() => Task.FromResult<IReadOnlyList<MediaManager.AudioOutputDevice>>([device]);
	}

	// The runners of the Windows CI jobs have no playback device. Media Foundation opens no audio-only media there, so the test plays a clip that it can
	[Fact]
	public async Task MediaPlaysOnWithoutAPlaybackDevice()
	{
		// Arrange
		await RequireMediaPlayerAsync();
		Skip.IfNot(string.IsNullOrEmpty(MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default)), "This machine has a playback device.");
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync(static view =>
		{
			view.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
			view.Volume = ownVolume;
		});
		var player = fixture.Player ?? throw new InvalidOperationException("The fixture has no MediaPlayer.");
		var failures = RecordFailures(fixture.View);
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.UpdateVolume();
			fixture.Manager.UpdateShouldMute();
			fixture.Manager.UpdateAudioInterruptionMode();
		});
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => player.PlaybackSession.Position > TimeSpan.FromSeconds(1), "The media did not play on.");

		// Assert
		// Without it, the test would pass also if the missing device were never asked about
		await WaitUntilOnUiAsync(() => WinMediaReflection.GetField<bool>(fixture.Manager, "isDuckingOtherApps"), "The playing media did not try to lower other apps' audio.");
		Assert.Empty(failures);
		Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	// A queued update for each state, mute and volume change would be work for media that never lowers anything
	[Theory]
	[InlineData(AudioInterruptionMode.Default, 0)]
	[InlineData(AudioInterruptionMode.DoNotMix, 0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, 0)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, 0)]
	[InlineData(AudioInterruptionMode.DuckOthers, 3)]
	public async Task OnlyDuckOthersQueuesUpdatesOfOtherAppsAudio(AudioInterruptionMode mode, int expectedUpdates)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (manager, _) = CreateManagerThatQueues(dispatcher, mode);

			// Act
			RaisePlaybackStateChanged(manager);
			manager.UpdateShouldMute();
			manager.UpdateVolume();

			// Assert
			Assert.Equal(expectedUpdates, dispatcher.TakeQueued().Count(IsUpdateOfOtherAppsAudio));
		});
	}

	// While the app closes its last window, the player goes on raising events, and reading a XAML object once WinUI has shut down ends the app. A test
	// cannot close that window, so the update runs on a worker thread, where reading a XAML object throws as well.
	[Fact]
	public async Task QueuedUpdateOfOtherAppsAudioReadsNoXamlObject()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var runQueuedUpdate = await InvokeOnMainThreadAsync(() =>
		{
			var (manager, _) = CreateManagerThatQueues(dispatcher, AudioInterruptionMode.DuckOthers);
			RaisePlaybackStateChanged(manager);
			return Assert.Single(dispatcher.TakeQueued(), IsUpdateOfOtherAppsAudio);
		});

		// Act
		var exception = await Task.Run(() => Record.Exception(runQueuedUpdate));

		// Assert
		Assert.Null(exception);
	}

	[Fact]
	public async Task QueuedUpdateOfOtherAppsAudioThatRunsAfterDisposeDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (manager, platformView) = CreateManagerThatQueues(dispatcher, AudioInterruptionMode.DuckOthers);
			RaisePlaybackStateChanged(manager);
			var runQueuedUpdate = Assert.Single(dispatcher.TakeQueued(), IsUpdateOfOtherAppsAudio);

			// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
			manager.Dispose();
			platformView.Dispose();

			// Act
			var exception = Record.Exception(runQueuedUpdate);

			// Assert
			Assert.Null(exception);
		});
	}

	// A wrong answer would turn ducking off for the speakers of every laptop: they share a device container with the PC's Bluetooth radio
	[Fact]
	public async Task PlaybackDeviceOfThePcItselfIsNotABluetoothDevice()
	{
		// Arrange
		var playbackDevices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioRenderSelector(), ["System.Devices.ContainerId"]);
		var pcContainerId = new Guid("00000000-0000-0000-ffff-ffffffffffff");
		var pcDevice = playbackDevices.FirstOrDefault(device => device.Properties["System.Devices.ContainerId"] is Guid containerId && containerId == pcContainerId);
		Skip.If(pcDevice is null, "Windows puts no playback device of this PC into the PC's own device container.");

		// Act
		var isBluetoothDevice = await OtherAppsAudioDucker.IsBluetoothDeviceAsync(Assert.IsType<DeviceInformation>(pcDevice));

		// Assert
		Assert.False(isBluetoothDevice);
	}

	private async partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync()
	{
		await RequireAudioDuckingAsync();
		return await StartOtherAppAsync();
	}

	static async Task<OtherProcessObserver> StartOtherAppAsync()
	{
		var otherApp = await ToneProcess.StartAsync(WinMediaAssets.TonePath);
		try
		{
			var levelAlone = await PlaybackDeviceMeter.WaitForSteadyPeakAsync();
			return new OtherProcessObserver(otherApp, levelAlone);
		}
		catch
		{
			otherApp.Dispose();
			throw;
		}
	}

	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest)
	{
		SetupWindowsBuilder();
		return RunHostedAsync(mediaElements, runTest);
	}

	private static partial bool IsPlayingNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).PlaybackSession.PlaybackState is MediaPlaybackState.Playing;

	private static partial void PlayNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).Play();

	private static partial void PauseNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).Pause();

	// The native player can still report Playing right after Pause()
	static Task PauseAsync(MediaElement mediaElement)
	{
		mediaElement.Pause();
		return AssertionExtensions.AssertEventually(() => !IsPlayingNatively(mediaElement), playerTimeout, 25, "The platform's player did not pause.");
	}

	static MediaPlayer GetNativePlayer(MediaElement mediaElement) => Assert.IsType<WinMediaHandler>(mediaElement.Handler).Player;

	static async Task RequireAudioDuckingAsync()
	{
		await RequireMediaPlayerAsync();
		DeviceTestCapabilities.SkipIfDeclaredMissing(DeviceTestCapabilities.AudioDucking);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.AudioDucking, await WinMediaProbe.AudioDuckingUnavailableReason);
	}

	async Task RunHostedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest)
	{
		try
		{
			List<WinMediaHandler> handlers = [];
			foreach (var mediaElement in mediaElements)
			{
				handlers.Add(await ConnectAsync(mediaElement));
			}

			var panel = await InvokeOnMainThreadAsync(() =>
			{
				var panel = new StackPanel();
				foreach (var handler in handlers)
				{
					panel.Children.Add(handler.MauiView);
				}

				return panel;
			});
			await HostAsync(panel, _ => runTest());
		}
		finally
		{
			await InvokeOnMainThreadAsync(() =>
			{
				foreach (var mediaElement in mediaElements)
				{
					((IElementHandler?)mediaElement.Handler)?.DisconnectHandler();
				}
			});
		}
	}

	// The other process shows when the lowering is on. It ends before our own media is measured, and the lowering stays on while our media plays.
	static async Task<float> MeasureOwnLevelAfterLoweringAsync(Func<Task> startLowering)
	{
		await using (var otherAppsAudio = await StartOtherAppAsync())
		{
			await startLowering();
			await otherAppsAudio.WaitUntilLoweredAsync();
		}

		return await MeasureLowestPeakAsync();
	}

	// The lowest of the readings: a lowering of our own media can fade in after the other process ended
	static async Task<float> MeasureLowestPeakAsync()
	{
		var lowestPeak = float.MaxValue;
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < untouchedDuration)
		{
			lowestPeak = Math.Min(lowestPeak, await PlaybackDeviceMeter.GetPeakAsync());
		}

		return lowestPeak;
	}

	// UI thread only
	(WinMediaManager Manager, WinMediaView PlatformView) CreateManagerThatQueues(WinMediaCapturingDispatcher dispatcher, AudioInterruptionMode mode)
	{
		var view = new MediaElement { AudioInterruptionMode = mode };
		var manager = new WinMediaManager(MauiContext, view, dispatcher);
		var platformView = new WinMediaView(manager.CreatePlatformView());
		RegisterCleanup(() =>
		{
			manager.Dispose();
			platformView.Dispose();
			view.Dispose();
		});

		manager.UpdateAudioInterruptionMode();
		foreach (var runQueuedUpdate in dispatcher.TakeQueued())
		{
			runQueuedUpdate();
		}

		return (manager, platformView);
	}

	// The handler of the native event, called as the event calls it: no media is needed
	static void RaisePlaybackStateChanged(WinMediaManager manager) =>
		WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", manager.PlayerElement?.MediaPlayer.PlaybackSession, null);

	// The compiler gives the queued method group the name of the manager's method
	static bool IsUpdateOfOtherAppsAudio(Action runQueuedUpdate) => runQueuedUpdate.Method.Name is "UpdateOtherAppsAudio";

	sealed class OtherProcessObserver(ToneProcess otherApp, float levelAlone) : IOtherAppsAudioObserver
	{
		public Task WaitUntilLoweredAsync() => WaitUntilPeakAsync(IsLowered, "Other apps' audio was not lowered");

		public Task WaitUntilRestoredAsync(bool isMediaStillPlaying) => WaitUntilPeakAsync(IsAtFullLevel, "Other apps' audio did not come back");

		public Task AssertStaysLoweredAsync(TimeSpan duration) => AssertPeakStaysAsync(IsLowered, duration, "Other apps' audio did not stay lowered");

		public Task AssertStaysUntouchedAsync(TimeSpan duration) => AssertPeakStaysAsync(IsAtFullLevel, duration, "Other apps' audio was lowered");

		public async ValueTask DisposeAsync() => await Task.Run(otherApp.Dispose);

		bool IsLowered(float peak) => peak < levelAlone * 0.5f;

		bool IsAtFullLevel(float peak) => peak > levelAlone * 0.8f;

		async Task WaitUntilPeakAsync(Func<float, bool> isExpected, string failure)
		{
			var lastPeak = 0f;
			var wasReached = await PlaybackDeviceMeter.TryWaitForPeakAsync(peak => isExpected(lastPeak = peak), peakTimeout);
			Assert.True(wasReached, $"{failure}: the peak is {lastPeak}, and {levelAlone} for the other process alone.");
		}

		async Task AssertPeakStaysAsync(Func<float, bool> isExpected, TimeSpan duration, string failure)
		{
			var stopwatch = Stopwatch.StartNew();
			do
			{
				var peak = await PlaybackDeviceMeter.GetPeakAsync();
				Assert.True(isExpected(peak), $"{failure}: the peak is {peak}, and {levelAlone} for the other process alone.");
			}
			while (stopwatch.Elapsed < duration);
		}
	}
}