using System.Diagnostics;
using Android.Views;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Java.Lang;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY: tries to reproduce the native crash of SurfaceView.updateSurfacePosition_renderWorker (AOSP 2cafd8b44d0b)
[Category(TestCategory.MediaElementRemovalStress)]
public class MediaElementRemovalStressTests : MediaElementAndroidTestBase
{
#if CTM_STRESS_TEXTUREVIEW
	const AndroidViewType viewType = AndroidViewType.TextureView;
#else
	const AndroidViewType viewType = AndroidViewType.SurfaceView;
#endif

	const int elementCount = 4;
	const int delayStepCount = 16;
	static readonly TimeSpan duration = TimeSpan.FromMinutes(2);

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
				BusyWait(TimeSpan.FromMicroseconds(250 * (round % delayStepCount)));

				foreach (var mediaElement in mediaElements)
				{
					layout.Children.Remove(mediaElement);
					removalCount++;
				}

				if (round % 100 is 0)
				{
					Android.Util.Log.Info("CTMSTRESS", $"{viewType}: {removalCount} removals in {stopwatch.Elapsed.TotalSeconds:F0} s");
				}
			}

			Android.Util.Log.Info("CTMSTRESS", $"{viewType}: DONE, {removalCount} removals in {stopwatch.Elapsed.TotalSeconds:F0} s");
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
		var mediaElement = new MediaElement { AndroidViewType = viewType };
		AbsoluteLayout.SetLayoutBounds(mediaElement, new Rect(0, index * 110, 200, 100));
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
