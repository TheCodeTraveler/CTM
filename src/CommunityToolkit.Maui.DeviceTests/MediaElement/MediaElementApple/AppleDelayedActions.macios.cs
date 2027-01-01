using CommunityToolkit.Maui.Media.Services;

namespace CommunityToolkit.Maui.DeviceTests;

// Replaces the delay before SharedAudioSession ends the ducking and the background queue that deactivates the session, so that a test decides when
// they are over instead of waiting for them. Use it on the main thread, and for one test only: the session is shared by the whole app.
sealed class AppleDelayedActions : IDisposable
{
	readonly Action<TimeSpan, Action> originalRunOnMainThreadAfter = SharedAudioSession.RunOnMainThreadAfter;
	readonly Action<Action, Action> originalRunOffThenOnMainThread = SharedAudioSession.RunOffThenOnMainThread;
	readonly Queue<Action> waitingActions = [];
	readonly List<TimeSpan> delays = [];
	Action? finishHeldDeactivation;

	public AppleDelayedActions()
	{
		SharedAudioSession.RunOnMainThreadAfter = (delay, runDelayedWork) =>
		{
			delays.Add(delay);
			waitingActions.Enqueue(runDelayedWork);
		};
		SharedAudioSession.RunOffThenOnMainThread = (runOffMainThread, runOnMainThread) =>
		{
			runOffMainThread();
			if (HoldsDeactivation)
			{
				finishHeldDeactivation = runOnMainThread;
			}
			else
			{
				runOnMainThread();
			}
		};
	}

	// The deactivation is then made, but not over until FinishDeactivation(), as while the system still works on it
	public bool HoldsDeactivation { get; set; }

	public IReadOnlyList<TimeSpan> Delays => delays;

	public void LetTheOldestDelayPass() => waitingActions.Dequeue()();

	public void LetTheDelayPass()
	{
		while (waitingActions.Count > 0)
		{
			LetTheOldestDelayPass();
		}
	}

	public void FinishDeactivation()
	{
		var finish = finishHeldDeactivation ?? throw new InvalidOperationException("No deactivation of the audio session is held.");
		finishHeldDeactivation = null;
		finish();
	}

	// The session is shared: a ducking that this test leaves behind would end in the next one
	public void Dispose()
	{
		HoldsDeactivation = false;
		if (finishHeldDeactivation is not null)
		{
			FinishDeactivation();
		}

		LetTheDelayPass();
		SharedAudioSession.RunOnMainThreadAfter = originalRunOnMainThreadAfter;
		SharedAudioSession.RunOffThenOnMainThread = originalRunOffThenOnMainThread;
	}
}