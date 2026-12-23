using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY: MediaManagerSourceAndroidTests.SourceSetByAMediaEndedHandlerIsNotReportedAsStopped with a garbage collection while the tone plays
[Category(TestCategory.WeakHandlerProof)]
[Collection(TestCollections.DisableParallelization)]
public class WeakHandlerProofTests : MediaElementAndroidTestBase
{
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task HandlerThatNothingReferencesIsCollectedSoTheNextSourceNeverOpens(int run)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var hasSetTheNextSource = false;
			mediaElement.MediaEnded += (_, _) =>
			{
				if (!hasSetTheNextSource)
				{
					hasSetTheNextSource = true;
					mediaElement.Source = MediaSource.FromResource(toneAsset);
				}
			};

			// Act
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await CollectGarbageWhileTheMediaPlaysAsync(mediaElement);
			await WaitUntilAsync(() => recorder.EndedCount > 0, $"Run {run}: the media never ended.");
			var hasOpenedTheNextSource = await AssertHelpers.Wait(() => recorder.OpenedCount > 1, timeout: 5000);

			// Assert
			Assert.False(hasOpenedTheNextSource, $"Run {run}: the handler was not collected.");
		});
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task HandlerThatTheTestKeepsAliveOpensTheNextSource(int run)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldAutoPlay = true);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var hasSetTheNextSource = false;
			EventHandler setTheNextSource = (_, _) =>
			{
				if (!hasSetTheNextSource)
				{
					hasSetTheNextSource = true;
					mediaElement.Source = MediaSource.FromResource(toneAsset);
				}
			};
			mediaElement.MediaEnded += setTheNextSource;

			// Act
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await CollectGarbageWhileTheMediaPlaysAsync(mediaElement);
			await WaitUntilAsync(() => recorder.OpenedCount > 1, $"Run {run}: the source that the MediaEnded handler set never opened.");

			// Assert
			Assert.DoesNotContain((MediaElementState.Opening, MediaElementState.Stopped), recorder.Transitions);
			GC.KeepAlive(setTheNextSource);
		});
	}

	static async Task CollectGarbageWhileTheMediaPlaysAsync(MediaElement mediaElement)
	{
		await WaitForStateAsync(mediaElement, MediaElementState.Playing);
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}
}
