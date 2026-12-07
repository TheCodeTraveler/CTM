// FORK ONLY: experiment E3, the end-to-end repro of the Windows MediaElement crash 0xC000027B. Never part of the PR.
// Builder: copy to src/CommunityToolkit.Maui.DeviceTests/MediaElement/MediaElementWindows/ForkOnlyXamlFrameCrashWindowsTests.windows.cs on the
// fork-only branches only, and run its category in its own launch (round2-design.md, section 6). Expected: base ends the app with 0xC000027B
// during this test; fix passes.
using System.Diagnostics;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using BitmapImage = Microsoft.UI.Xaml.Media.Imaging.BitmapImage;
using CompositionTarget = Microsoft.UI.Xaml.Media.CompositionTarget;
using Orientation = Microsoft.UI.Xaml.Controls.Orientation;
using RenderedEventArgs = Microsoft.UI.Xaml.Media.RenderedEventArgs;
using StackPanel = Microsoft.UI.Xaml.Controls.StackPanel;
using WImage = Microsoft.UI.Xaml.Controls.Image;
using WinMediaSource = Windows.Media.Core.MediaSource;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.ForkOnlyXamlFrameCrash)]
[Collection(TestCollections.DisableParallelization)]
public class ForkOnlyXamlFrameCrashWindowsTests : WinMediaTestBase
{
	const int rounds = 3;
	const int playersPerRound = 20;
	const int framesAfterEachRound = 60;
	static readonly TimeSpan frameTimeout = TimeSpan.FromSeconds(60);

	// XAML final-releases the elements of the disposed players inside its frames (UIAffinityReleaseQueue::DoCleanup). With the bug each release
	// pumps messages (a MediaSource made on the thread pool), and a pump that dispatches XAML work queued from another thread during the frame (the
	// images' download and decode results) re-enters XAML's dispatcher, which ends the app with 0xC000027B.
	[Fact]
	public async Task ForkOnlyXamlFramesThatReleaseDisposedHeaderHlsPlayersKeepTheAppRunning()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await using var hlsServer = WinMediaHls.StartServer(WinMediaHls.VodPlaylist, request => request.Path == "/hls/seg0.ts" ? new WinMediaResponse { Body = [0, 1, 2, 3] } : null);
		var artwork = WinMediaAssets.ReadArtworkBytes();
		await using var imageServer = new WinMediaHttpServer
		{
			Handler = request => request.Path.StartsWith("/good/", StringComparison.Ordinal)
				? WinMediaResponse.ServeBytes(request, artwork, "image/png")
				: new WinMediaResponse { Headers = [("Content-Type", "image/png")], Body = [0, 1, 2, 3] },
		}.Start();
		var playlistUri = hlsServer.UriFor(WinMediaHls.PlaylistPath);

		var stress = await InvokeOnMainThreadAsync(() => ForkOnlyFrameStress.Start(frame => imageServer.UriFor(frame % 2 is 0 ? $"good/{frame}.png" : $"bad/{frame}.png")));
		var hostingEndedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var hostingTask = HostAsync(stress.Host, _ => hostingEndedSource.Task);
		var adaptivePlayers = 0;
		try
		{
			await WaitForDrawnFramesAsync(stress, 10);
			for (var round = 0; round < rounds; round++)
			{
				for (var player = 0; player < playersPerRound; player++)
				{
					if (await DisposeAHeaderHlsPlayerAndDropItsElementAsync(playlistUri))
					{
						adaptivePlayers++;
					}
				}

				await CollectGarbageAsync();
				await WaitForDrawnFramesAsync(stress, framesAfterEachRound);
			}
		}
		finally
		{
			await InvokeOnMainThreadAsync(stress.Dispose);
			hostingEndedSource.SetResult();
			await hostingTask;
		}

		var (openedImages, failedImages, drawnFrames) = await InvokeOnMainThreadAsync(() => (stress.OpenedImages, stress.FailedImages, stress.DrawnFrames));
		Assert.Equal(rounds * playersPerRound, adaptivePlayers);
		Assert.True(openedImages > 0 && failedImages > 0, $"E3: the images gave XAML too little work from other threads ({openedImages} opened, {failedImages} failed, {drawnFrames} frames).");
	}

	// Disposes the way MauiMediaElement.Dispose does, which leaves the MediaSource in the element, and keeps no reference to the element.
	async Task<bool> DisposeAHeaderHlsPlayerAndDropItsElementAsync(Uri playlistUri)
	{
		var view = await InvokeOnMainThreadAsync(() =>
		{
			var source = new UriMediaSource { Uri = playlistUri };
			source.HttpHeaders["X-Device-Test"] = "42";
			var created = new MediaElement { Source = source };
			_ = created.Dispatcher;
			return created;
		});
		RegisterCleanup(view.Dispose);

		return await InvokeOnMainThreadAsync(async () =>
		{
			var manager = new WinMediaManager(MauiContext, view, TestDispatcher.Current);
			var element = manager.CreatePlatformView();
			var player = element.MediaPlayer;
			await manager.UpdateSource();
			var isAdaptive = element.Source is WinMediaSource mediaSource && mediaSource.AdaptiveMediaSource is not null;

			manager.Dispose();
			ReleasePlayer(player, element);
			return isAdaptive;
		});
	}

	static async Task WaitForDrawnFramesAsync(ForkOnlyFrameStress stress, int frameCount)
	{
		var framesDrawnTask = await InvokeOnMainThreadAsync<Task>(() => stress.WaitForDrawnFramesAsync(frameCount));
		await framesDrawnTask.WaitAsync(frameTimeout);
	}

	static Task CollectGarbageAsync() => Task.Run(static () =>
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	});

	// Every member runs on the UI thread.
	sealed class ForkOnlyFrameStress : IDisposable
	{
		static readonly TimeSpan spinPerFrame = TimeSpan.FromMilliseconds(25);

		readonly WImage[] images;
		readonly Func<int, Uri> imageUri;

		TaskCompletionSource framesDrawnSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int framesLeftToDraw;
		int renderingFrames;

		ForkOnlyFrameStress(StackPanel host, WImage[] images, Func<int, Uri> imageUri)
		{
			Host = host;
			this.images = images;
			this.imageUri = imageUri;
		}

		public StackPanel Host { get; }

		public int DrawnFrames { get; private set; }

		public int OpenedImages { get; private set; }

		public int FailedImages { get; private set; }

		public static ForkOnlyFrameStress Start(Func<int, Uri> imageUri)
		{
			var images = Enumerable.Range(0, 8).Select(static _ => new WImage { Width = 16, Height = 16 }).ToArray();
			var host = new StackPanel { Orientation = Orientation.Horizontal, Width = 16 * images.Length, Height = 16 };
			var stress = new ForkOnlyFrameStress(host, images, imageUri);
			foreach (var image in images)
			{
				image.ImageOpened += (_, _) => stress.OpenedImages++;
				image.ImageFailed += (_, _) => stress.FailedImages++;
				host.Children.Add(image);
			}

			CompositionTarget.Rendering += stress.OnRendering;
			CompositionTarget.Rendered += stress.OnRendered;
			return stress;
		}

		public Task WaitForDrawnFramesAsync(int frameCount)
		{
			framesLeftToDraw = frameCount;
			framesDrawnSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
			return framesDrawnSource.Task;
		}

		public void Dispose()
		{
			CompositionTarget.Rendering -= OnRendering;
			CompositionTarget.Rendered -= OnRendered;
		}

		void OnRendering(object? sender, object e)
		{
			// Each image keeps its source for eight frames, long enough to download and decode it; the result reaches the UI thread as XAML work
			// queued from another thread.
			images[renderingFrames % images.Length].Source = new BitmapImage(imageUri(renderingFrames));
			renderingFrames++;

			// The results of the earlier frames' images arrive while this frame still runs, before XAML releases its queue later in the frame.
			var spinning = Stopwatch.StartNew();
			while (spinning.Elapsed < spinPerFrame)
			{
				Thread.SpinWait(100);
			}
		}

		void OnRendered(object? sender, RenderedEventArgs e)
		{
			DrawnFrames++;
			framesLeftToDraw--;
			if (framesLeftToDraw is 0)
			{
				framesDrawnSource.TrySetResult();
			}
		}
	}
}