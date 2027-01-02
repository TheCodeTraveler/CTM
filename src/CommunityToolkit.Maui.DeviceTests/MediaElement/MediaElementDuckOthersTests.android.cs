using System.Runtime.Versioning;
using Android.Content;
using Android.Media;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using AudioFocusHolder = CommunityToolkit.Maui.DeviceTests.MediaManagerAudioInterruptionAndroidTests.AudioFocusHolder;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementDuckOthers)]
[SupportedOSPlatform("android26.0")]
public partial class MediaElementDuckOthersTests
{
	public enum DuringShortLoss { Pause, Stop, SpeedZero, HeadphonesUnplugged, NewSourceWithoutAutoPlay }

	[Fact]
	public async Task ShortAudioFocusLossPausesTheMediaUntilTheFocusComesBack()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);

			// Assert
			await WaitUntilPausedAsync(mediaElement);

			// Act
			phoneCall.Dispose();

			// Assert
			await WaitUntilPlayingAsync(mediaElement);
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
		});
	}

	// Android tells only the newest audio focus request of the app that the call is over
	[Fact]
	public async Task EveryMediaElementThatAShortAudioFocusLossPausedPlaysAgainAfterwards()
	{
		// Arrange
		// A phone call stops the other app for a while, which the observer of the other tests rejects
		using var otherApp = new AudioFocusHolder();
		var firstMediaElement = await CreateDuckingMediaElementAsync(toneResource);
		var secondMediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([firstMediaElement, secondMediaElement], async () =>
		{
			await PlayAsync(firstMediaElement);
			await PlayAsync(secondMediaElement);
			await WaitUntilAsync(() => otherApp.Changes.LastOrDefault() is AudioFocus.LossTransientCanDuck, () => $"The other app was not lowered: {otherApp.Describe()}.");
			AotSafeAssert.DoesNotContain(AudioFocus.Loss, otherApp.Changes);
			AotSafeAssert.DoesNotContain(AudioFocus.LossTransient, otherApp.Changes);

			// The second interruption finds the audio focus requests in the order that the first one left behind
			for (var interruption = 0; interruption < 2; interruption++)
			{
				// Act
				using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);

				// Assert
				await WaitUntilPausedAsync(firstMediaElement);
				await WaitUntilPausedAsync(secondMediaElement);

				// Act
				phoneCall.Dispose();

				// Assert
				await WaitUntilPlayingAsync(firstMediaElement);
				await WaitUntilPlayingAsync(secondMediaElement);
				await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(firstMediaElement);
				await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(secondMediaElement);
			}

			// Act
			firstMediaElement.Pause();
			secondMediaElement.Pause();

			// Assert
			await WaitUntilAsync(() => otherApp.Changes.LastOrDefault() is AudioFocus.Gain, () => $"The other app did not get the audio focus back: {otherApp.Describe()}.");
		});
	}

	// Android tells the other app that the focus is back only if the MediaElement no longer asks for it: a request that stayed would get the
	// focus back first, and play the media
	[Theory]
	[InlineData(DuringShortLoss.Pause)]
	[InlineData(DuringShortLoss.Stop)]
	[InlineData(DuringShortLoss.SpeedZero)]
	[InlineData(DuringShortLoss.HeadphonesUnplugged)]
	[InlineData(DuringShortLoss.NewSourceWithoutAutoPlay)]
	public async Task MediaStaysPausedAfterAShortAudioFocusLoss(DuringShortLoss action)
	{
		// Arrange
		using var otherApp = new AudioFocusHolder();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await WaitUntilAsync(() => otherApp.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The other app was not lowered: {otherApp.Describe()}.");
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);
			await WaitUntilPausedAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			switch (action)
			{
				case DuringShortLoss.Pause:
					mediaElement.Pause();
					break;
				case DuringShortLoss.Stop:
					mediaElement.Stop();
					break;
				case DuringShortLoss.SpeedZero:
					mediaElement.Speed = 0;
					break;
				case DuringShortLoss.HeadphonesUnplugged:
					MediaManagerAudioInterruptionAndroidTests.SendAudioBecomingNoisy(player);
					break;
				case DuringShortLoss.NewSourceWithoutAutoPlay:
					mediaElement.Source = MediaSource.FromResource(shortToneResource);
					await WaitUntilAsync(() => player.PlaybackState == AndroidX.Media3.Common.BasePlayer.InterfaceConsts.StateReady, () => $"The new source did not load ({DescribePlayback(mediaElement)}).");
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(action), action, null);
			}

			phoneCall.Dispose();

			// Assert
			await WaitUntilAsync(() => otherApp.Changes.LastOrDefault() is AudioFocus.Gain, () => $"The other app did not get the audio focus back: {otherApp.Describe()}.");
			Assert.False(player.PlayWhenReady);
		});
	}

	[Fact]
	public async Task PlayDuringAShortAudioFocusLossPlaysAndRequestsTheFocusAgain()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);
			await WaitUntilPausedAsync(mediaElement);

			// Act
			await PlayAsync(mediaElement);

			// Assert
			await WaitUntilAsync(() => phoneCall.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The media asked for no audio focus: {phoneCall.Describe()}.");
		});
	}

	[Fact]
	public async Task PermanentAudioFocusLossPausesTheMediaUntilItIsPlayedAgain()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			using var musicApp = new AudioFocusHolder();

			// Assert
			await WaitUntilPausedAsync(mediaElement);

			// Act
			await PlayAsync(mediaElement);

			// Assert
			await WaitUntilAsync(() => musicApp.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The music app was not lowered: {musicApp.Describe()}.");
		});
	}

	[Fact]
	public async Task MediaPlaysOnAtItsVolumeWhileAnotherAppOnlyLowersIt()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			using var navigationPrompt = new AudioFocusHolder(AudioFocus.GainTransientMayDuck);

			// Assert
			await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(mediaElement);
			var player = GetPlayer(mediaElement);
			Assert.True(player.PlayWhenReady);
			Assert.Equal((float)quietVolume, player.Volume, 0.0001f);
			Assert.Equal(quietVolume, mediaElement.Volume, 3);
		});
	}

	// ExoPlayer requests the full focus for DoNotMix, which would pause the media if the MediaElement still held its own request
	[Fact]
	public async Task SwitchingToDoNotMixAndBackKeepsTheMediaPlaying()
	{
		// Arrange
		using var otherApp = new AudioFocusHolder();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await WaitUntilAsync(() => otherApp.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The other app was not lowered: {otherApp.Describe()}.");

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;

			// Assert
			await WaitUntilAsync(() => otherApp.Changes.Contains(AudioFocus.Loss), () => $"The other app was not stopped: {otherApp.Describe()}.");
			await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(mediaElement);

			// Act
			using var navigationPrompt = new AudioFocusHolder(AudioFocus.GainTransientMayDuck);
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

			// Assert
			await WaitUntilAsync(() => navigationPrompt.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The media asked for no audio focus: {navigationPrompt.Describe()}.");
			await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(mediaElement);
		});
	}

	// A holder that asked after the MediaElement is told of every later request of the MediaElement
	[Fact]
	public async Task SeekingWhilePlayingMakesNoSecondAudioFocusRequest()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();
			using var navigationPrompt = new AudioFocusHolder(AudioFocus.GainTransientMayDuck);

			// Act
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1)).WaitAsync(TimeSpan.FromMilliseconds(playerTimeout));
			await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(mediaElement);

			// Assert
			AotSafeAssert.Empty(navigationPrompt.Changes);

			// Act
			mediaElement.Pause();
			await PlayAsync(mediaElement);

			// Assert
			await WaitUntilAsync(() => navigationPrompt.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The media asked for no audio focus again: {navigationPrompt.Describe()}.");
		});
	}

	[Fact]
	public async Task UnpluggingHeadphonesPausesDuckOthersMediaAndBringsOtherAppsBack()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await PlayAsync(mediaElement);
			await otherAppsAudio.WaitUntilLoweredAsync();

			// Act
			MediaManagerAudioInterruptionAndroidTests.SendAudioBecomingNoisy(GetPlayer(mediaElement));

			// Assert
			await WaitUntilPausedAsync(mediaElement);
			await otherAppsAudio.WaitUntilRestoredAsync(isMediaStillPlaying: false);
		});
	}

	// Only a lowering that is already on stays through a load: artwork can take long, and there is no media to play yet
	[Fact]
	public async Task NextMediaOfAnElementThatNeverPlayedLeavesOtherAppsAloneUntilItHasLoaded()
	{
		// Arrange
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await WaitUntilOpenedAsync(mediaElement);
			mediaElement.ShouldAutoPlay = true;
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.ArtworkUri);

			// Act
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);

			// Assert
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);

			// Act
			server.Release();

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();
		});
	}

	// Android reports the end of the call to the request, which therefore has to stay while the next media loads
	[Fact]
	public async Task ShortAudioFocusLossWhileTheNextMediaLoadsPausesItUntilTheFocusComesBack()
	{
		// Arrange
		using var otherApp = new AudioFocusHolder();
		using var server = await HeldMediaServer.StartAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, static element => element.ShouldAutoPlay = true);

		await RunConnectedAsync([mediaElement], async () =>
		{
			await WaitUntilPlayingAsync(mediaElement);
			await WaitUntilAsync(() => otherApp.Changes.Contains(AudioFocus.LossTransientCanDuck), () => $"The other app was not lowered: {otherApp.Describe()}.");
			var player = GetPlayer(mediaElement);
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.ArtworkUri);
			mediaElement.Source = MediaSource.FromUri(server.MediaUri);

			// Act
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);

			// Assert
			await WaitUntilAsync(() => !player.PlayWhenReady, () => $"The loading media was not paused ({DescribePlayback(mediaElement)}).");

			// Act
			server.Release();

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);

			// Act
			phoneCall.Dispose();

			// Assert
			await WaitUntilPlayingAsync(mediaElement);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task RefusedAudioFocusLeavesTheMediaPausedInTheModesThatStopOtherApps(AudioInterruptionMode mode)
	{
		// Arrange
		Skip.If(MauiTestInstrumentation.Current is null, "Shell commands need an instrumentation, which the visual runner doesn't have.");
		SetupProbeBuilder();

		// Before the app op changes: the other app must get the audio focus
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource, element => element.AudioInterruptionMode = mode);

		await RunWithRefusedAudioFocusAsync(mediaElement, async () =>
		{
			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilPausedAsync(mediaElement);
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);
			Assert.False(GetPlayer(mediaElement).PlayWhenReady);

			// Act
			await SetAudioFocusAppOpAsync("allow");
			await PlayAsync(mediaElement);

			// Assert
			await MediaManagerAudioInterruptionAndroidTests.WaitUntilStillPlayingAsync(mediaElement);
		});
	}

	[Fact]
	public async Task RefusedAudioFocusLeavesTheMediaPausedWithOneWarning()
	{
		// Arrange
		Skip.If(MauiTestInstrumentation.Current is null, "Shell commands need an instrumentation, which the visual runner doesn't have.");
		var loggerFactory = new CapturingLoggerFactory();
		SetupProbeBuilder(loggerFactory);

		// Before the app op changes: the other app must get the audio focus
		await using var otherAppsAudio = await ObserveOtherAppsAudioAsync();
		var mediaElement = await CreateDuckingMediaElementAsync(toneResource);
		IEnumerable<string> GetMediaManagerWarnings() => loggerFactory.Entries
			.Where(static entry => entry.Level >= LogLevel.Warning && entry.Category is nameof(MediaManager))
			.Select(static entry => entry.Message);

		await RunWithRefusedAudioFocusAsync(mediaElement, async () =>
		{
			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilAsync(() => GetMediaManagerWarnings().Any(), () => $"The refused audio focus was not logged ({DescribePlayback(mediaElement)}).");
			await WaitUntilPausedAsync(mediaElement);
			await otherAppsAudio.AssertStaysUntouchedAsync(untouchedDuration);
			Assert.Single(GetMediaManagerWarnings());

			// Act
			await SetAudioFocusAppOpAsync("allow");
			await PlayAsync(mediaElement);

			// Assert
			await otherAppsAudio.WaitUntilLoweredAsync();
		});
	}

	private partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync() => Task.FromResult<IOtherAppsAudioObserver>(new AudioFocusObserver());

	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest)
	{
		SetupProbeBuilder();
		return HostDuckingMediaElementsAsync(mediaElements, runTest);
	}

	async Task HostDuckingMediaElementsAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest)
	{
		var page = await InvokeOnMainThreadAsync(() =>
		{
			var layout = new VerticalStackLayout();
			foreach (var mediaElement in mediaElements)
			{
				DisposeWhenTheTestEnds(mediaElement);
				layout.Add(mediaElement);
			}

			return new ContentPage { Content = layout };
		});

		try
		{
			await AttachAndRun(page, async _ =>
			{
				await page.OnLoadedAsync();
				await runTest();
			});
		}
		finally
		{
			await InvokeOnMainThreadAsync(() =>
			{
				foreach (var mediaElement in mediaElements)
				{
					mediaElement.Handler?.DisconnectHandler();
				}

				page.Handler?.DisconnectHandler();
			});
		}
	}

	private static partial bool IsPlayingNatively(MediaElement mediaElement) => GetPlayer(mediaElement).IsPlaying;

	private static partial void PlayNatively(MediaElement mediaElement) => GetPlayer(mediaElement).Play();

	private static partial void PauseNatively(MediaElement mediaElement) => GetPlayer(mediaElement).Pause();

	static async Task WaitUntilPausedAsync(MediaElement mediaElement)
	{
		await WaitUntilAsync(() => !GetPlayer(mediaElement).PlayWhenReady, () => $"The player was not paused ({DescribePlayback(mediaElement)}).");
		await WaitForStateAsync(mediaElement, MediaElementState.Paused);
	}

	// The app op makes Android refuse the app's audio focus requests, as it does for an app in the background without a foreground service.
	// Runs the test once the media has opened, and allows the focus again afterwards
	async Task RunWithRefusedAudioFocusAsync(MediaElement mediaElement, Func<Task> runTest)
	{
		try
		{
			await SetAudioFocusAppOpAsync("ignore");
			// Android checks the app op before anything else, so a grant means that the shell command failed: a skip would hide that
			Assert.True(IsAudioFocusRefused(), "Android still grants the audio focus although the app op TAKE_AUDIO_FOCUS is ignored.");

			await HostDuckingMediaElementsAsync([mediaElement], async () =>
			{
				await WaitUntilOpenedAsync(mediaElement);
				await runTest();
			});
		}
		finally
		{
			await SetAudioFocusAppOpAsync("allow");
		}
	}

	static Task SetAudioFocusAppOpAsync(string mode) =>
		Task.Run(() => AndroidRuntimePermissions.RunShellCommand($"appops set {Android.App.Application.Context.PackageName} TAKE_AUDIO_FOCUS {mode}"));

	static bool IsAudioFocusRefused()
	{
		var audioManager = Android.App.Application.Context.GetSystemService(Context.AudioService) as AudioManager
			?? throw new InvalidOperationException($"{nameof(AudioManager)} cannot be null");
		using var builder = new AudioFocusRequestClass.Builder(AudioFocus.GainTransientMayDuck);
		using var request = builder.Build() ?? throw new InvalidOperationException($"{nameof(AudioFocusRequestClass)} cannot be null");
		var isRefused = audioManager.RequestAudioFocus(request) is AudioFocusRequest.Failed;
		audioManager.AbandonAudioFocusRequest(request);

		return isRefused;
	}

	sealed class AudioFocusObserver : IOtherAppsAudioObserver
	{
		readonly AudioFocusHolder otherApp = new();

		bool IsLowered => otherApp.Changes.LastOrDefault() is AudioFocus.LossTransientCanDuck;

		public async Task WaitUntilLoweredAsync()
		{
			await WaitUntilAsync(() => IsLowered, () => $"Other apps' audio was not lowered: {otherApp.Describe()}.");
			AssertWasNeverStopped();
		}

		public async Task WaitUntilRestoredAsync(bool isMediaStillPlaying)
		{
			await WaitUntilAsync(() => otherApp.Changes.LastOrDefault() is AudioFocus.Gain, () => $"Other apps' audio did not come back: {otherApp.Describe()}.");
			AssertWasNeverStopped();
		}

		public async Task AssertStaysLoweredAsync(TimeSpan duration)
		{
			Assert.True(IsLowered, $"Other apps' audio is not lowered: {otherApp.Describe()}.");
			AudioFocus[] changes = [.. otherApp.Changes];

			await Task.Delay(duration);

			AotSafeAssert.SequenceEqual(changes, [.. otherApp.Changes]);
		}

		public async Task AssertStaysUntouchedAsync(TimeSpan duration)
		{
			await Task.Delay(duration);

			AotSafeAssert.Empty(otherApp.Changes);
		}

		public ValueTask DisposeAsync()
		{
			otherApp.Dispose();
			return ValueTask.CompletedTask;
		}

		void AssertWasNeverStopped()
		{
			AotSafeAssert.DoesNotContain(AudioFocus.Loss, otherApp.Changes);
			AotSafeAssert.DoesNotContain(AudioFocus.LossTransient, otherApp.Changes);
		}
	}
}