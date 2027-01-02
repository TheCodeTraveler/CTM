using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Views;
using Foundation;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.DeviceTests;

// These tests prove which calls the app's audio session gets, not that another app gets quieter: only an iPhone with a second app shows that, and a Mac doesn't lower other apps.
// The ones that replace the delay before the ducking ends need no wait; the tests of every platform run with the real delay.
[Category(TestCategory.MediaElementDuckOthers)]
public partial class MediaElementDuckOthersTests
{
	const AVAudioSessionCategoryOptions mixingOptions = AVAudioSessionCategoryOptions.MixWithOthers | AVAudioSessionCategoryOptions.DuckOthers;
	const string longAudioResource = "avplayer/long.m4a";

	public enum Withdrawal { Pause, Stop, NewSource, NewAutoPlaySourceThatHasNotLoaded, Dispose, HeadphoneDisconnect }

	static readonly string playback = GetCategoryName(AVAudioSessionCategory.Playback);
	static readonly string ambient = GetCategoryName(AVAudioSessionCategory.Ambient);
	static readonly string playAndRecord = GetCategoryName(AVAudioSessionCategory.PlayAndRecord);
	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) activation = (true, default);
	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) deactivationNotifyingOthers = (false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);

	static AVAudioSessionCategoryOptions MixingAndDuckingOptions => AVAudioSession.SharedInstance().CategoryOptions & mixingOptions;

	// Leaves the session as a MediaElement without a mode does, which the other MediaElement tests expect
	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			await base.DisposeAsyncCore();
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers));
		}
	}

	[Fact]
	public Task AudioSessionGetsItsCategoryBeforeTheActivationAndIsDeactivatedBeforeDuckingIsCleared() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		AotSafeAssert.SequenceEqual([(playback, (AVAudioSessionCategoryOptions?)AVAudioSessionCategoryOptions.MixWithOthers)], recorder.CategoryCalls);
		AotSafeAssert.Empty(recorder.Calls);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([TimeSpan.FromMilliseconds(500)], delayedActions.Delays);
		AotSafeAssert.SequenceEqual(
			["setCategory:withOptions:error:", "setCategory:withOptions:error:", "setActive:error:", "setActive:withOptions:error:", "setCategory:withOptions:error:"],
			recorder.Selectors);
		AotSafeAssert.SequenceEqual([activation, deactivationNotifyingOthers], recorder.Calls);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task OtherAppsStayLoweredUntilTheDelayIsOver() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);

		// Act
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// A looping media, Stop() followed by Play() and the next clip of a playlist pause only for a moment
	[Fact]
	public Task PlayingAgainDuringTheDelayMakesNoAudioSessionCall() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var callCount = recorder.Selectors.Count;

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
	});

	[Fact]
	public Task OnlyTheDelayOfTheLatestPauseEndsTheDucking() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);

		// Act
		delayedActions.LetTheOldestDelayPass();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);

		// Act
		delayedActions.LetTheOldestDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// A deactivation would stop the other MediaElement, which plays through the same session
	[Theory]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, false)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, true)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, false)]
	[InlineData(AudioInterruptionMode.DuckOthers, true, false)]
	public Task AudioSessionStaysActiveForAnotherMediaElementThatPlays(AudioInterruptionMode otherMode, bool isOtherMuted, bool isClosed) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var other = CreateConnectedManager(otherMode, isOtherMuted);
		ReportTimeControlStatus(other, AVPlayerTimeControlStatus.Playing);
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);

		// Act
		if (isClosed)
		{
			ducking.Dispose();
		}
		else
		{
			ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		}

		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);
		Assert.Equal(otherMode is AudioInterruptionMode.InterruptWhenAudible ? ambient : playback, AVAudioSession.SharedInstance().Category.ToString());
		Assert.False(MixingAndDuckingOptions.HasFlag(AVAudioSessionCategoryOptions.DuckOthers));

		// Act
		ReportTimeControlStatus(other, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	public Task PausedMediaElementDoesNotKeepOtherAppsLoweredAndActivatesTheSessionWhenItPlaysAgain(AudioInterruptionMode pausedMode) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var paused = CreateConnectedManager(pausedMode);
		ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Paused);
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);

		// Act
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);

		// Act
		ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Playing);

		// Assert
		AotSafeAssert.Equal(activation, recorder.Calls[^1]);
		Assert.Equal(pausedMode is AudioInterruptionMode.DoNotMix ? 0 : AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task SecondDuckingMediaElementThatIsCreatedPausedOrClosedLeavesTheAudioSessionAlone() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var playing = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(playing, AVPlayerTimeControlStatus.Playing);
		var callCount = recorder.Selectors.Count;

		// Act
		using (var second = CreateConnectedManager(AudioInterruptionMode.DuckOthers))
		{
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Paused);
			delayedActions.LetTheDelayPass();
		}

		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);

		// The session already ducks and is active for the first one
		Assert.Equal(callCount, recorder.Selectors.Count);
	});

	// Apple documents only the deactivation as the end of ducking, so clearing the option for the muted media isn't enough
	[Fact]
	public Task MutedMediaDeactivatesTheAudioSessionOnceItPauses() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
		using var manager = CreateManager(mediaElement);
		manager.CreatePlatformView();
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		mediaElement.ShouldMute = true;
		manager.UpdateShouldMute();
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		AotSafeAssert.Empty(recorder.Deactivations);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// Play() takes the audio session before the player is told to start, and the player can refuse
	[Fact]
	public async Task StartThatThePlayerRefusesEndsTheDucking()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var delayedActions = new AppleDelayedActions();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
			mediaElement.Source = ResourceSource(longAudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			UseLoadedItem(manager);
			var player = manager.NativePlayer;
			manager.NativePlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused };

			// Act
			try
			{
				manager.Play();
			}
			finally
			{
				manager.NativePlayer = player;
			}

			delayedActions.LetTheDelayPass();

			// Assert
			AotSafeAssert.SequenceEqual([activation, deactivationNotifyingOthers], recorder.Calls);
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		});
	}

	// Before iOS 26, the manager keeps the play until the media has loaded: a pause that left it there would keep other apps lowered
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task PausingTheNextSourceEndsTheDuckingBeforeItHasLoaded(bool shouldAutoPlay, bool isStop)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element => element.ShouldAutoPlay = shouldAutoPlay);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
			if (!shouldAutoPlay)
			{
				mediaElement.Play();
			}

			// Longer than the delay before the ducking ends
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(1));

			// Act
			if (isStop)
			{
				mediaElement.Stop();
			}
			else
			{
				mediaElement.Pause();
			}

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// Before iOS 26, the player plays its media on until the next one has loaded, and pauses when that media ends first
	[Fact]
	public async Task NextSourceThatAutoPlaysKeepsOtherAppsLoweredWhenThePlayingMediaEndsBeforeItHasLoaded()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, static element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = false;
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);

			// Assert
			// The playing media lasts 3 s, and the ducking would end 0.5 s later
			var staysLoweredTask = otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(5));
			await Task.Delay(TimeSpan.FromSeconds(1));
			var stateBeforeThePlayingMediaEnds = mediaElement.CurrentState;
			await staysLoweredTask;
			AotSafeAssert.Equal(MediaElementState.Buffering, stateBeforeThePlayingMediaEnds);
			AotSafeAssert.Equal(MediaElementState.Buffering, mediaElement.CurrentState);

			// Act
			mediaElement.ShouldLoopPlayback = true;
			staysLoweredTask = otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(2));
			server.Release();

			// Assert
			await WaitUntilShortToneOpenedAsync(mediaElement);
			await WaitUntilPlayingAsync(mediaElement);
			await staysLoweredTask;
		});
	}

	[Fact]
	public async Task NextSourceThatIsPlayedAndPausedAtOnceEndsTheDucking()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
			mediaElement.Play();
			mediaElement.Pause();

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// Before iOS 26, the player is not told to play before the media has loaded, so no change of its status tells of the end
	[Fact]
	public async Task NextSourceThatPlayStartedAndThatFailsEndsTheDucking()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = new AppleLoopbackHttpServer();
		server.Add("/corrupt.wav", "This is not a media file."u8.ToArray(), "audio/wav");
		var heldResponseSource = server.HoldResponses("/corrupt.wav");
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			mediaElement.Source = MediaSource.FromUri(server.GetUri("/corrupt.wav"));
			mediaElement.Play();

			// Longer than the delay before the ducking ends
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(1));

			// Act
			heldResponseSource.TrySetResult();

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LoadingTheNextSourceThatWasPausedMeanwhileDoesNotLowerOtherAppsAgain(bool isHeadphoneDisconnect)
	{
		// Arrange
		await using var otherAppsAudio = (AudioSessionObserver)await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
			mediaElement.Play();
			await Task.Delay(500);

			// Act
			if (isHeadphoneDisconnect)
			{
				await MediaManagerAudioInterruptionAppleTests.PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);
			}
			else
			{
				mediaElement.Pause();
			}

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);

			// Act
			var staysRestoredTask = otherAppsAudio.AssertStaysRestoredAsync(TimeSpan.FromSeconds(3));
			server.Release();

			// Assert
			await WaitUntilShortToneOpenedAsync(mediaElement);
			await staysRestoredTask;
			Assert.Equal(AVPlayerTimeControlStatus.Paused, GetNativePlayer(mediaElement).TimeControlStatus);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
		});
	}

	// A failed item can leave its player waiting for good, with no further change of the time control status
	[Fact]
	public async Task MediaThatFailsWhileThePlayerWaitsEndsTheDucking()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var delayedActions = new AppleDelayedActions();
			using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			var player = manager.NativePlayer;
			manager.NativePlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate };
			using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { StatusOverride = AVPlayerItemStatus.Failed };

			// Act
			try
			{
				await manager.RunItemStatusHandler(item, CancellationToken.None);
			}
			finally
			{
				manager.NativePlayer = player;
			}

			delayedActions.LetTheDelayPass();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		});
	}

	[Fact]
	public Task PlayerThatPausesWithAFailedItemEndsTheDucking() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4"))))
		{
			ErrorOverride = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1)
		};
		var pausedWithFailedItem = new AppleFakeAVPlayer
		{
			StatusOverride = AVPlayerStatus.ReadyToPlay,
			TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused,
			UseCurrentItemOverride = true,
			CurrentItemOverride = item
		};

		// Act
		Poke(manager, manager.NativePlayer ?? throw new InvalidOperationException("The MediaManager has no AVPlayer."), pausedWithFailedItem, "timeControlStatus");
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	[Fact]
	public Task ExclusiveMediaThatPlaysKeepsItsAudioSessionWhenTheDuckingMediaEnds() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
		using var exclusive = CreateConnectedManager(AudioInterruptionMode.DoNotMix);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);

		// Act
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal((AVAudioSessionCategoryOptions)0, MixingAndDuckingOptions);
		AotSafeAssert.Empty(recorder.Deactivations);
	});

	// Apple documents that ducking begins with an activation, so the option alone isn't enough on the session that the exclusive media activated
	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public Task ExclusiveMediaThatPausesLetsTheDuckingMediaThatStillPlaysLowerOtherApps(AudioInterruptionMode exclusiveMode) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
		using var exclusive = CreateConnectedManager(exclusiveMode);
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
		Assert.Equal((AVAudioSessionCategoryOptions)0, MixingAndDuckingOptions);
		AotSafeAssert.SequenceEqual([activation, activation], recorder.Calls);

		// Act
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Paused);

		// Assert
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		AotSafeAssert.SequenceEqual([activation, activation, activation], recorder.Calls);

		// Act
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task ClosingExclusiveMediaLetsTheDuckingMediaThatStillPlaysLowerOtherApps() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
		using var exclusive = CreateConnectedManager(AudioInterruptionMode.DoNotMix);
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
		Assert.Equal((AVAudioSessionCategoryOptions)0, MixingAndDuckingOptions);

		// Act
		exclusive.Dispose();
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		AotSafeAssert.SequenceEqual([activation, activation, activation], recorder.Calls);

		// Act
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	// The delay of ducking media that paused just before must not act on the session a second time. In every mode, media that has played keeps the session
	// active when other media closes, so there is no deactivation then
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ClosingExclusiveMediaLowersOtherAppsForWaitingDuckingMediaOnlyOnceItPlays(bool hasJustPaused) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		if (hasJustPaused)
		{
			ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);
		}

		using var exclusive = CreateConnectedManager(AudioInterruptionMode.DoNotMix);
		ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
		var categoryCallCount = recorder.CategoryCalls.Count;

		// Act
		exclusive.Dispose();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([(playback, (AVAudioSessionCategoryOptions?)AVAudioSessionCategoryOptions.MixWithOthers)], recorder.CategoryCalls.Skip(categoryCallCount));
		AotSafeAssert.SequenceEqual(Enumerable.Repeat(deactivationNotifyingOthers, hasJustPaused ? 0 : 1), recorder.Deactivations);

		// Act
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);

		// Assert
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		AotSafeAssert.Equal(activation, recorder.Calls[^1]);
	});

	// Media that still plays gets the audio session back at once when exclusive media pauses, but not when ducking media does: that can be a loop
	[Fact]
	public Task OtherAppsStayLoweredNextToMixingMediaUntilTheDelayAfterTheDuckingMediaIsOver() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
		using var mixing = CreateConnectedManager(AudioInterruptionMode.MixWithOthers);
		ReportTimeControlStatus(mixing, AVPlayerTimeControlStatus.Playing);
		var callCount = recorder.Selectors.Count;

		// Act
		ReportTimeControlStatus(mixing, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();
		ReportTimeControlStatus(mixing, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Paused);

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);

		// Act
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:"], recorder.Selectors.Skip(callCount));
	});

	[Fact]
	public Task ClosingTheLastMediaElementWhileItDucksDeactivatesTheAudioSessionOnce() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		manager.Dispose();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);

		// Act
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task NewPlatformViewWhileDuckingEndsTheDucking() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		manager.CreatePlatformView();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// SpeechToText records with PlayAndRecord: the end of a clip mustn't stop the recording
	[Fact]
	public Task CategoryThatSomethingElseSetWhileDuckingSurvivesTheEnd() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(playAndRecord, session.Category.ToString());
		AotSafeAssert.Empty(recorder.Deactivations);
	});

	// A prompt, then SpeechToText, then the next prompt: it lowers no other app, and above all doesn't take the category away from a recording
	[Fact]
	public Task PlayingAgainAfterSomethingElseSetTheCategoryMakesNoAudioSessionCall() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
		var callCount = recorder.Selectors.Count;

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(playAndRecord, session.Category.ToString());
	});

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix, (AVAudioSessionCategoryOptions)0, 0)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, (AVAudioSessionCategoryOptions)0, 0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, AVAudioSessionCategoryOptions.MixWithOthers, 1)]
	public Task ChangingTheModeWhilePlayingReplacesDucking(AudioInterruptionMode newMode, AVAudioSessionCategoryOptions expectedOptions, int expectedDeactivationsOncePaused) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
		using var manager = CreateManager(mediaElement);
		manager.CreatePlatformView();
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		mediaElement.AudioInterruptionMode = newMode;
		manager.UpdateAudioInterruptionMode();

		// Assert
		Assert.Equal(expectedOptions, MixingAndDuckingOptions);
		AotSafeAssert.Empty(recorder.Deactivations);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual(Enumerable.Repeat(deactivationNotifyingOthers, expectedDeactivationsOncePaused), recorder.Deactivations);
	});

	[Fact]
	public Task ChangingBetweenMixWithOthersAndMutedDuckOthersLeavesTheCategoryOfTheAppInPlace() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
		mediaElement.ShouldMute = true;
		using var manager = CreateManager(mediaElement);
		manager.CreatePlatformView();
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
		var callCount = recorder.Selectors.Count;

		// Act
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
		manager.UpdateAudioInterruptionMode();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
		manager.UpdateAudioInterruptionMode();

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(playAndRecord, session.Category.ToString());
	});

	// The system refuses an activation during a phone call, for example, and AVPlayer can still activate the session itself
	[Fact]
	public Task RefusedActivationStillEndsWithADeactivationAndIsTriedAgain() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		recorder.NextActivationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Assert
		AotSafeAssert.SequenceEqual([activation, deactivationNotifyingOthers, activation], recorder.Calls);
		Assert.Single(Logs.Entries, static entry => entry.Level is LogLevel.Warning);
	});

	[Fact]
	public Task ClosingAfterARefusedActivationStillDeactivatesTheAudioSession() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		recorder.NextActivationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Act
		manager.Dispose();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	[Fact]
	public Task RefusedDeactivationIsLoggedAndTheNextPlaybackLowersOtherAppsAgain() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var deactivationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
		recorder.NextDeactivationError = deactivationError;

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		var warning = Assert.Single(Logs.Entries, static entry => entry.Level is LogLevel.Warning);
		Assert.Equal($"Failed to deactivate the audio session: {deactivationError.LocalizedDescription}", warning.Message);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

		// Assert
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		AotSafeAssert.Equal(activation, recorder.Calls[^1]);
	});

	// Both play at full volume then: the session still mixes, as it has since the MediaElement was created
	[Fact]
	public Task RefusedCategoryLeavesAMixingAudioSession() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		recorder.NextCategoryError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);

		// Act
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		AotSafeAssert.Empty(recorder.Calls);
		Assert.Single(Logs.Entries, static entry => entry.Level is LogLevel.Warning);
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StartDuringTheDeactivationPlaysOnceItIsOver(bool startsNatively)
	{
		// Arrange
		SetupApple();
		using var deactivationStarted = new ManualResetEventSlim();
		using var letTheDeactivationGo = new ManualResetEventSlim();
		bool? wasLetGo = null;
		var wasMadeOnTheMainThread = false;
		var recorder = await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			return AppleAudioSessionRecorder.Install();
		});

		try
		{
			recorder.ObserveDeactivation = () =>
			{
				wasMadeOnTheMainThread |= NSThread.IsMain;
				deactivationStarted.Set();
				var isLetGo = letTheDeactivationGo.Wait(TimeSpan.FromSeconds(10));
				wasLetGo ??= isLetGo;
			};
			var mediaElement = await CreateDuckingMediaElementAsync(longAudioResource);

			await HostAsync([mediaElement], async () =>
			{
				var player = GetNativePlayer(mediaElement);
				await PlayAsync(mediaElement);
				mediaElement.Pause();
				await WaitUntilAsync(() => deactivationStarted.IsSet, "The audio session was not deactivated.");
				var callCount = recorder.Selectors.Count;
				List<MediaElementState> states = [];
				mediaElement.StateChanged += (_, args) => states.Add(args.NewState);

				// Act
				if (startsNatively)
				{
					player.Play();
				}
				else
				{
					mediaElement.Play();
				}

				await Task.Delay(TimeSpan.FromMilliseconds(500));

				// Assert
				Assert.Equal(callCount, recorder.Selectors.Count);
				Assert.Equal(AVPlayerTimeControlStatus.Paused, player.TimeControlStatus);
				AotSafeAssert.DoesNotContain(MediaElementState.Playing, states);
				AotSafeAssert.DoesNotContain(MediaElementState.Buffering, states);

				// Act
				var secondsWhileHeld = player.CurrentTime.Seconds;
				letTheDeactivationGo.Set();

				// Assert
				await WaitUntilAsync(() => player.CurrentTime.Seconds > secondsWhileHeld + 0.3, "The media did not play after the deactivation.");
				AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:", "setCategory:withOptions:error:", "setActive:error:"], recorder.Selectors.Skip(callCount));
				AotSafeAssert.SequenceEqual(
					[AVAudioSessionCategoryOptions.MixWithOthers, mixingOptions],
					recorder.CategoryCalls.TakeLast(2).Select(static call => call.Options.GetValueOrDefault()));

				// Longer than the delay before the ducking ends
				await Task.Delay(TimeSpan.FromSeconds(1));
				Assert.Equal(mixingOptions, MixingAndDuckingOptions);
				AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
				AotSafeAssert.SequenceEqual([activation], recorder.Calls.TakeLast(1));
			});

			// Assert
			Assert.True(wasLetGo, "The main thread waited for the deactivation.");
			Assert.False(wasMadeOnTheMainThread);
		}
		finally
		{
			letTheDeactivationGo.Set();
			await InvokeOnMainThreadAsync(recorder.Dispose);
		}
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DuckOthers)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	public Task PlayDuringTheDeactivationStartsThePlayerOnceAfterwards(AudioInterruptionMode mode) => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		using var manager = await CreateManagerWithMediaAsync(mode);
		UseLoadedItem(manager);
		StartTheDeactivation(ducking, delayedActions);
		var callCount = recorder.Selectors.Count;
		var player = manager.NativePlayer;
		var recordingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };
		manager.NativePlayer = recordingPlayer;

		try
		{
			// Act
			manager.Play();
			manager.Play();

			// Assert
			AotSafeAssert.Empty(recordingPlayer.RatesSet);
			Assert.Equal(callCount, recorder.Selectors.Count);

			// Act
			delayedActions.FinishDeactivation();

			// Assert
			AotSafeAssert.SequenceEqual([1f], recordingPlayer.RatesSet);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	[Theory]
	[InlineData(Withdrawal.Pause)]
	[InlineData(Withdrawal.Stop)]
	[InlineData(Withdrawal.NewSource)]
	[InlineData(Withdrawal.NewAutoPlaySourceThatHasNotLoaded)]
	[InlineData(Withdrawal.Dispose)]
	[InlineData(Withdrawal.HeadphoneDisconnect)]
	public Task WithdrawnPlayDoesNotStartAfterTheDeactivation(Withdrawal withdrawal) => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		UseLoadedItem(manager);
		StartTheDeactivation(ducking, delayedActions);
		var activationCount = recorder.Calls.Count(static call => call.Active);
		var player = manager.NativePlayer;
		var recordingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused };
		manager.NativePlayer = recordingPlayer;

		try
		{
			manager.Play();

			// Act
			switch (withdrawal)
			{
				case Withdrawal.Pause:
					manager.Pause();
					break;
				case Withdrawal.Stop:
					manager.Stop();
					break;
				case Withdrawal.NewSource:
				case Withdrawal.NewAutoPlaySourceThatHasNotLoaded:
					mediaElement.ShouldAutoPlay = withdrawal is Withdrawal.NewAutoPlaySourceThatHasNotLoaded;
					mediaElement.Source = ResourceSource(AudioResource);
					await manager.UpdateSource();
					break;
				case Withdrawal.Dispose:
					manager.Dispose();
					break;
				case Withdrawal.HeadphoneDisconnect:
					await MediaManagerAudioInterruptionAppleTests.PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

					// The manager dispatches its pause to the main thread, so this runs only after it
					await TestDispatcher.Current.DispatchAsync(static () => { });
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(withdrawal), withdrawal, null);
			}

			delayedActions.FinishDeactivation();

			// Assert
			AotSafeAssert.Empty(recordingPlayer.RatesSet);
			Assert.Equal(activationCount, recorder.Calls.Count(static call => call.Active));
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	[Fact]
	public Task MediaElementsChangedDuringTheDeactivationUseTheAudioSessionOnlyAfterwards() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		StartTheDeactivation(ducking, delayedActions);
		var callCount = recorder.Selectors.Count;
		var categoryCallCount = recorder.CategoryCalls.Count;

		// Act
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
		using var audible = CreateManager(mediaElement);
		audible.CreatePlatformView();
		mediaElement.ShouldMute = true;
		audible.UpdateShouldMute();
		using var mixing = CreateConnectedManager(AudioInterruptionMode.MixWithOthers);
		ducking.Dispose();

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(1, SharedAudioSession.HolderCount);

		// Act
		delayedActions.FinishDeactivation();

		// Assert
		(string, AVAudioSessionCategoryOptions?) mixingPlayback = (playback, AVAudioSessionCategoryOptions.MixWithOthers);
		(string, AVAudioSessionCategoryOptions?) mutedPlayback = (ambient, 0);
		AotSafeAssert.SequenceEqual([mixingPlayback, mutedPlayback, mixingPlayback], recorder.CategoryCalls.Skip(categoryCallCount));
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(0, SharedAudioSession.HolderCount);
	});

	// The next page of an app: its media is created and started within the delay
	[Fact]
	public Task MediaThatPlaysRightAfterTheLastOneWasClosedKeepsOtherAppsLowered() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var closed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(closed, AVPlayerTimeControlStatus.Playing);
		closed.Dispose();
		var callCount = recorder.Selectors.Count;

		// Act
		using var next = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(next, AVPlayerTimeControlStatus.Playing);
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
	});

	[Fact]
	public Task MediaCreatedRightAfterTheLastOneWasClosedDoesNotKeepOtherAppsLowered() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var closed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(closed, AVPlayerTimeControlStatus.Playing);
		closed.Dispose();

		// Act
		using var next = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task CategoryThatSomethingElseSetRightAfterTheLastMediaElementClosedSurvives() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		using var neverPlayed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(ducking, AVPlayerTimeControlStatus.Playing);
		ducking.Dispose();
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

		// Act
		delayedActions.LetTheDelayPass();
		neverPlayed.Dispose();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);
		Assert.Equal(playAndRecord, session.Category.ToString());
		Assert.True(SharedAudioSession.IsDuckingOver);
	});

	// As in 17.0.0: a deactivation that came later could cut what the app starts right after the close
	[Fact]
	public Task ClosingAfterSomethingElseSetTheCategoryDeactivatesTheAudioSessionAtOnce() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var manager = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

		// Act
		manager.Dispose();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(playAndRecord, session.Category.ToString());
	});

	[Fact]
	public Task RefusedDeactivationStillStartsThePostponedMedia() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers);
		UseLoadedItem(manager);
		recorder.NextDeactivationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
		StartTheDeactivation(ducking, delayedActions);
		var player = manager.NativePlayer;
		var recordingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };
		manager.NativePlayer = recordingPlayer;

		try
		{
			manager.Play();

			// Act
			delayedActions.FinishDeactivation();

			// Assert
			Assert.Single(Logs.Entries, static entry => entry.Level is LogLevel.Warning);
			AotSafeAssert.SequenceEqual([1f], recordingPlayer.RatesSet);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	// Only a player without media can report that it plays then: a start with media is held back before
	[Fact]
	public Task PlaybackReportedDuringTheDeactivationUsesTheAudioSessionOnlyAfterwards() => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		using var withoutMedia = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		StartTheDeactivation(ducking, delayedActions);
		var callCount = recorder.Selectors.Count;

		// Act
		ReportTimeControlStatus(withoutMedia, AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate);

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);

		// Act
		delayedActions.FinishDeactivation();

		// Assert
		Assert.Single(recorder.Calls, static call => call.Active);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	// The pause that holds a native start back is reported during the deactivation too, and is outdated once the media plays
	[Fact]
	public Task PauseReportedDuringTheDeactivationDoesNotEndThePlaybackThatStartsAfterwards() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var ducking = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers);
		StartTheDeactivation(ducking, delayedActions);
		var player = manager.NativePlayer;
		Assert.NotNull(player);
		var playingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };
		manager.NativePlayer = playingPlayer;

		try
		{
			manager.Play();

			// The manager observes the real player
			Poke(manager, player, new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused }, "timeControlStatus");
			manager.NativePlayer = playingPlayer;

			// Act
			delayedActions.FinishDeactivation();
			delayedActions.LetTheDelayPass();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
			Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	// A paused media whose delay before the ducking ends is still pending, and that then gets a new source
	[Fact]
	public Task NextSourceDuringTheDelayMakesNoAudioSessionCall() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);

		// Act
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(AudioResource);
		await manager.UpdateSource();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([activation], recorder.Calls);
		Assert.NotNull(manager.NativePlayer);

		// Before iOS 26, the player is told to play only once the media has loaded
		Assert.Equal(!OperatingSystem.IsIOSVersionAtLeast(26), manager.NativePlayer.TimeControlStatus is AVPlayerTimeControlStatus.Paused);

		// Act
		manager.Pause();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// An early start would lower other apps' audio before there is media to play
	[Fact]
	public Task NextSourceAfterTheDelayIsNotStartedBeforeItHasLoaded() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();

		// Act
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(AudioResource);
		await manager.UpdateSource();

		// Assert
		Assert.NotNull(manager.NativePlayer);
		Assert.Equal(0f, manager.NativePlayer.Rate);
		AotSafeAssert.SequenceEqual([activation], recorder.Calls.Where(static call => call.Active));
	});

	// The paused media still holds the session, so nothing deactivated it. Creating the next MediaElement writes a mixing category over the recording's
	[Fact]
	public Task NewMediaElementAfterSomethingElseTookTheSessionDoesNotStartBeforeItsMediaHasLoaded() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var paused = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Paused);
		AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
		delayedActions.LetTheDelayPass();
		var mediaElement = CreateMediaElement();
		mediaElement.ShouldAutoPlay = true;

		// Act
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);

		// Assert
		Assert.NotNull(manager.NativePlayer);
		Assert.Equal(0f, manager.NativePlayer.Rate);
		AotSafeAssert.SequenceEqual([activation], recorder.Calls.Where(static call => call.Active));
		Assert.Equal(playback, AVAudioSession.SharedInstance().Category.ToString());
		AotSafeAssert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	[Fact]
	public Task NextSourceWhileSomethingElseHasTheSessionIsNotStartedBeforeItHasLoaded() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
		delayedActions.LetTheDelayPass();

		// Act
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(AudioResource);
		await manager.UpdateSource();

		// Assert
		Assert.NotNull(manager.NativePlayer);
		Assert.Equal(0f, manager.NativePlayer.Rate);
		AotSafeAssert.SequenceEqual([activation], recorder.Calls.Where(static call => call.Active));
	});

	// A Speed of 0 pauses the media, and Play() would start it at the default rate
	[Fact]
	public Task NextSourceAtASpeedOfZeroIsNotStartedEarly() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);

		// Act
		mediaElement.Speed = 0;
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(AudioResource);
		await manager.UpdateSource();

		// Assert
		Assert.NotNull(manager.NativePlayer);
		Assert.Equal(0f, manager.NativePlayer.Rate);

		// Act
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
	});

	// AVPlayer keeps its rate when its media is replaced
	[Fact]
	public Task NextSourceOfPlayingMediaIsNotToldToPlayAgain() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var player = manager.NativePlayer;
		var recordingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };
		manager.NativePlayer = recordingPlayer;

		try
		{
			// Act
			mediaElement.ShouldAutoPlay = true;
			mediaElement.Source = ResourceSource(AudioResource);
			await manager.UpdateSource();

			// Assert
			AotSafeAssert.Empty(recordingPlayer.RatesSet);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	[Fact]
	public Task NextSourceAfterAFailedOneKeepsOtherAppsLowered() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		var player = manager.NativePlayer;
		manager.NativePlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate };
		using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { StatusOverride = AVPlayerItemStatus.Failed };

		try
		{
			await manager.RunItemStatusHandler(item, CancellationToken.None);
		}
		finally
		{
			manager.NativePlayer = player;
		}

		// Act
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(AudioResource);
		await manager.UpdateSource();
		delayedActions.LetTheDelayPass();

		// Assert
		AotSafeAssert.Empty(recorder.Deactivations);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);
	});

	// The next page's video, or a playlist's next clip: the session ducks until a deactivation, however long that media plays
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task MixingMediaThatStartsRightAfterTheDuckingMediaWasClosedEndsTheDuckingFirst(bool startsNatively) => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var closed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(closed, AVPlayerTimeControlStatus.Playing);
		closed.Dispose();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.MixWithOthers);
		UseLoadedItem(manager);
		delayedActions.HoldsDeactivation = true;
		var player = manager.NativePlayer;
		Assert.NotNull(player);
		var recordingPlayer = new AppleFakeAVPlayer { StatusOverride = AVPlayerStatus.ReadyToPlay, TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };

		try
		{
			// Act
			StartMedia(manager, player, recordingPlayer, startsNatively);

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
			AotSafeAssert.Empty(recordingPlayer.RatesSet);

			// Act
			delayedActions.FinishDeactivation();
			delayedActions.LetTheDelayPass();

			// Assert
			AotSafeAssert.SequenceEqual([1f], recordingPlayer.RatesSet);
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
			AotSafeAssert.SequenceEqual([activation], recorder.Calls.TakeLast(1));
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task DuckingMediaThatStartsRightAfterTheDuckingMediaWasClosedDoesNotEndTheDucking(bool startsNatively) => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		using var closed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(closed, AVPlayerTimeControlStatus.Playing);
		closed.Dispose();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers);
		UseLoadedItem(manager);
		var player = manager.NativePlayer;
		Assert.NotNull(player);
		var recordingPlayer = new AppleFakeAVPlayer { StatusOverride = AVPlayerStatus.ReadyToPlay, TimeControlStatusOverride = AVPlayerTimeControlStatus.Playing };

		try
		{
			// Act
			StartMedia(manager, player, recordingPlayer, startsNatively);
			delayedActions.LetTheDelayPass();

			// Assert
			AotSafeAssert.Empty(recorder.Deactivations);
			Assert.Equal(0, recordingPlayer.PauseCount);
			Assert.Equal(mixingOptions, MixingAndDuckingOptions);
		}
		finally
		{
			manager.NativePlayer = player;
		}
	});

	// A playlist that mutes its next clip in MediaEnded: a local file loads within the delay
	[Fact]
	public Task MutedNextSourceThatLoadsWithinTheDelayEndsTheDuckingBeforeItPlays() => RunWithRecordedAudioSessionAsync(async (recorder, delayedActions) =>
	{
		// Arrange
		var mediaElement = CreateMediaElement();
		using var manager = await CreateManagerWithMediaAsync(AudioInterruptionMode.DuckOthers, mediaElement);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.HoldsDeactivation = true;

		// Act
		mediaElement.ShouldMute = true;
		manager.UpdateShouldMute();
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = ResourceSource(longAudioResource);
		await manager.UpdateSource();

		// Assert
		await WaitUntilAsync(() => recorder.Deactivations.Any(), "The ducking did not end before the muted media played.");
		Assert.NotNull(manager.NativePlayer);
		Assert.Equal(0f, manager.NativePlayer.Rate);

		// Act
		delayedActions.FinishDeactivation();
		delayedActions.LetTheDelayPass();

		// Assert
		Assert.Equal(1f, manager.NativePlayer.Rate);
		AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, MixingAndDuckingOptions);
	});

	// A muted background video next to DuckOthers clips that are shown one after another: other apps' audio mustn't come up and go down in between
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ClosingDuckingMediaNextToMixingMediaThatPlaysKeepsOtherAppsLoweredUntilTheDelayIsOver(bool doesNextDuckingMediaPlay) => RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
	{
		// Arrange
		using var mixing = CreateConnectedManager(AudioInterruptionMode.MixWithOthers);
		using var closed = CreateConnectedManager(AudioInterruptionMode.DuckOthers);
		ReportTimeControlStatus(mixing, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(closed, AVPlayerTimeControlStatus.Playing);
		var callCount = recorder.Selectors.Count;
		var categoryCallCount = recorder.CategoryCalls.Count;

		// Act
		closed.Dispose();

		// Assert
		Assert.Equal(callCount, recorder.Selectors.Count);
		Assert.Equal(mixingOptions, MixingAndDuckingOptions);

		// Act
		using var next = doesNextDuckingMediaPlay ? CreateConnectedManager(AudioInterruptionMode.DuckOthers) : null;
		if (next is not null)
		{
			ReportTimeControlStatus(next, AVPlayerTimeControlStatus.Playing);
		}

		delayedActions.LetTheDelayPass();

		// Assert
		(string, AVAudioSessionCategoryOptions?)[] expectedCategoryCalls = doesNextDuckingMediaPlay ? [] : [(playback, AVAudioSessionCategoryOptions.MixWithOthers)];
		AotSafeAssert.SequenceEqual(expectedCategoryCalls, recorder.CategoryCalls.Skip(categoryCallCount));
		Assert.Equal(callCount + expectedCategoryCalls.Length, recorder.Selectors.Count);
		AotSafeAssert.Empty(recorder.Deactivations);
	});

	[Fact]
	public async Task HeadphoneDisconnectPausesTheMediaAndEndsTheDucking()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			await MediaManagerAudioInterruptionAppleTests.PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task PausingALoopingMediaAtItsLoopPointEndsTheDucking()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(shortToneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			BlockMainThreadUntilTheEnd(GetNativePlayer(mediaElement));

			// Act
			mediaElement.Pause();

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// The recorder keeps the real session inactive, so this is the only test in which the system itself can refuse a call
	[Fact]
	public async Task RealAudioSessionAcceptsEveryCallFromPlayToTheEndOfTheDucking()
	{
		// Arrange
		await InvokeOnMainThreadAsync(ResetAudioSession);
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Act
			await PlayAsync(mediaElement);

			// Assert
			await WaitUntilAsync(() => MixingAndDuckingOptions == mixingOptions, "The audio session does not duck.");

			// Act
			mediaElement.Pause();

			// Assert
			await WaitUntilAsync(() => MixingAndDuckingOptions == AVAudioSessionCategoryOptions.MixWithOthers, "The audio session still ducks.");
			Assert.DoesNotContain(Logs.Entries, static entry => entry.Message.Contains("audio session", StringComparison.Ordinal));
		});
	}

	private async partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync() => await InvokeOnMainThreadAsync(() =>
	{
		AssertNoManagerHoldsTheAudioSession();
		ResetAudioSession();
		return new AudioSessionObserver(AppleAudioSessionRecorder.Install());
	});

	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest)
	{
		SetupApple();
		return HostAsync(mediaElements, runTest);
	}

	private static partial bool IsPlayingNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).TimeControlStatus is AVPlayerTimeControlStatus.Playing;

	private static partial void PlayNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).Play();

	private static partial void PauseNatively(MediaElement mediaElement) => GetNativePlayer(mediaElement).Pause();

	static AVPlayer GetNativePlayer(MediaElement mediaElement) =>
		Assert.IsType<AppleMediaElementHandler>(mediaElement.Handler).Manager?.NativePlayer ?? throw new InvalidOperationException("The MediaElement has no AVPlayer.");

	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	AppleMediaManager CreateConnectedManager(AudioInterruptionMode mode, bool shouldMute = false)
	{
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = mode;
		mediaElement.ShouldMute = shouldMute;
		var manager = CreateManager(mediaElement);
		manager.CreatePlatformView();
		return manager;
	}

	// The media has loaded no further than its item: nothing here yields to the main queue
	async Task<AppleMediaManager> CreateManagerWithMediaAsync(AudioInterruptionMode mode, MediaElement? mediaElement = null)
	{
		mediaElement ??= CreateMediaElement();
		mediaElement.AudioInterruptionMode = mode;
		mediaElement.Source = ResourceSource(longAudioResource);
		var manager = CreateManager(mediaElement);
		manager.CreatePlatformView();
		await manager.UpdateSource();
		return manager;
	}

	// A native start is the video's own play button: the player starts by itself and the manager only observes it
	static void StartMedia(AppleMediaManager manager, AVPlayer realPlayer, AppleFakeAVPlayer recordingPlayer, bool startsNatively)
	{
		if (startsNatively)
		{
			Poke(manager, realPlayer, recordingPlayer, "timeControlStatus");
			manager.NativePlayer = recordingPlayer;
		}
		else
		{
			manager.NativePlayer = recordingPlayer;
			manager.Play();
		}
	}

	// Lowers other apps with this manager, and leaves the deactivation at the end of the ducking unfinished
	static void StartTheDeactivation(AppleMediaManager manager, AppleDelayedActions delayedActions)
	{
		delayedActions.HoldsDeactivation = true;
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
		ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
		delayedActions.LetTheDelayPass();
	}

	Task RunWithRecordedAudioSessionAsync(Action<AppleAudioSessionRecorder, AppleDelayedActions> runTest) =>
		RunWithRecordedAudioSessionAsync((recorder, delayedActions) =>
		{
			runTest(recorder, delayedActions);
			return Task.CompletedTask;
		});

	async Task RunWithRecordedAudioSessionAsync(Func<AppleAudioSessionRecorder, AppleDelayedActions, Task> runTest)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var delayedActions = new AppleDelayedActions();
			await runTest(recorder, delayedActions);
		});
	}

	sealed class AudioSessionObserver(AppleAudioSessionRecorder recorder) : IOtherAppsAudioObserver
	{
		int deactivationCountWhenLowered;

		static bool HasDuckOthers => AVAudioSession.SharedInstance().CategoryOptions.HasFlag(AVAudioSessionCategoryOptions.DuckOthers);

		bool IsLowered => HasDuckOthers && recorder.Calls.LastOrDefault().Active;

		int DeactivationCountSinceLowered => recorder.Deactivations.Count() - deactivationCountWhenLowered;

		public async Task WaitUntilLoweredAsync()
		{
			await WaitUntilAsync(() => IsLowered, () => $"The audio session does not duck: {Describe()}.", timeout: 8000);
			deactivationCountWhenLowered = recorder.Deactivations.Count();
			AssertNeverInterruptedOtherApps();
		}

		public async Task WaitUntilRestoredAsync(bool isMediaStillPlaying)
		{
			await WaitUntilAsync(() => !HasDuckOthers && (isMediaStillPlaying || DeactivationCountSinceLowered > 0), () => $"The ducking did not end: {Describe()}.", timeout: 8000);

			Assert.Equal(isMediaStillPlaying ? 0 : 1, DeactivationCountSinceLowered);
			Assert.True(recorder.Deactivations.All(static call => call == deactivationNotifyingOthers), $"Other apps were not notified: {Describe()}.");
			AssertNeverInterruptedOtherApps();
		}

		public async Task AssertStaysLoweredAsync(TimeSpan duration)
		{
			Assert.True(IsLowered, $"The audio session does not duck: {Describe()}.");
			var categoryCallCount = recorder.CategoryCalls.Count;
			var deactivationCount = recorder.Deactivations.Count();

			await Task.Delay(duration);

			Assert.True(IsLowered, $"The audio session stopped ducking: {Describe()}.");
			Assert.Equal(deactivationCount, recorder.Deactivations.Count());
			Assert.True(recorder.CategoryCalls.Skip(categoryCallCount).All(static call => call.Options?.HasFlag(AVAudioSessionCategoryOptions.DuckOthers) is true), $"The ducking was interrupted: {Describe()}.");
		}

		public async Task AssertStaysRestoredAsync(TimeSpan duration)
		{
			var categoryCallCount = recorder.CategoryCalls.Count;
			var activationCallCount = recorder.Calls.Count;

			await Task.Delay(duration);

			Assert.True(!HasDuckOthers && recorder.CategoryCalls.Count == categoryCallCount && recorder.Calls.Count == activationCallCount, $"The audio session changed after the ducking: {Describe()}.");
		}

		public async Task AssertStaysUntouchedAsync(TimeSpan duration)
		{
			await Task.Delay(duration);

			AotSafeAssert.NotEmpty(recorder.CategoryCalls);
			Assert.True(recorder.CategoryCalls.All(static call => call.Options is AVAudioSessionCategoryOptions.MixWithOthers), $"The audio session did more than mix: {Describe()}.");
		}

		public async ValueTask DisposeAsync() => await InvokeOnMainThreadAsync(recorder.Dispose);

		// Every category that MediaElement sets in this mode mixes, so no activation can stop another app
		void AssertNeverInterruptedOtherApps() =>
			Assert.True(recorder.CategoryCalls.All(static call => call.Options?.HasFlag(AVAudioSessionCategoryOptions.MixWithOthers) is true), $"The audio session did not mix: {Describe()}.");

		string Describe() =>
			$"options {AVAudioSession.SharedInstance().CategoryOptions}; categories {string.Join(", ", recorder.CategoryCalls.Select(static call => $"{call.Category} {call.Options}"))}; active {string.Join(", ", recorder.Calls.Select(static call => $"{call.Active} {call.Options}"))}";
	}
}