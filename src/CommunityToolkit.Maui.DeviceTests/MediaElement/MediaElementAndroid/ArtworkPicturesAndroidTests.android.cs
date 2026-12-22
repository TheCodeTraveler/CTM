using System.Diagnostics;
using System.Globalization;
using System.Text;
using Android.OS;
using Android.Views;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using APaint = Android.Graphics.Paint;
using ARect = Android.Graphics.Rect;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY, never for the pull request: pictures of the window that show the artwork change while media stays loaded.
// A test fails only when it cannot take a picture: what the picture shows is written next to it, for a person to judge.
[Category(TestCategory.ArtworkPicturesAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class ArtworkPicturesAndroidTests : MediaElementAndroidTestBase
{
	const int audioSeconds = 120;
	const int pictureWaitTimeout = 20000;

	static readonly AColor artworkAColor = new(220, 0, 0);
	static readonly AColor artworkBColor = new(0, 0, 220);

	[Fact]
	public async Task PicturesOfTheArtworkOfPlayingAudio()
	{
		// Arrange
		using var log = new PictureLog("audio");
		var mediaElement = await CreateAudioElementAsync(showsPlaybackControls: false);
		var artworkB = await CreateArtworkSourceAsync("B", artworkBColor);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForTheMediaAsync(mediaElement, recorder, log);
			var playerView = GetPlayerView(mediaElement);

			// Act & Assert
			await SavePictureAsync(playerView, log, "audio-1-artwork-a", shares => shares.Red > 0.15);

			mediaElement.MetadataArtworkSource = artworkB;
			await SavePictureAsync(playerView, log, "audio-2-artwork-b", shares => shares.Blue > 0.15);

			mediaElement.MetadataArtworkSource = null;
			await SavePictureAsync(playerView, log, "audio-3-no-artwork", shares => shares.Red + shares.Blue < 0.02);
			log.Write($"opened {recorder.OpenedCount} time(s), state {mediaElement.CurrentState}");
		});
	}

	[Fact]
	public async Task PicturesOfTheArtworkOfAPlayingVideo()
	{
		SkipWhereTheVideoDecoderIsUnreliable();

		// Arrange
		using var log = new PictureLog("video");
		var path = await CopyAssetToCacheAsync(videoAsset);
		var artworkA = await CreateArtworkSourceAsync("A", artworkAColor);
		var artworkB = await CreateArtworkSourceAsync("B", artworkBColor);
		SetupProbeBuilder();

		// PixelCopy of a window leaves a hole where a SurfaceView is, so the video needs a TextureView to be in the picture
		var mediaElement = await CreateMediaElementAsync(() => new MediaElement { AndroidViewType = AndroidViewType.TextureView, WidthRequest = 320, HeightRequest = 240 }, element =>
		{
			element.ShouldShowPlaybackControls = false;
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.MetadataArtworkSource = artworkA;
			element.Source = MediaSource.FromFile(path);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForTheMediaAsync(mediaElement, recorder, log);
			var playerView = GetPlayerView(mediaElement);
			await SavePictureAsync(playerView, log, "video-1-artwork-a-set", shares => shares.Colors > 50);

			var artworkDataOfA = GetArtwork(mediaElement);

			// Act
			mediaElement.MetadataArtworkSource = artworkB;
			var wasApplied = await AssertHelpers.Wait(() => !GetArtwork(mediaElement).SequenceEqual(artworkDataOfA), pictureWaitTimeout, 50);
			log.Write($"artwork B applied to the loaded media: {wasApplied}");
			await Task.Delay(1000);

			// Assert
			await SavePictureAsync(playerView, log, "video-2-artwork-b-over-playing-video", shares => shares.Colors > 50);
			log.Write($"opened {recorder.OpenedCount} time(s), state {mediaElement.CurrentState}, {DescribePlayback(mediaElement)}");
		});
	}

	[Fact]
	public async Task PicturesOfTheArtworkInFullScreen()
	{
		// Arrange
		using var log = new PictureLog("fullscreen");

		// The full-screen button belongs to the playback controls, which are switched off again once it was clicked
		var mediaElement = await CreateAudioElementAsync(showsPlaybackControls: true);
		var artworkB = await CreateArtworkSourceAsync("B", artworkBColor);
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForTheMediaAsync(mediaElement, recorder, log);
			var platformView = GetMauiMediaElement(mediaElement);
			var playerView = GetPlayerView(platformView);
			var fullScreenButton = playerView.FindViewById(playerView.Context!.Resources!.GetIdentifier("exo_fullscreen", "id", playerView.Context.PackageName))
				?? throw new InvalidOperationException("The player view has no full-screen button, so there is no full screen to take a picture of.");

			// Act
			fullScreenButton.PerformClick();
			mediaElement.ShouldShowPlaybackControls = false;
			log.Write($"full screen: {mediaElement.FullScreenState}, the player left the MediaElement's view: {platformView.ChildCount is 0}");

			// Assert
			await SavePictureAsync(playerView, log, "fullscreen-1-artwork-a", shares => shares.Red > 0.05);

			mediaElement.MetadataArtworkSource = artworkB;
			await SavePictureAsync(playerView, log, "fullscreen-2-artwork-b", shares => shares.Blue > 0.05);

			mediaElement.ShouldShowPlaybackControls = true;
			fullScreenButton.PerformClick();
		});
	}

	async Task<MediaElement> CreateAudioElementAsync(bool showsPlaybackControls)
	{
		var audioPath = await WriteToCacheAsync(CreateSilentWav(audioSeconds), "silence.wav");
		var artworkA = await CreateArtworkSourceAsync("A", artworkAColor);
		SetupProbeBuilder();
		return await CreateMediaElementAsync(() => new MediaElement { WidthRequest = 320, HeightRequest = 240 }, element =>
		{
			element.ShouldShowPlaybackControls = showsPlaybackControls;
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.MetadataArtworkSource = artworkA;
			element.Source = MediaSource.FromFile(audioPath);
		});
	}

	async Task<MediaSource> CreateArtworkSourceAsync(string letter, AColor background)
	{
		const int side = 320;
		using var bitmap = ABitmap.CreateBitmap(side, side, ABitmap.Config.Argb8888!)!;
		using var canvas = new ACanvas(bitmap);
		using var paint = new APaint { AntiAlias = true, TextSize = 260, TextAlign = APaint.Align.Center, FakeBoldText = true, Color = AColor.White };
		canvas.DrawColor(background);
		canvas.DrawText(letter, side / 2f, (side / 2f) - ((paint.Ascent() + paint.Descent()) / 2), paint);
		using var stream = new MemoryStream();
		bitmap.Compress(ABitmap.CompressFormat.Png!, 100, stream);
		return MediaSource.FromFile(await WriteToCacheAsync(stream.ToArray(), $"artwork-{letter}.png"))!;
	}

	// 8 kHz, mono, 8-bit PCM, where 128 is silence
	static byte[] CreateSilentWav(int seconds)
	{
		const int sampleRate = 8000;
		var samples = new byte[sampleRate * seconds];
		Array.Fill(samples, (byte)128);

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream, Encoding.ASCII);
		writer.Write("RIFF"u8);
		writer.Write(36 + samples.Length);
		writer.Write("WAVEfmt "u8);
		writer.Write(16);
		writer.Write((short)1);
		writer.Write((short)1);
		writer.Write(sampleRate);
		writer.Write(sampleRate);
		writer.Write((short)1);
		writer.Write((short)8);
		writer.Write("data"u8);
		writer.Write(samples.Length);
		writer.Write(samples);
		writer.Flush();
		return stream.ToArray();
	}

	static async Task WaitForTheMediaAsync(MediaElement mediaElement, MediaElementRecorder recorder, PictureLog log)
	{
		var isPlaying = await AssertHelpers.Wait(() => recorder.FailureMessages.Count > 0 || (recorder.OpenedCount > 0 && mediaElement.CurrentState is MediaElementState.Playing), videoWaitTimeout, 50);
		log.Write($"opened and playing: {isPlaying && recorder.FailureMessages.Count is 0}; failures: {string.Join(" | ", recorder.FailureMessages)}; {DescribePlayback(mediaElement)}");
	}

	static async Task SavePictureAsync(PlayerView playerView, PictureLog log, string step, Func<PictureShares, bool> showsWhatIsExpected)
	{
		var waited = Stopwatch.StartNew();
		bool isShown;
		do
		{
			using var candidate = await CopyWindowAsync();
			isShown = showsWhatIsExpected(Measure(candidate, playerView));
			if (!isShown)
			{
				await Task.Delay(200);
			}
		}
		while (!isShown && waited.ElapsedMilliseconds < pictureWaitTimeout);

		// The frame that follows the one that already matched is fully rendered
		await Task.Delay(500);
		using var picture = await CopyWindowAsync();
		var shares = Measure(picture, playerView);
		var fileName = $"artwork-android-{step}.png";
		await using (var file = File.Create(Path.Combine(PictureLog.Folder, fileName)))
		{
			Assert.True(picture.Compress(ABitmap.CompressFormat.Png!, 100, file), $"{fileName} could not be written.");
		}

		log.Write(string.Create(CultureInfo.InvariantCulture,
			$"{fileName}: expected picture seen: {isShown} after {waited.ElapsedMilliseconds} ms; window {picture.Width}x{picture.Height}; player view {playerView.Width}x{playerView.Height}; "
			+ $"red {shares.Red:P0}, blue {shares.Blue:P0}, {shares.Colors} colors in the player view; API {(int)Build.VERSION.SdkInt}"));
	}

	static async Task<ABitmap> CopyWindowAsync()
	{
		var window = MauiPlatform.CurrentActivity?.Window ?? throw new InvalidOperationException("No activity window.");
		var decorView = window.DecorView;
		var bitmap = ABitmap.CreateBitmap(decorView.Width, decorView.Height, ABitmap.Config.Argb8888!)!;
		var copyFinished = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var listener = new PixelCopyListener(copyFinished);
		using var handler = new Handler(Looper.MainLooper!);
		PixelCopy.Request(window, bitmap, listener, handler);
		var result = await copyFinished.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.True(result == (int)PixelCopyResult.Success, $"PixelCopy of the window failed with result {result}.");
		return bitmap;
	}

	static PictureShares Measure(ABitmap picture, PlayerView playerView)
	{
		var location = new int[2];
		playerView.GetLocationInWindow(location);
		using var area = new ARect(location[0], location[1], location[0] + playerView.Width, location[1] + playerView.Height);
		int red = 0, blue = 0, total = 0;
		var colors = new HashSet<int>();
		for (var y = Math.Max(0, area.Top); y < Math.Min(picture.Height, area.Bottom); y += 4)
		{
			for (var x = Math.Max(0, area.Left); x < Math.Min(picture.Width, area.Right); x += 4)
			{
				var argb = picture.GetPixel(x, y);
				var color = new AColor(argb);
				colors.Add(argb);
				total++;
				red += color.R > 180 && color.G < 60 && color.B < 60 ? 1 : 0;
				blue += color.B > 180 && color.R < 60 && color.G < 60 ? 1 : 0;
			}
		}

		return total is 0 ? default : new PictureShares((double)red / total, (double)blue / total, colors.Count);
	}

	readonly record struct PictureShares(double Red, double Blue, int Colors);

	sealed class PixelCopyListener(TaskCompletionSource<int> copyFinished) : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
	{
		public void OnPixelCopyFinished(int copyResult) => copyFinished.TrySetResult(copyResult);
	}

	sealed class PictureLog(string testName) : IDisposable
	{
		readonly Stopwatch time = Stopwatch.StartNew();

		// eng/devices/android.ps1 has xharness copy this folder of the app's external files into the results
		public static string Folder
		{
			get
			{
				var root = MauiPlatform.AppContext.GetExternalFilesDir(null)?.AbsolutePath ?? throw new InvalidOperationException("No external files directory.");
				return Directory.CreateDirectory(Path.Combine(root, "fork-pictures")).FullName;
			}
		}

		public void Write(string line) =>
			File.AppendAllText(Path.Combine(Folder, $"artwork-android-{testName}.txt"), string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} +{time.ElapsedMilliseconds} ms {line}\n"));

		public void Dispose() => Write("end of the test");
	}
}
