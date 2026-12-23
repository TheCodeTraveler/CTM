using System.Diagnostics;
using Android.Views;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Java.Lang;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY: the scenario of CommunityToolkit/Maui#3591 with the default view type
[Category(TestCategory.MediaElementRemovalStress)]
public class MediaElementRemovalStressTests : MediaElementAndroidTestBase
{
	const int elementCount = 12;
	const int columnCount = 3;
	const int delayStepCount = 16;
	static readonly TimeSpan duration = TimeSpan.FromMinutes(3);

	[Fact]
	public async Task RemovingMovingMediaElementsDoesNotCrash()
	{
		// Arrange
		SetupProbeBuilder();
		var layout = await InvokeOnMainThreadAsync(() => new AbsoluteLayout { WidthRequest = 300, HeightRequest = 500 });
		var mediaElements = await InvokeOnMainThreadAsync(() => Enumerable.Range(0, elementCount).Select(CreateElement).ToArray());
		var removalCount = 0;

		// Act
		await AttachAndRun(layout, async _ =>
		{
			var choreographer = Choreographer.Instance ?? throw new InvalidOperationException("No Choreographer.");
			var stopwatch = Stopwatch.StartNew();

			for (var round = 0; stopwatch.Elapsed < duration; round++)
			{
				foreach (var mediaElement in mediaElements)
				{
					layout.Children.Add(mediaElement);
				}

				// The surfaces are created and shown in these frames
				for (var frame = 0; frame < 4; frame++)
				{
					await WaitForNextFrameAsync(choreographer);
				}

				// An animation moves the views, so the render thread updates the position of their surfaces while the UI thread removes them
				foreach (var mediaElement in mediaElements)
				{
					mediaElement.TranslationY = round % 2 is 0 ? 24 : 0;
				}

				await WaitUntilTheFrameIsDrawnAsync((Android.Views.View)layout.Handler!.PlatformView!);
				BusyWait(TimeSpan.FromMicroseconds(100 * (round % delayStepCount)));

				// The render thread's helper updates the views one after another, so the last one still waits for its update
				foreach (var mediaElement in mediaElements.Reverse())
				{
					layout.Children.Remove(mediaElement);
					removalCount++;
				}

				if (round % 25 is 0)
				{
					Android.Util.Log.Info("CTMSTRESS", $"{mediaElements[0].AndroidViewType}: {removalCount} removals in {stopwatch.Elapsed.TotalSeconds:F0} s");
				}
			}

			Android.Util.Log.Info("CTMSTRESS", $"{mediaElements[0].AndroidViewType}: DONE, {removalCount} removals in {stopwatch.Elapsed.TotalSeconds:F0} s");
		});

		foreach (var mediaElement in mediaElements)
		{
			await DisconnectAsync(mediaElement);
		}

		// Assert
		Assert.True(removalCount > 1000, $"Only {removalCount} removals.");
	}

	static MediaElement CreateElement(int index)
	{
		var mediaElement = new MediaElement();
		AbsoluteLayout.SetLayoutBounds(mediaElement, new Rect(index % columnCount * 100, index / columnCount * 80, 90, 60));
		return mediaElement;
	}

	static Task WaitForNextFrameAsync(Choreographer choreographer)
	{
		var frameSource = new TaskCompletionSource();
		choreographer.PostFrameCallback(new FrameCallback(frameSource));
		return frameSource.Task;
	}

	// Called in a frame callback: the frame's sync barrier holds the runnable back until the traversal has handed the frame to the render thread
	static Task WaitUntilTheFrameIsDrawnAsync(Android.Views.View view)
	{
		var drawnSource = new TaskCompletionSource();
		view.Post(new Runnable(drawnSource.SetResult));
		return drawnSource.Task;
	}

	static void BusyWait(TimeSpan time)
	{
		var start = Stopwatch.GetTimestamp();
		while (Stopwatch.GetElapsedTime(start) < time)
		{
		}
	}

	sealed class FrameCallback(TaskCompletionSource frameSource) : Java.Lang.Object, Choreographer.IFrameCallback
	{
		public void DoFrame(long frameTimeNanos) => frameSource.SetResult();
	}
}
