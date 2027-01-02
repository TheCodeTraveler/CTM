// MediaElement doesn't lower other apps' audio on Windows, so there is no lowering to test there
#if !WINDOWS
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// DuckOthers lowers other apps' audio on iOS and Android. Mac Catalyst runs the same tests because it makes the same audio session calls, although
// macOS doesn't lower other apps for them. The platform files read what the operating system was told or reports about other apps' audio, and the
// state of the platform's own player: never a ducking flag or count of the toolkit.
[Collection(TestCollections.DisableParallelization)]
public partial class MediaElementDuckOthersTests :
#if ANDROID
	MediaElementAndroidTestBase
#else
	AppleMediaElementTestBase
#endif
{
	const string toneResource = "exoplayer/tone.wav"; // 3 s
	const string shortToneResource = "exoplayer/tone_short.wav"; // 0.6 s
	const string corruptResource = "mediaplayer/corrupt.mp4";

	// Audible for MediaElement, without being loud
	const double quietVolume = 0.02;

	const int playerTimeout = 20000;

	static readonly TimeSpan untouchedDuration = TimeSpan.FromSeconds(1.5);

	public enum EndOfDucking { Pause, Stop, EndOfTheMedia, Failure, NoSource, Mute, VolumeZero, MixWithOthers, DisconnectedHandler }

	public enum SilentStart { NotPlayed, Muted, VolumeZero }

	public enum InsteadOfTheNextMedia { Pause, Stop, NoSource, SourceWithoutUri, NoAutoPlay, Failure, DisconnectedHandler }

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
		/// </summary>
		Task WaitUntilLoweredAsync();

		/// <summary>
		/// Waits until other apps' audio is back, and fails after 8 s.
		/// Android: the focus holder's last change is <c>Gain</c>.
		/// iOS and Mac Catalyst: the <c>DuckOthers</c> option is gone. Unless <paramref name="isMediaStillPlaying"/>, the session was also
		/// deactivated once with <c>NotifyOthersOnDeactivation</c> since it was last lowered.
		/// </summary>
		Task WaitUntilRestoredAsync(bool isMediaStillPlaying);

		/// <summary>
		/// Asserts that other apps' audio is lowered and stays so, without a break, for <paramref name="duration"/>.
		/// Android: no further focus change. iOS and Mac Catalyst: the option stays and no deactivation is recorded.
		/// </summary>
		Task AssertStaysLoweredAsync(TimeSpan duration);

		/// <summary>
		/// Asserts that other apps' audio has been neither lowered nor stopped since the observer started, and watches for
		/// <paramref name="duration"/> longer.
		/// Android: no focus change at all. iOS and Mac Catalyst: never the <c>DuckOthers</c> option, and no activation of a session without
		/// <c>MixWithOthers</c>.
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

	[Fact]
	public async Task SeekingKeepsOtherAppsLowered()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			var staysLoweredTask = otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(2));

			// Act
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1)).WaitAsync(TimeSpan.FromMilliseconds(playerTimeout));

			// Assert
			await staysLoweredTask;
			await WaitUntilPlayingAsync(mediaElement);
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

			var staysLoweredTask = shouldAutoPlay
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

	// A playlist that sets the next clip in MediaEnded: the ended player is paused until that clip has loaded
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task NextSourceSetInMediaEndedKeepsOtherAppsLoweredWhileItLoads(bool shouldAutoPlay)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(shortToneResource, element =>
		{
			element.ShouldAutoPlay = shouldAutoPlay;
			element.ShouldLoopPlayback = false;
		});
		var nextMediaSetTask = SetNextMediaWhenEndedAsync(mediaElement, () =>
		{
			mediaElement.ShouldLoopPlayback = true;
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.ArtworkUri);
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
			if (!shouldAutoPlay)
			{
				mediaElement.Play();
			}
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			// Not PlayAsync: it waits until the media plays, and this clip can be over by then
			if (!shouldAutoPlay)
			{
				mediaElement.Play();
			}

			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			await nextMediaSetTask;

			// Assert
			var staysLoweredTask = otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(5));
			await Task.Delay(TimeSpan.FromSeconds(3.5));

			// Act
			server.Release();

			// Assert
			await WaitUntilPlayingAsync(mediaElement);
			await staysLoweredTask;

			// Act
			mediaElement.Pause();

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// Android's player buffers only without artwork: the next media is handed to it once its artwork has loaded
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task ReplacingThePlayingSourceKeepsOtherAppsLoweredWhileTheNewMediaLoads(bool shouldAutoPlay, bool hasArtwork)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element => element.ShouldAutoPlay = shouldAutoPlay);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			if (hasArtwork)
			{
				mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.ArtworkUri);
			}

			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
			if (!shouldAutoPlay)
			{
				mediaElement.Play();
			}

			// Assert
			var staysLoweredTask = otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(4));
			await Task.Delay(TimeSpan.FromSeconds(2));
#if ANDROID
			if (!hasArtwork)
			{
				AotSafeAssert.Equal(MediaElementState.Buffering, mediaElement.CurrentState);
			}
#endif

			// Act
			server.Release();

			// Assert
			await WaitUntilShortToneOpenedAsync(mediaElement);
			await WaitUntilPlayingAsync(mediaElement);
			await staysLoweredTask;
		});
	}

	// The next clip keeps other apps' audio lowered until something says that it isn't going to play
	[Theory]
	[InlineData(InsteadOfTheNextMedia.Pause)]
	[InlineData(InsteadOfTheNextMedia.Stop)]
	[InlineData(InsteadOfTheNextMedia.NoSource)]
	[InlineData(InsteadOfTheNextMedia.SourceWithoutUri)]
	[InlineData(InsteadOfTheNextMedia.NoAutoPlay)]
	[InlineData(InsteadOfTheNextMedia.Failure)]
	[InlineData(InsteadOfTheNextMedia.DisconnectedHandler)]
	public async Task OtherAppsComeBackWhenTheNextMediaDoesNotPlay(InsteadOfTheNextMedia instead)
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(shortToneResource, static element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = false;
		});
		var nextMediaSetTask = SetNextMediaWhenEndedAsync(mediaElement, () =>
		{
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.ArtworkUri);
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			await otherAppsAudio.WaitUntilLoweredAsync();
			await nextMediaSetTask;

			// Longer than the delay before the ducking ends on iOS
			await otherAppsAudio.AssertStaysLoweredAsync(TimeSpan.FromSeconds(1));

			// Act
			switch (instead)
			{
				case InsteadOfTheNextMedia.Pause:
					mediaElement.Pause();
					break;
				case InsteadOfTheNextMedia.Stop:
					mediaElement.Stop();
					break;
				case InsteadOfTheNextMedia.NoSource:
					mediaElement.Source = null;
					break;
				case InsteadOfTheNextMedia.SourceWithoutUri:
					mediaElement.Source = new UriMediaSource();
					break;
				case InsteadOfTheNextMedia.NoAutoPlay:
					mediaElement.ShouldAutoPlay = false;
					mediaElement.Source = MediaSource.FromResource(toneResource);
					break;
				case InsteadOfTheNextMedia.Failure:
					// Android loads a source after its artwork, which is held
					mediaElement.MetadataArtworkSource = null;

					// Before iOS 26, AVPlayer loads no other media, so reports no failure, while the held media waits for its server
					if (OperatingSystem.IsIOS() && !OperatingSystem.IsIOSVersionAtLeast(26))
					{
						server.Release();
					}

					await LoadFailingSourceAsync(mediaElement);
					break;
				case InsteadOfTheNextMedia.DisconnectedHandler:
					mediaElement.Handler?.DisconnectHandler();
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(instead), instead, null);
			}

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	[Fact]
	public async Task MutedNextSourceLetsOtherAppsComeBack()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, static element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = false;
		});
		var nextMediaSetTask = SetNextMediaWhenEndedAsync(mediaElement, () =>
		{
			mediaElement.ShouldMute = true;
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);
		});

		await RunConnectedAsync([mediaElement], async () =>
		{
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			await nextMediaSetTask;

			// Assert
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// Call it before the media can end. MediaElement's events hold handlers only weakly: the removal after the wait keeps this one alive until then
	static async Task SetNextMediaWhenEndedAsync(MediaElement mediaElement, Action setNextMedia)
	{
		var nextMediaSetSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnMediaEnded(object? sender, EventArgs e)
		{
			mediaElement.MediaEnded -= OnMediaEnded;
			setNextMedia();
			nextMediaSetSource.TrySetResult();
		}

		mediaElement.MediaEnded += OnMediaEnded;
		try
		{
			await nextMediaSetSource.Task.WaitAsync(TimeSpan.FromMilliseconds(playerTimeout));
		}
		finally
		{
			mediaElement.MediaEnded -= OnMediaEnded;
		}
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

	// A slow server for the next media and its artwork: it serves both, and answers neither before Release()
	sealed class HeldMediaServer : IDisposable
	{
		const string mediaPath = "/next.wav";
		const string artworkPath = "/art.png";

#if ANDROID
		readonly LoopbackHttpServer server;
#else
		readonly AppleLoopbackHttpServer server;
#endif
		readonly TaskCompletionSource[] heldResponseSources;

		HeldMediaServer(byte[] media, byte[] artwork)
		{
#if ANDROID
			server = new(new Dictionary<string, (byte[] Body, string ContentType)>(StringComparer.Ordinal)
			{
				[mediaPath] = (media, "audio/wav"),
				[artworkPath] = (artwork, "image/png")
			});
#else
			server = new();
			server.Add(mediaPath, media, "audio/wav");
			server.Add(artworkPath, artwork, "image/png");
#endif
			heldResponseSources = [server.HoldResponses(mediaPath), server.HoldResponses(artworkPath)];
		}

		public Uri MediaUri => server.GetUri(mediaPath);

		public Uri ArtworkUri => server.GetUri(artworkPath);

		public static async Task<HeldMediaServer> StartAsync() => new(await ReadAppPackageFileAsync(shortToneResource), await ReadAppPackageFileAsync("exoplayer/art.png"));

		public void Release()
		{
			foreach (var heldResponseSource in heldResponseSources)
			{
				heldResponseSource.TrySetResult();
			}
		}

		public void Dispose()
		{
			Release();
			server.Dispose();
		}

		static async Task<byte[]> ReadAppPackageFileAsync(string path)
		{
			await using var file = await FileSystem.OpenAppPackageFileAsync(path);
			using var content = new MemoryStream();
			await file.CopyToAsync(content);
			return content.ToArray();
		}
	}

	/// <summary>
	/// Starts watching what the system does to another app's audio. Every test calls it first, off the UI thread and before a MediaElement is
	/// connected, and disposes the observer after the elements were disconnected. Skip here when this machine can't observe it.
	/// Android: a second audio-focus holder with <c>AUDIOFOCUS_GAIN</c>.
	/// iOS and Mac Catalyst: <c>AppleAudioSessionRecorder</c>, after moving the session to <c>SoloAmbient</c>, which no mode uses; set it back to
	/// <c>Playback</c> on dispose.
	/// </summary>
	private partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync();

	/// <summary>
	/// Builds the test's MauiApp with MediaElement (nothing may use MauiContext before it), hosts every element in one page of the runner's window,
	/// waits until they are loaded and runs <paramref name="runTest"/> on the UI thread. Disconnects their handlers and disposes them afterwards,
	/// also when <paramref name="runTest"/> fails.
	/// </summary>
	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest);

	/// <summary>
	/// Whether the platform's own player plays: <c>IExoPlayer.IsPlaying</c> or <c>AVPlayer.TimeControlStatus</c>. Called on the UI thread.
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
#endif