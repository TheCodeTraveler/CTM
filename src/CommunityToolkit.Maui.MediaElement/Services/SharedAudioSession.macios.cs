using AVFoundation;
using CoreFoundation;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Media.Services;

// The app has one AVAudioSession for all its MediaElements, so the strongest need of the ones that play decides its category. One that only waits
// on a page doesn't decide: it would stop the user's music for a muted video.
static class SharedAudioSession
{
	// AVPlayer reports a change on the thread that made it, and an app can call Play() on any thread
	static readonly Lock sessionLock = new();

	static readonly List<AudioSessionParticipant> participants = [];

	static AudioSessionNeed? lastWrittenNeed;

	// The session as MediaElement last wrote or found it. Read back, because it can hold other options than were written: some OS versions add MixWithOthers to Ambient
	static (string Category, AVAudioSessionCategoryOptions Options) lastKnownSession;

	// Ambient doesn't activate the session, so MediaElements that only used Ambient leave a session that the app may have activated itself alone
	static bool hasActivatedTheSession;

	// A looping media, Stop() followed by Play() and the next clip of a playlist pause only for a moment: other apps' audio mustn't come up and go down
	// again each time. A player that starts during or right after a deactivation can also stay paused without an error, as reported on an iPhone:
	// https://github.com/expo/expo/issues/53110
	static readonly TimeSpan duckingEndDelay = TimeSpan.FromMilliseconds(500);

	static int latestDuckingEndRequest;

	// Stays true when a weaker need replaces ducking on the active session: Apple documents only the deactivation as the end of ducking
	static bool mayOtherAppsBeLowered;

	// A device test replaces it to decide itself when the delay is over. On the main thread, so that a Play() there can't run in the middle of the
	// deactivation
	internal static Action<TimeSpan, Action> RunOnMainThreadAfter { get; set; } = static (delay, runDelayedWork) =>
		DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, delay), runDelayedWork);

	internal static int HolderCount
	{
		get
		{
			lock (sessionLock)
			{
				return participants.Count(static participant => participant.IsHoldingTheSession);
			}
		}
	}

	internal static void Join(AudioSessionParticipant participant, AudioSessionNeed need, ILogger logger)
	{
		lock (sessionLock)
		{
			if (!participants.Contains(participant))
			{
				participants.Add(participant);
			}

			participant.RequestedNeed = need;

			// A MediaElement that gets a new player joins again, and its previous player can't report a pause any more
			if (participant.IsPlaying)
			{
				participant.IsPlaying = false;
				if (mayOtherAppsBeLowered)
				{
					EndDuckingLater(logger);
				}
			}

			if (FindDecidingParticipant(participant) != participant)
			{
				return;
			}

			if (need.IsWrittenBeforePlayback)
			{
				WriteNeed(participant, logger);
			}
			else
			{
				AcceptTheSessionAsFound();
			}
		}
	}

	internal static void UpdateNeed(AudioSessionParticipant participant, AudioSessionNeed need, bool isModeChange, ILogger logger)
	{
		lock (sessionLock)
		{
			if (need == participant.RequestedNeed)
			{
				return;
			}

			participant.RequestedNeed = need;
			var decidingParticipant = FindDecidingParticipant(participant);
			if (!decidingParticipant.IsPlaying && !decidingParticipant.Need.IsWrittenBeforePlayback)
			{
				if (isModeChange)
				{
					AcceptTheSessionAsFound();
				}

				return;
			}

			if (isModeChange || (decidingParticipant.Need != lastWrittenNeed && IsSessionUnchanged()))
			{
				WriteNeed(decidingParticipant, logger);
			}
		}
	}

	internal static void UpdateIsPlaying(AudioSessionParticipant participant, bool isPlaying, bool hasStopped, ILogger logger)
	{
		lock (sessionLock)
		{
			if (isPlaying == participant.IsPlaying)
			{
				return;
			}

			participant.IsPlaying = isPlaying;

			if (isPlaying)
			{
				TakeTheSessionForPlayback(participant, logger);
			}
			// The give-back below would clear the ducking option at once, and a looping media or the next clip can play again within the delay
			else if (mayOtherAppsBeLowered)
			{
				EndDuckingLater(logger);
			}
			// Under a stopped media's exclusive category, music that the user starts again would interrupt the media that still plays and should mix
			else if (hasStopped)
			{
				ApplyStrongestPlayingNeed(logger);
			}
		}
	}

	internal static void Leave(AudioSessionParticipant participant, ILogger logger)
	{
		lock (sessionLock)
		{
			participants.Remove(participant);

			if (HolderCount > 0)
			{
				ApplyStrongestPlayingNeed(logger);
				return;
			}

			if (hasActivatedTheSession || mayOtherAppsBeLowered)
			{
				DeactivateTheSession(logger);
			}
		}
	}

	static void EndDuckingLater(ILogger logger)
	{
		var request = ++latestDuckingEndRequest;
		RunOnMainThreadAfter(duckingEndDelay, () =>
		{
			lock (sessionLock)
			{
				if (request == latestDuckingEndRequest)
				{
					EndDucking(logger);
				}
			}
		});
	}

	static void EndDucking(ILogger logger)
	{
		if (!mayOtherAppsBeLowered || !IsSessionUnchanged())
		{
			return;
		}

		// Deactivating the session would stop a MediaElement that still plays, so it only gets its own category
		if (FindStrongestPlayingParticipant() is not null)
		{
			ApplyStrongestPlayingNeed(logger);
			return;
		}

		DeactivateTheSession(logger);
	}

	static void DeactivateTheSession(ILogger logger)
	{
		hasActivatedTheSession = false;
		mayOtherAppsBeLowered = false;

		// Activating the session interrupted or lowered other apps' audio: NotifyOthersOnDeactivation lets an app that paused for it, such as a music app, resume
		var deactivationError = AVAudioSession.SharedInstance().SetActive(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);
		if (deactivationError is not null)
		{
			logger.LogWarning("{LogMessage}: {Error}", "Failed to deactivate the audio session", deactivationError.LocalizedDescription);
		}

		// A sound that the app plays itself activates the session too, and would lower other apps' audio with the option still set
		if (lastWrittenNeed == AudioSessionNeed.DuckingPlayback && IsSessionUnchanged())
		{
			TrySetCategory(AudioSessionNeed.MixingPlayback, logger);
		}
	}

	static AudioSessionParticipant? FindStrongestPlayingParticipant() =>
		participants.Where(static participant => participant.IsPlaying).MaxBy(static participant => participant.Need.Strength);

	static AudioSessionParticipant FindDecidingParticipant(AudioSessionParticipant changedParticipant) =>
		FindStrongestPlayingParticipant() is AudioSessionParticipant playing && playing.Need.Strength > changedParticipant.Need.Strength
			? playing
			: changedParticipant;

	static void TakeTheSessionForPlayback(AudioSessionParticipant participant, ILogger logger)
	{
		// A need that playback activates isn't applied until the session is active, so that a refused activation is tried again
		var isNeedApplied = participant.Need.IsActivatedByPlayback
			? participant.Need == lastWrittenNeed && hasActivatedTheSession
			: participant.Need.Strength == lastWrittenNeed?.Strength;
		if (!isNeedApplied && FindDecidingParticipant(participant) == participant && IsSessionUnchanged())
		{
			WriteNeed(participant, logger);
			return;
		}

		// It plays through the session too, so closing another MediaElement mustn't deactivate the session under it. Default holds the session only
		// if its own activation succeeded, as before AudioInterruptionMode existed
		if (!participant.Need.IsActivatedBeforePlayback)
		{
			participant.IsHoldingTheSession = true;
		}
	}

	static void ApplyStrongestPlayingNeed(ILogger logger)
	{
		if (FindStrongestPlayingParticipant() is AudioSessionParticipant playing
			&& playing.Need.Strength != lastWrittenNeed?.Strength
			&& IsSessionUnchanged())
		{
			WriteNeed(playing, logger, isGivingBack: true);
		}
	}

	static bool IsSessionUnchanged() => ReadSession(AVAudioSession.SharedInstance()) == lastKnownSession;

	// Playback replaces a category that was there before, such as the one a finished recording left, but not one that something else sets until then
	static void AcceptTheSessionAsFound()
	{
		if (!IsSessionUnchanged())
		{
			lastWrittenNeed = null;
			lastKnownSession = ReadSession(AVAudioSession.SharedInstance());
		}
	}

	static (string Category, AVAudioSessionCategoryOptions Options) ReadSession(AVAudioSession session) =>
		(session.Category.ToString(), session.CategoryOptions);

	static void WriteNeed(AudioSessionParticipant decidingParticipant, ILogger logger, bool isGivingBack = false)
	{
		var need = decidingParticipant.Need;
		if (!TrySetCategory(need, logger))
		{
			return;
		}

		// Even if the activation below is refused: AVPlayer activates the session itself when its playback starts
		if (need == AudioSessionNeed.DuckingPlayback)
		{
			mayOtherAppsBeLowered = true;
		}

		if (!decidingParticipant.IsPlaying && !need.IsActivatedBeforePlayback)
		{
			return;
		}

		// A give-back can happen during a phone call. AVPlayer activates the session again when playback resumes. Ducking can't rely on that: Apple documents
		// that it begins with an activation
		var canKeepTheActivation = isGivingBack && hasActivatedTheSession && need != AudioSessionNeed.DuckingPlayback;
		if (need.Category is AVAudioSessionCategory.Playback && !canKeepTheActivation)
		{
			var activationError = AVAudioSession.SharedInstance().SetActive(true);
			if (activationError is not null)
			{
				// The session wasn't activated, so this MediaElement interrupted no app and mustn't count as holding the session
				logger.LogWarning("{LogMessage}: {Error}", "Failed to activate the audio session", activationError.LocalizedDescription);
				return;
			}

			hasActivatedTheSession = true;

			// Other apps are now stopped instead of lowered, and resume as they do after any other exclusive media
			if (need.Strength > AudioSessionNeed.DuckingPlayback.Strength)
			{
				mayOtherAppsBeLowered = false;
			}
		}

		decidingParticipant.IsHoldingTheSession = true;
	}

	static bool TrySetCategory(AudioSessionNeed need, ILogger logger)
	{
		var session = AVAudioSession.SharedInstance();

		// SetCategory without options keeps the previous ones on Mac Catalyst, so Default clears those that MediaElement itself has set
		var options = need.Options;
		if (options is null && lastWrittenNeed?.Options is not null && IsSessionUnchanged())
		{
			options = 0;
		}

		var categoryError = options is AVAudioSessionCategoryOptions categoryOptions
			? session.SetCategory(need.Category, categoryOptions)
			: session.SetCategory(need.Category);
		if (categoryError is not null)
		{
			logger.LogWarning("Failed to set the audio session category {Category}: {Error}", need.Category, categoryError.LocalizedDescription);
			return false;
		}

		lastWrittenNeed = need;
		lastKnownSession = ReadSession(session);
		return true;
	}
}

// The session's static list keeps it until the MediaElement's player is gone, so it must never reference the MediaManager
sealed class AudioSessionParticipant(AudioSessionNeed need)
{
	internal AudioSessionNeed RequestedNeed { get; set; } = need;

	// Media that doesn't play must leave other apps' audio alone, but AVPlayer activates the session itself when playback starts: it must mix by then
	internal AudioSessionNeed Need => RequestedNeed == AudioSessionNeed.DuckingPlayback && !IsPlaying ? AudioSessionNeed.MixingPlayback : RequestedNeed;

	internal bool IsPlaying { get; set; }

	internal bool IsHoldingTheSession { get; set; }
}

sealed class AudioSessionNeed(int strength, AVAudioSessionCategory category, AVAudioSessionCategoryOptions? options, bool isActivatedBeforePlayback = false)
{
	const int exclusiveStrength = 3;

	internal static readonly AudioSessionNeed Ambient = new(0, AVAudioSessionCategory.Ambient, 0);
	internal static readonly AudioSessionNeed MixingPlayback = new(1, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed DuckingPlayback = new(2, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed ExclusivePlayback = new(exclusiveStrength, AVAudioSessionCategory.Playback, 0);

	// The calls from before AudioInterruptionMode existed: without options, those the app set itself stay on Mac Catalyst, such as MixWithOthers, and
	// the session is activated when the MediaElement is created
	internal static readonly AudioSessionNeed DefaultPlayback = new(exclusiveStrength, AVAudioSessionCategory.Playback, null, isActivatedBeforePlayback: true);

	internal int Strength { get; } = strength;

	internal AVAudioSessionCategory Category { get; } = category;

	internal AVAudioSessionCategoryOptions? Options { get; } = options;

	internal bool IsActivatedBeforePlayback { get; } = isActivatedBeforePlayback;

	// AVPlayer activates the session itself when playback starts, with the category that is there: one that lets other apps play must be in place by
	// then. One that stops them must wait, because the session can be active already
	internal bool IsWrittenBeforePlayback => IsActivatedBeforePlayback || Strength < exclusiveStrength;

	internal bool IsActivatedByPlayback => Category is AVAudioSessionCategory.Playback && !IsActivatedBeforePlayback;
}