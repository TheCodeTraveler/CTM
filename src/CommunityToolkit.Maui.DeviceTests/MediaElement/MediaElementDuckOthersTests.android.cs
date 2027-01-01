using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MediaElementDuckOthersTests
{
	const string notWrittenReason = "The Android part of the DuckOthers tests, which watches a second audio focus holder, is not written yet.";

	private partial Task<IOtherAppsAudioObserver> ObserveOtherAppsAudioAsync() => throw new SkipException(notWrittenReason);

	private partial Task RunConnectedAsync(IReadOnlyList<MediaElement> mediaElements, Func<Task> runTest) => throw new SkipException(notWrittenReason);

	private static partial bool IsPlayingNatively(MediaElement mediaElement) => throw new SkipException(notWrittenReason);

	private static partial void PlayNatively(MediaElement mediaElement) => throw new SkipException(notWrittenReason);

	private static partial void PauseNatively(MediaElement mediaElement) => throw new SkipException(notWrittenReason);
}