using Android.Media;
using AndroidX.Media3.ExoPlayer;
using CommunityToolkit.Maui.Media.Services;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	const string audioFocusRefusal = "Android refused the audio focus, so the media stays paused. An app in the background needs the foreground service of the media notification to play";

	// Android tells only the newest focus request of this app that a short interruption is over, so that request's MediaManager resumes all of these.
	// Main thread only, which every player of MediaElement runs on
	// Compared by reference, because the hash code of a disposed Java object throws
	static readonly HashSet<MediaManager> managersPausedByShortAudioFocusLoss = new(ReferenceEqualityComparer.Instance);

	OtherAppsAudioDucker? otherAppsAudioDucker;

	bool IsPausedByShortAudioFocusLoss
	{
		get => managersPausedByShortAudioFocusLoss.Contains(this);
		set
		{
			if (value)
			{
				managersPausedByShortAudioFocusLoss.Add(this);
			}
			else
			{
				managersPausedByShortAudioFocusLoss.Remove(this);
			}
		}
	}

	void UpdateOtherAppsAudio()
	{
		if (isDisposed || Player is null || MediaElement.AudioInterruptionMode is not Core.AudioInterruptionMode.DuckOthers)
		{
			return;
		}

		// The player is empty while the next media's artwork loads. A lowering that is already on stays, but none starts: artwork can take long, and
		// there is no media to play yet
		var isNextMediaLoading = Player.MediaItemCount is 0
			&& MediaElement.CurrentState is MediaElementState.Opening
			&& otherAppsAudioDucker?.IsAudioFocusRequested is true;

		// PlayWhenReady stays true at the end of the media and after a failure, so it doesn't tell alone that the media plays
		var hasMediaToPlay = isNextMediaLoading || Player.PlaybackState is bufferState or readyState;

		// The request must stay while a phone call holds the media: Android reports the end of the call to it
		if (IsPausedByShortAudioFocusLoss && hasMediaToPlay && !Player.PlayWhenReady)
		{
			return;
		}

		IsPausedByShortAudioFocusLoss = false;
		if (!hasMediaToPlay || !Player.PlayWhenReady || !IsAudible)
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
		IsPausedByShortAudioFocusLoss = false;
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
				IsPausedByShortAudioFocusLoss = false;
				Player.Pause();
				break;

			case AudioFocus.LossTransient when Player.PlayWhenReady:
				IsPausedByShortAudioFocusLoss = true;
				Player.Pause();
				break;

			case AudioFocus.Gain when IsPausedByShortAudioFocusLoss:
				// A copy: Play() raises events, whose handlers can pause or disconnect another MediaElement
				foreach (var manager in managersPausedByShortAudioFocusLoss.ToArray())
				{
					manager.ResumeAfterShortAudioFocusLoss();
				}
				break;
		}
	}

	void ResumeAfterShortAudioFocusLoss()
	{
		if (managersPausedByShortAudioFocusLoss.Remove(this))
		{
			Player?.Play();
		}
	}
}