using CommunityToolkit.Maui.Media.Services;

namespace CommunityToolkit.Maui.DeviceTests;

// Replaces the delay before SharedAudioSession ends the ducking, so that a test decides when it is over instead of waiting for it. Use it on the main
// thread, and for one test only: the session is shared by the whole app.
sealed class AppleDelayedActions : IDisposable
{
	readonly Action<TimeSpan, Action> originalRunOnMainThreadAfter = SharedAudioSession.RunOnMainThreadAfter;
	readonly Queue<Action> waitingActions = [];
	readonly List<TimeSpan> delays = [];

	public AppleDelayedActions()
	{
		SharedAudioSession.RunOnMainThreadAfter = (delay, runDelayedWork) =>
		{
			delays.Add(delay);
			waitingActions.Enqueue(runDelayedWork);
		};
	}

	public IReadOnlyList<TimeSpan> Delays => delays;

	public void LetTheOldestDelayPass() => waitingActions.Dequeue()();

	public void LetTheDelayPass()
	{
		while (waitingActions.Count > 0)
		{
			LetTheOldestDelayPass();
		}
	}

	public void Dispose() => SharedAudioSession.RunOnMainThreadAfter = originalRunOnMainThreadAfter;
}