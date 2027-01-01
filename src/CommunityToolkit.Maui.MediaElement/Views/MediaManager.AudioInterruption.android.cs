using Android.Media;
using AndroidX.Media3.ExoPlayer;
using CommunityToolkit.Maui.Media.Services;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	const string audioFocusRefusal = "Android refused the audio focus, so the media stays paused. An app in the background needs the foreground service of the media notification to play";

	OtherAppsAudioDucker? otherAppsAudioDucker;
	bool isPausedByShortAudioFocusLoss;

	void UpdateOtherAppsAudio()
	{
		if (isDisposed || Player is null || MediaElement.AudioInterruptionMode is not Core.AudioInterruptionMode.DuckOthers)
		{
			return;
		}

		// PlayWhenReady stays true at the end of the media and after a failure, so it doesn't tell alone that the media plays
		var isPlayerPrepared = Player.PlaybackState is bufferState or readyState;

		// The request must stay while a phone call holds the media: Android reports the end of the call to it
		if (isPausedByShortAudioFocusLoss && isPlayerPrepared && !Player.PlayWhenReady)
		{
			return;
		}

		isPausedByShortAudioFocusLoss = false;
		if (!isPlayerPrepared || !Player.PlayWhenReady || !IsAudible)
		{
			StopDuckingOtherApps();
			return;
		}

		otherAppsAudioDucker ??= new(Player.ApplicationLooper ?? throw new InvalidOperationException($"{nameof(IExoPlayer.ApplicationLooper)} cannot be null"), HandleAudioFocusChange);
		if (!otherAppsAudioDucker.TryStart())
		{
			Logger.LogWarning("{LogMessage}", audioFocusRefusal);
			Player.Pause();
		}
	}

	void StopDuckingOtherApps()
	{
		isPausedByShortAudioFocusLoss = false;
		otherAppsAudioDucker?.Stop();
	}

	// The same as ExoPlayer does in the modes whose focus it handles. LossTransientCanDuck needs nothing: Android lowers the media itself for
	// another app, and another MediaElement of this app plays along
	void HandleAudioFocusChange(AudioFocus focusChange)
	{
		if (isDisposed || Player is null)
		{
			return;
		}

		switch (focusChange)
		{
			case AudioFocus.Loss:
				isPausedByShortAudioFocusLoss = false;
				Player.Pause();
				break;

			case AudioFocus.LossTransient when Player.PlayWhenReady:
				isPausedByShortAudioFocusLoss = true;
				Player.Pause();
				break;

			case AudioFocus.Gain when isPausedByShortAudioFocusLoss:
				isPausedByShortAudioFocusLoss = false;
				Player.Play();
				break;
		}
	}
}