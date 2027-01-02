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

	// Not null while the session is being deactivated at the end of the ducking. What arrives meanwhile runs right afterwards, in order: a player that
	// starts during a deactivation can stay paused without an error (https://github.com/expo/expo/issues/53110)
	static List<Action>? actionsAfterDeactivation;

	// A device test replaces it to decide itself when the delay is over. The check runs on the main thread, so that no Play() there can come between
	// the check and the start of the deactivation
	internal static Action<TimeSpan, Action> RunOnMainThreadAfter { get; set; } = static (delay, runDelayedWork) =>
		DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, delay), runDelayedWork);

	// SetActive(false) blocked its thread for up to 346 ms on an iPhone 17 Pro Max, and on the main thread that stops scrolling and animations.
	// A device test replaces it to decide itself when the deactivation is over
	internal static Action<Action, Action> RunOffThenOnMainThread { get; set; } = static (runOffMainThread, runOnMainThread) =>
		DispatchQueue.GetGlobalQueue(DispatchQualityOfService.UserInitiated).DispatchAsync(() =>
		{
			runOffMainThread();
			DispatchQueue.MainQueue.DispatchAsync(runOnMainThread);
		});

	// A device test waits for it, so that its ducking doesn't end in the next test
	internal static bool IsDuckingOver
	{
		get
		{
			lock (sessionLock)
			{
				return !mayOtherAppsBeLowered && actionsAfterDeactivation is null;
			}
		}
	}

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

	internal static bool TryPostponeUntilDeactivated(Action runPostponedWork)
	{
		lock (sessionLock)
		{
			if (actionsAfterDeactivation is not List<Action> waitingActions)
			{
				return false;
			}

			waitingActions.Add(runPostponedWork);
			return true;
		}
	}

	internal static void Join(AudioSessionParticipant participant, AudioSessionNeed need, ILogger logger)
	{
		lock (sessionLock)
		{
			if (TryPostponeUntilDeactivated(() => Join(participant, need, logger)))
			{
				return;
			}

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
				// The next page's media can be created within the delay. The ducking category mixes already, and without its option other apps' audio could come up
				var isMixingAlready = mayOtherAppsBeLowered
					&& participant.Need == AudioSessionNeed.MixingPlayback
					&& lastWrittenNeed == AudioSessionNeed.DuckingPlayback
					&& IsSessionUnchanged();
				if (!isMixingAlready)
				{
					WriteNeed(participant, logger);
				}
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
			if (TryPostponeUntilDeactivated(() => UpdateNeed(participant, need, isModeChange, logger)))
			{
				return;
			}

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

	// Between a pause or the end of a media and the end of the ducking. Muted media can't keep other apps' audio lowered, and once something else, such
	// as a recording, took the session, an early start could lower them anew
	internal static bool CanKeepOtherAppsLowered(AudioSessionParticipant participant)
	{
		lock (sessionLock)
		{
			return mayOtherAppsBeLowered
				&& !participant.IsPlaying
				&& participant.RequestedNeed == AudioSessionNeed.DuckingPlayback
				&& lastWrittenNeed == AudioSessionNeed.DuckingPlayback
				&& IsSessionUnchanged();
		}
	}

	// Apple ends ducking only at a deactivation: without one now, media that lowers no app and starts within the delay keeps others quiet while it plays
	internal static void EndDuckingBeforeNonDuckingPlayback(AudioSessionParticipant startingParticipant, ILogger logger)
	{
		lock (sessionLock)
		{
			if (mayOtherAppsBeLowered
				&& startingParticipant.RequestedNeed.Strength < AudioSessionNeed.DuckingPlayback.Strength
				&& FindStrongestPlayingParticipant() is null)
			{
				EndDucking(logger);
			}
		}
	}

	internal static void Leave(AudioSessionParticipant participant, ILogger logger)
	{
		lock (sessionLock)
		{
			if (TryPostponeUntilDeactivated(() => Leave(participant, logger)))
			{
				return;
			}

			participants.Remove(participant);

			// The same end as after a pause, also next to media that still plays: off the main thread, and without a jump when the next one plays within the delay
			if (mayOtherAppsBeLowered && IsSessionUnchanged())
			{
				EndDuckingLater(logger);
			}
			// Looping media can be closed while its player restarts, which reports no stop
			else if (HolderCount > 0)
			{
				ApplyStrongestPlayingNeed(logger);
			}
			else if (hasActivatedTheSession || mayOtherAppsBeLowered)
			{
				hasActivatedTheSession = false;
				mayOtherAppsBeLowered = false;
				Deactivate(logger);
			}

			ReplaceTheExclusiveCategoryOfClosedMedia(logger);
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
		if (!mayOtherAppsBeLowered)
		{
			return;
		}

		if (!IsSessionUnchanged())
		{
			// Something else, such as a recording, took the session after the last media closed: a later close mustn't deactivate it
			if (HolderCount is 0)
			{
				hasActivatedTheSession = false;
				mayOtherAppsBeLowered = false;
			}

			return;
		}

		// Deactivating the session would stop a MediaElement that still plays, so it only gets its own category
		if (FindStrongestPlayingParticipant() is not null)
		{
			ApplyStrongestPlayingNeed(logger);
			return;
		}

		// Before the deactivation starts: the next Source mustn't start its player during it
		hasActivatedTheSession = false;
		mayOtherAppsBeLowered = false;
		actionsAfterDeactivation = [];
		RunOffThenOnMainThread(() => Deactivate(logger), () => FinishDeactivation(logger));
	}

	// Runs without the lock when it is off the main thread, so that nothing there waits for it
	static void Deactivate(ILogger logger)
	{
		// Activating the session interrupted or lowered other apps' audio: NotifyOthersOnDeactivation lets an app that paused for it, such as a music app, resume
		var deactivationError = AVAudioSession.SharedInstance().SetActive(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);
		if (deactivationError is not null)
		{
			logger.LogWarning("{LogMessage}: {Error}", "Failed to deactivate the audio session", deactivationError.LocalizedDescription);
		}
	}

	static void FinishDeactivation(ILogger logger)
	{
		List<Action> waitingActions;
		lock (sessionLock)
		{
			// A sound that the app plays itself activates the session too, and would lower other apps' audio with the option still set
			if (lastWrittenNeed == AudioSessionNeed.DuckingPlayback && IsSessionUnchanged())
			{
				TrySetCategory(AudioSessionNeed.MixingPlayback, logger);
			}

			waitingActions = actionsAfterDeactivation ?? [];
			actionsAfterDeactivation = null;
		}

		foreach (var runWaitingWork in waitingActions)
		{
			runWaitingWork();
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

		// It plays through the session too, so closing another MediaElement mustn't deactivate the session under it
		participant.IsHoldingTheSession = true;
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

	// The player's own Play button can activate the session before its observer reports the start: the exclusive category that closed media left would
	// then stop the user's music for media that lets it play
	static void ReplaceTheExclusiveCategoryOfClosedMedia(ILogger logger)
	{
		if (lastWrittenNeed == AudioSessionNeed.ExclusivePlayback
			&& participants.MaxBy(static participant => participant.Need.Strength) is AudioSessionParticipant strongest
			&& strongest.Need.IsWrittenBeforePlayback
			&& IsSessionUnchanged())
		{
			WriteNeed(strongest, logger);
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

		if (!decidingParticipant.IsPlaying)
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

		var categoryError = session.SetCategory(need.Category, need.Options);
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

sealed class AudioSessionNeed(int strength, AVAudioSessionCategory category, AVAudioSessionCategoryOptions options)
{
	const int exclusiveStrength = 3;

	internal static readonly AudioSessionNeed Ambient = new(0, AVAudioSessionCategory.Ambient, 0);
	internal static readonly AudioSessionNeed MixingPlayback = new(1, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed DuckingPlayback = new(2, AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers);
	internal static readonly AudioSessionNeed ExclusivePlayback = new(exclusiveStrength, AVAudioSessionCategory.Playback, 0);

	internal int Strength { get; } = strength;

	internal AVAudioSessionCategory Category { get; } = category;

	internal AVAudioSessionCategoryOptions Options { get; } = options;

	// AVPlayer activates the session itself when playback starts, with the category that is there: one that lets other apps play must be in place by
	// then. One that stops them must wait, because the session can be active already
	internal bool IsWrittenBeforePlayback => Strength < exclusiveStrength;

	internal bool IsActivatedByPlayback => Category is AVAudioSessionCategory.Playback;
}