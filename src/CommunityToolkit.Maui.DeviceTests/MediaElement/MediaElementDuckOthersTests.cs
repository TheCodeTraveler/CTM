using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// DuckOthers promises the same on every platform, so these tests run on every platform. The platform files read what the operating system was
// told or reports about other apps' audio, and the state of the platform's own player: never a ducking flag or count of the toolkit.
[Category(TestCategory.MediaElementDuckOthers)]
[Collection(TestCollections.DisableParallelization)]
public partial class MediaElementDuckOthersTests :
#if ANDROID
	MediaElementAndroidTestBase
#elif WINDOWS
	WinMediaTestBase
#else
	AppleMediaElementTestBase
#endif
{
	const string toneResource = "exoplayer/tone.wav"; // 3 s
	const string shortToneResource = "exoplayer/tone_short.wav"; // 0.6 s
	const string corruptResource = "mediaplayer/corrupt.mp4";

	// Audible for MediaElement, and too quiet to hide the other app from a meter that measures the whole playback device
	const double quietVolume = 0.02;

	// A Windows player can take more than 8 s to open its first media
	const int playerTimeout = 20000;

	static readonly TimeSpan untouchedDuration = TimeSpan.FromSeconds(1.5);

	public enum EndOfDucking { Pause, Stop, EndOfTheMedia, Failure, NoSource, Mute, VolumeZero, MixWithOthers, DisconnectedHandler }

	public enum SilentStart { NotPlayed, Muted, VolumeZero }

	/// <summary>
	/// What the operating system does to another app's audio. The waits and assertions are called on the UI thread, which they must not block;
	/// <see cref="IAsyncDisposable.DisposeAsync"/> is called off it.
	/// </summary>
	interface IOtherAppsAudioObserver : IAsyncDisposable
	{
		/// <summary>
		/// Waits until other apps' audio is lowered, and fails after 8 s.
		/// Android: the second focus holder's last change is <c>LossTransientCanDuck</c>, and it never saw <c>Loss</c> or <c>LossTransient</c>.
		/// iOS and Mac Catalyst: the audio session has the <c>DuckOthers</c> option, and the last activation call was "on".
		/// Windows: the playback device's peak of the second process is below half.
		/// </summary>
		Task WaitUntilLoweredAsync();

		/// <summary>
		/// Waits until other apps' audio is back, and fails after 8 s.
		/// Android: the focus holder's last change is <c>Gain</c>.
		/// iOS and Mac Catalyst: the <c>DuckOthers</c> option is gone. Unless <paramref name="isMediaStillPlaying"/>, the session was also
		/// deactivated once with <c>NotifyOthersOnDeactivation</c> since it was last lowered.
		/// Windows: the peak is above 80 %.
		/// </summary>
		Task WaitUntilRestoredAsync(bool isMediaStillPlaying);

		/// <summary>
		/// Asserts that other apps' audio is lowered and stays so, without a break, for <paramref name="duration"/>.
		/// Android: no further focus change. iOS and Mac Catalyst: the option stays and no deactivation is recorded.
		/// Windows: the peak stays below half.
		/// </summary>
		Task AssertStaysLoweredAsync(TimeSpan duration);

		/// <summary>
		/// Asserts that other apps' audio has been neither lowered nor stopped since the observer started, and watches for
		/// <paramref name="duration"/> longer.
		/// Android: no focus change at all. iOS and Mac Catalyst: never the <c>DuckOthers</c> option, and no activation of a session without
		/// <c>MixWithOthers</c>. Windows: the peak stays above 80 %.
		/// </summary>
		Task AssertStaysUntouchedAsync(TimeSpan duration);
	}

	[Theory]
	[InlineData(EndOfDucking.Pause)]
	[InlineData(EndOfDucking.Stop)]
	[InlineData(EndOfDucking.EndOfTheMedia)]
	[InlineData(EndOfDucking.Failure)]
	[InlineData(EndOfDucking.NoSource)]
	[InlineData(EndOfDucking.Mute)]
	[InlineData(EndOfDucking.VolumeZero)]
	[InlineData(EndOfDucking.MixWithOthers)]
	[InlineData(EndOfDucking.DisconnectedHandler)]
	public async Task OtherAppsAreLoweredWhileTheMediaPlaysAndComeBackAfterwards(EndOfDucking end)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element =>
		{
			element.ShouldLoopPlayback = end is not EndOfDucking.EndOfTheMedia;

			// A new source plays only with ShouldAutoPlay: without it, the change of source would end the ducking before the failure could
			element.ShouldAutoPlay = end is EndOfDucking.Failure;
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Act
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			await EndDuckingAsync(mediaElement, end);

			// Assert
			var isMediaStillPlaying = end is EndOfDucking.Mute or EndOfDucking.VolumeZero or EndOfDucking.MixWithOthers;
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying);
			if (isMediaStillPlaying)
			{
				await WaitUntilPlayingAsync(mediaElement);
			}
		});
	}

	[Theory]
	[InlineData(SilentStart.NotPlayed)]
	[InlineData(SilentStart.Muted)]
	[InlineData(SilentStart.VolumeZero)]
	public async Task OtherAppsAreLeftAloneUntilTheMediaCanBeHeard(SilentStart start)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element =>
		{
			element.ShouldMute = start is SilentStart.Muted;
			element.Volume = start is SilentStart.VolumeZero ? 0 : quietVolume;
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Act
			await WaitUntilOpenedAsync(mediaElement);
			if (start is not SilentStart.NotPlayed)
			{
				await PlayAsync(mediaElement);
			}

			// Assert
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);

			// Act
			switch (start)
			{
				case SilentStart.NotPlayed:
					await PlayAsync(mediaElement);
					break;
				case SilentStart.Muted:
					mediaElement.ShouldMute = false;
					break;
				case SilentStart.VolumeZero:
					mediaElement.Volume = quietVolume;
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(start), start, null);
			}

			// Assert
			// Media that lost its volume is too loud for the Windows meter to show that the other app was lowered
			Assert.Equal(quietVolume, mediaElement.Volume, 3);
			await otherAppsAudio.WaitUntilLoweredAsync();
		});
	}

	[Fact]
	public async Task PlayingAgainLowersOtherAppsAgain()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			mediaElement.Pause();
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);

			// Act
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();
		});
	}

	[Fact]
	public async Task LoopingMediaKeepsOtherAppsLowered()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(shortToneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Act
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(3));
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReplacingThePlayingSourceLowersOtherAppsOnlyIfTheNewMediaPlays(bool shouldAutoPlay)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element => element.ShouldAutoPlay = shouldAutoPlay);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Windows brings other apps' audio back while a source opens. Asserting there that it stays lowered waits for a measurement with sound
			var staysLoweredTask = shouldAutoPlay && !OperatingSystem.IsWindows()
				? otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(3))
				: Task.CompletedTask;

			// Act
			mediaElement.Source = MediaSource.FromResource(shortToneResource);

			// Assert
			await WaitUntilShortToneOpenedAsync(mediaElement);
			if (shouldAutoPlay)
			{
				await WaitUntilPlayingAsync(mediaElement);
				await staysLoweredTask;

				// Windows keeps other apps' audio low for a moment after the old stream closed, which the next wait would take for the new lowering
				if (OperatingSystem.IsWindows())
				{
					await Task.Delay(TimeSpan.FromSeconds(2));
				}

				await otherAppsAudio.WaitUntilLoweredAsync();
				await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(1));

				// Act
				mediaElement.Pause();
			}

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
			Assert.False(IsPlayingNatively(mediaElement));
		});
	}

	[Fact]
	public async Task OtherAppsComeBackWithTheLastMediaElementThatDucks()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var firstMediaElement = await CreateDuckingMediaElementAsync(toneResource);
		var secondMediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([firstMediaElement, secondMediaElement], async () =>
		{
			await PlayAsync(firstMediaElement);
			await PlayAsync(secondMediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// A pause that the second element causes can reach the first one after Play() returned
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(1));
			await WaitUntilPlayingAsync(firstMediaElement);

			// Act
			firstMediaElement.Pause();

			// Assert
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(2));

			// Act
			secondMediaElement.Pause();

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	[Fact]
	public async Task PlayingAndPausingWithTheNativePlayerLowersAndRestoresOtherApps()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await WaitUntilOpenedAsync(mediaElement);

			// Act
			PlayNatively(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			PauseNatively(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	[Fact]
	public async Task MixWithOthersLeavesOtherAppsAloneUntilDuckOthersIsSet()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, static element => element.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers);

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Act
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();
		});
	}

	static Task<MediaElement> CreateDuckingMediaElementAsync(string resource, Action<MediaElement>? configure = null) =>
		InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = new MediaElement
			{
				AudioInterruptionMode = AudioInterruptionMode.DuckOthers,
				HeightRequest = 100,
				ShouldLoopPlayback = true,
				Source = MediaSource.FromResource(resource),
				Volume = quietVolume,
				WidthRequest = 200,
			};
			configure?.Invoke(mediaElement);
			return mediaElement;
		});

	static Task PlayAsync(MediaElement mediaElement)
	{
		mediaElement.Play();
		return WaitUntilPlayingAsync(mediaElement);
	}

	static Task WaitUntilPlayingAsync(MediaElement mediaElement) =>
		AssertionExtensions.AssertEventually(() => IsPlayingNatively(mediaElement), playerTimeout, 25, "The platform's player did not play.");

	static Task WaitUntilOpenedAsync(MediaElement mediaElement) =>
		AssertionExtensions.AssertEventually(() => mediaElement.Duration > TimeSpan.Zero, playerTimeout, 25, "The media did not open.");

	// tone.wav lasts 3 s, so a duration below 1 s tells that tone_short.wav took its place
	static Task WaitUntilShortToneOpenedAsync(MediaElement mediaElement) =>
		AssertionExtensions.AssertEventually(() => mediaElement.Duration > TimeSpan.Zero && mediaElement.Duration < TimeSpan.FromSeconds(1), playerTimeout, 25, "The new media did not open.");

	static async Task EndDuckingAsync(MediaElement mediaElement, EndOfDucking end)
	{
		switch (end)
		{
			case EndOfDucking.Pause:
				mediaElement.Pause();
				break;
			case EndOfDucking.Stop:
				mediaElement.Stop();
				break;
			case EndOfDucking.EndOfTheMedia:
				break;
			case EndOfDucking.Failure:
				await LoadFailingSourceAsync(mediaElement);
				break;
			case EndOfDucking.NoSource:
				mediaElement.Source = null;
				break;
			case EndOfDucking.Mute:
				mediaElement.ShouldMute = true;
				break;
			case EndOfDucking.VolumeZero:
				mediaElement.Volume = 0;
				break;
			case EndOfDucking.MixWithOthers:
				mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
				break;
			case EndOfDucking.DisconnectedHandler:
				mediaElement.Handler?.DisconnectHandler();
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(end), end, null);
		}
	}

	// Returns once MediaFailed was raised, so that the observer is not asked while the new source is still loading
	static async Task LoadFailingSourceAsync(MediaElement mediaElement)
	{
		var mediaFailedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnMediaFailed(object? sender, MediaFailedEventArgs e) => mediaFailedSource.TrySetResult();

		mediaElement.MediaFailed += OnMediaFailed;
		try
		{
			mediaElement.Source = MediaSource.FromResource(corruptResource);
			await mediaFailedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(playerTimeout));
		}
		finally
		{
			mediaElement.MediaFailed -= OnMediaFailed;
		}
	}

	/// <summary>
	/// Starts watching what the system does to another app's audio. Every test calls it first, off the UI thread and before a MediaElement is
	/// connected, and disposes the observer after the elements were disconnected. Skip here when this machine can't observe it.
	/// Android: a second audio-focus holder with <c>AUDIOFOCUS_GAIN</c>.
	/// iOS and Mac Catalyst: <c>AppleAudioSessionRecorder</c>, after moving the session to <c>SoloAmbient</c>, which no mode uses; set it back to
	/// <c>Playback</c> on dispose.
	/// Windows: require <c>DeviceTestCapabilities.MediaPlayback</c> and <c>DeviceTestCapabilities.AudioDucking</c>, then start a second process
	/// that plays a tone and read its peak on the playback device.
	/// </summary>
	private partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync();

	/// <summary>
	/// Builds the test's MauiApp with MediaElement (nothing may use MauiContext before it), hosts every element in one page of the runner's window,
	/// waits until they are loaded and runs <paramref name="runTest"/> on the UI thread. Disconnects their handlers and disposes them afterwards,
	/// also when <paramref name="runTest"/> fails.
	/// </summary>
	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest);

	/// <summary>
	/// Whether the platform's own player plays: <c>IExoPlayer.IsPlaying</c>, <c>AVPlayer.TimeControlStatus</c> or
	/// <c>MediaPlayer.PlaybackSession.PlaybackState</c>. Called on the UI thread.
	/// </summary>
	private static partial bool IsPlayingNatively(MediaElement mediaElement);

	/// <summary>
	/// Calls Play on the platform's own player, bypassing MediaElement, as the lock screen, the media notification and the native controls do.
	/// Called on the UI thread after the media opened.
	/// </summary>
	private static partial void PlayNatively(MediaElement mediaElement);

	/// <summary>
	/// The counterpart of <see cref="PlayNatively"/>.
	/// </summary>
	private static partial void PauseNatively(MediaElement mediaElement);
}