using Android.Content;
using Android.Media;
using Android.OS;

namespace CommunityToolkit.Maui.Media.Services;

/// <summary>
/// Lowers the audio of other apps while media of this app plays.
/// </summary>
/// <remarks>
/// ExoPlayer can't do this: it only requests <c>AUDIOFOCUS_GAIN</c>, which stops other apps for good. For this request Android itself lowers
/// the app that holds the audio focus, and brings it back once the last such request of this app is abandoned.
/// </remarks>
sealed class OtherAppsAudioDucker : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
{
	readonly AudioManager audioManager;
	readonly AudioFocusRequestClass audioFocusRequest;
	readonly Action<AudioFocus> handleAudioFocusChange;

	bool isDucking;

	public OtherAppsAudioDucker(Looper playerLooper, Action<AudioFocus> handleAudioFocusChange)
	{
		this.handleAudioFocusChange = handleAudioFocusChange;

		audioManager = global::Android.App.Application.Context.GetSystemService(Context.AudioService) as AudioManager
			?? throw new InvalidOperationException($"{nameof(AudioManager)} cannot be null");

		using var attributesBuilder = new AudioAttributes.Builder();
		attributesBuilder.SetUsage(AudioUsageKind.Media);
		attributesBuilder.SetContentType(AudioContentType.Movie);

		using var requestBuilder = new AudioFocusRequestClass.Builder(AudioFocus.GainTransientMayDuck);
		requestBuilder.SetAudioAttributes(attributesBuilder.Build() ?? throw new InvalidOperationException($"{nameof(AudioAttributes)} cannot be null"));
		requestBuilder.SetAcceptsDelayedFocusGain(true);
		requestBuilder.SetOnAudioFocusChangeListener(this, new Handler(playerLooper));
		audioFocusRequest = requestBuilder.Build() ?? throw new InvalidOperationException($"{nameof(AudioFocusRequestClass)} cannot be null");
	}

	public bool IsAudioFocusRequested { get; private set; }

	public bool TryStart()
	{
		if (isDucking)
		{
			return true;
		}

		// A delayed grant means that a phone call holds the audio focus. Like ExoPlayer in the other modes, media that the user starts during
		// the call plays
		IsAudioFocusRequested = true;
		isDucking = audioManager.RequestAudioFocus(audioFocusRequest) is AudioFocusRequest.Granted or AudioFocusRequest.Delayed;
		if (!isDucking)
		{
			Stop();
		}

		return isDucking;
	}

	// AudioManager keeps this listener until the request is abandoned, also after Android refused or ended the request
	public void Stop()
	{
		isDucking = false;
		if (IsAudioFocusRequested)
		{
			IsAudioFocusRequested = false;
			audioManager.AbandonAudioFocusRequest(audioFocusRequest);
		}
	}

	public void OnAudioFocusChange(AudioFocus focusChange)
	{
		switch (focusChange)
		{
			case AudioFocus.Gain:
				isDucking = true;
				break;

			// The request stays: Android reports the end of the phone call to it
			case AudioFocus.LossTransient:
				isDucking = false;
				break;

			case AudioFocus.Loss:
				Stop();
				break;
		}

		handleAudioFocusChange(focusChange);
	}
}