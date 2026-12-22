using System.Diagnostics;
using System.Globalization;
using System.Text;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using CoreGraphics;
using Foundation;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY, never for the pull request: pictures of the window that show the artwork change while media stays loaded.
// A test fails only when it cannot take a picture: what the picture shows is written next to it, for a person to judge.
[Category(TestCategory.ArtworkPicturesApple)]
[Collection(TestCollections.DisableParallelization)]
public class ArtworkPicturesAppleTests : AppleMediaElementTestBase
{
	const int audioSeconds = 120;
	const int pictureWaitTimeout = 20000;

	static readonly string platformName = OperatingSystem.IsMacCatalyst() ? "maccatalyst" : "ios";

	[Fact]
	public async Task PicturesOfTheArtworkOfPlayingAudio()
	{
		// Arrange
		SetupApple();
		using var log = new PictureLog("audio");
		var audioPath = WriteToCache("silence.wav", CreateSilentWav(audioSeconds));
		var artworkA = CreateArtworkSource("A", UIColor.FromRGB(220, 0, 0));
		var artworkB = CreateArtworkSource("B", UIColor.FromRGB(0, 0, 220));
		var mediaElement = CreatePictureElement(artworkA, MediaSource.FromFile(audioPath)!);
		var events = new MediaElementEvents(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitForTheMediaAsync(mediaElement, events, log);
			var playerView = (UIView)handler.PlatformView!;

			// Act & Assert
			await SavePictureAsync(playerView, log, "audio-1-artwork-a", shares => shares.Red > 0.15);

			mediaElement.MetadataArtworkSource = artworkB;
			await SavePictureAsync(playerView, log, "audio-2-artwork-b", shares => shares.Blue > 0.15);

			mediaElement.MetadataArtworkSource = null;
			await SavePictureAsync(playerView, log, "audio-3-no-artwork", shares => shares.Red + shares.Blue < 0.02);
			log.Write($"opened {events.Opened} time(s), state {mediaElement.CurrentState}");
		});
	}

	[Fact]
	public async Task PicturesOfTheArtworkOfAPlayingVideo()
	{
		// Arrange
		SetupApple();
		using var log = new PictureLog("video");
		var artworkA = CreateArtworkSource("A", UIColor.FromRGB(220, 0, 0));
		var artworkB = CreateArtworkSource("B", UIColor.FromRGB(0, 0, 220));
		var mediaElement = CreatePictureElement(artworkA, ResourceSource(VideoResource));
		var events = new MediaElementEvents(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitForTheMediaAsync(mediaElement, events, log);
			var playerView = (UIView)handler.PlatformView!;
			await SavePictureAsync(playerView, log, "video-1-artwork-a-set", shares => shares.Colors > 50);

			// Act
			mediaElement.MetadataArtworkSource = artworkB;
			await DrainMainQueueAsync();
			await handler.Manager!.PosterUpdateTask.WaitAsync(TimeSpan.FromSeconds(20));
			await Task.Delay(1000);
			log.Write($"views in the content overlay (a poster would be one): {handler.Manager.NativePlayerViewController?.ContentOverlayView?.Subviews.Length}");

			// Assert
			await SavePictureAsync(playerView, log, "video-2-artwork-b-over-playing-video", shares => shares.Colors > 50);
			log.Write($"opened {events.Opened} time(s), state {mediaElement.CurrentState}, position {mediaElement.Position}");
		});
	}

	static MediaElement CreatePictureElement(MediaSource artwork, MediaSource source) => new()
	{
		WidthRequest = 320,
		HeightRequest = 240,
		ShouldShowPlaybackControls = false,
		ShouldAutoPlay = true,
		ShouldLoopPlayback = true,
		MetadataArtworkSource = artwork,
		Source = source
	};

	static string WriteToCache(string fileName, byte[] content)
	{
		var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{fileName}");
		File.WriteAllBytes(path, content);
		return path;
	}

	static MediaSource CreateArtworkSource(string letter, UIColor background)
	{
		const int side = 320;
		var size = new CGSize(side, side);
		using var renderer = new UIGraphicsImageRenderer(size, new UIGraphicsImageRendererFormat { Scale = 1, Opaque = true });
		using var image = renderer.CreateImage(context =>
		{
			background.SetFill();
			context.FillRect(new CGRect(CGPoint.Empty, size));
			using var text = new NSString(letter);
			var attributes = new UIStringAttributes { Font = UIFont.BoldSystemFontOfSize(260), ForegroundColor = UIColor.White };
			var textSize = text.GetSizeUsingAttributes(attributes);
			text.DrawString(new CGPoint((side - textSize.Width) / 2, (side - textSize.Height) / 2), attributes);
		});

		using var png = image.AsPNG()!;
		return MediaSource.FromFile(WriteToCache($"artwork-{letter}.png", png.ToArray()))!;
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

	static async Task WaitForTheMediaAsync(MediaElement mediaElement, MediaElementEvents events, PictureLog log)
	{
		var isPlaying = await AssertHelpers.Wait(() => events.Failures.Count > 0 || (events.Opened > 0 && mediaElement.CurrentState is MediaElementState.Playing), pictureWaitTimeout, 50);
		log.Write($"opened and playing: {isPlaying && events.Failures.Count is 0}; state {mediaElement.CurrentState}; failures: {string.Join(" | ", events.Failures)}");
	}

	static async Task SavePictureAsync(UIView playerView, PictureLog log, string step, Func<PictureShares, bool> showsWhatIsExpected)
	{
		var waited = Stopwatch.StartNew();
		bool isShown;
		do
		{
			using var candidate = DrawWindow(playerView, out _);
			isShown = showsWhatIsExpected(Measure(candidate, playerView));
			if (!isShown)
			{
				await Task.Delay(200);
			}
		}
		while (!isShown && waited.ElapsedMilliseconds < pictureWaitTimeout);

		await Task.Delay(500);
		using var picture = DrawWindow(playerView, out var isDrawn);
		var shares = Measure(picture, playerView);
		var fileName = $"artwork-{platformName}-{step}.png";
		using var png = picture.AsPNG() ?? throw new InvalidOperationException($"{fileName} could not be encoded.");
		File.WriteAllBytes(Path.Combine(PictureLog.Folder, fileName), png.ToArray());
		Assert.True(isDrawn, $"UIKit could not draw the window for {fileName}.");

		log.Write(string.Create(CultureInfo.InvariantCulture,
			$"{fileName}: expected picture seen: {isShown} after {waited.ElapsedMilliseconds} ms; window {picture.Size.Width}x{picture.Size.Height}; player view {playerView.Bounds.Width}x{playerView.Bounds.Height}; "
			+ $"red {shares.Red:P0}, blue {shares.Blue:P0}, {shares.Colors} colors in the player view; {UIDevice.CurrentDevice.SystemName} {UIDevice.CurrentDevice.SystemVersion}"));

		await SaveScreenPictureAsync(log, $"artwork-{platformName}-{step}-screen");
	}

	// DrawViewHierarchy can leave the video layer black, so on CI the script that runs the app also takes a picture of the screen when asked
	static async Task SaveScreenPictureAsync(PictureLog log, string name)
	{
		if (Environment.GetEnvironmentVariable("CTM_SCREEN_PICTURES") is not "1")
		{
			return;
		}

		var requestPath = Path.Combine(PictureLog.Folder, $"{name}.request");
		File.WriteAllText(requestPath, string.Empty);
		var isTaken = await AssertHelpers.Wait(() => !File.Exists(requestPath), 30000, 100);
		log.Write($"{name}.png: picture of the screen taken by the script: {isTaken && File.Exists(Path.Combine(PictureLog.Folder, $"{name}.png"))}");
		File.Delete(requestPath);
	}

	static UIImage DrawWindow(UIView playerView, out bool isDrawn)
	{
		var window = playerView.Window ?? throw new InvalidOperationException("The player is in no window.");
		var didDraw = false;
		using var renderer = new UIGraphicsImageRenderer(window.Bounds.Size, new UIGraphicsImageRendererFormat { Scale = 1, PreferredRange = UIGraphicsImageRendererFormatRange.Standard });
		var image = renderer.CreateImage(_ => didDraw = window.DrawViewHierarchy(window.Bounds, true));
		isDrawn = didDraw;
		return image;
	}

	static PictureShares Measure(UIImage picture, UIView playerView)
	{
		var cgImage = picture.CGImage ?? throw new InvalidOperationException("The picture has no pixels.");
		var width = (int)cgImage.Width;
		var height = (int)cgImage.Height;
		var pixels = new byte[width * height * 4];
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(pixels, width, height, 8, width * 4, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		context.DrawImage(new CGRect(0, 0, width, height), cgImage);

		var area = playerView.ConvertRectToView(playerView.Bounds, playerView.Window);
		int red = 0, blue = 0, total = 0;
		var colors = new HashSet<int>();
		for (var y = Math.Max(0, (int)area.Top); y < Math.Min(height, (int)area.Bottom); y += 2)
		{
			for (var x = Math.Max(0, (int)area.Left); x < Math.Min(width, (int)area.Right); x += 2)
			{
				var offset = ((y * width) + x) * 4;
				byte r = pixels[offset], g = pixels[offset + 1], b = pixels[offset + 2];
				colors.Add((r << 16) | (g << 8) | b);
				total++;
				red += r > 180 && g < 60 && b < 60 ? 1 : 0;
				blue += b > 180 && r < 60 && g < 60 ? 1 : 0;
			}
		}

		return total is 0 ? default : new PictureShares((double)red / total, (double)blue / total, colors.Count);
	}

	readonly record struct PictureShares(double Red, double Blue, int Colors);

	sealed class PictureLog(string testName) : IDisposable
	{
		readonly Stopwatch time = Stopwatch.StartNew();

		// eng/devices/devices-shared.ps1 names a folder inside the results; the simulator and Mac Catalyst apps write to the host's disk
		public static string Folder =>
			Directory.CreateDirectory(Environment.GetEnvironmentVariable("CTM_PICTURE_DIRECTORY") is string { Length: > 0 } folder ? folder : Path.Combine(FileSystem.CacheDirectory, "fork-pictures")).FullName;

		public void Write(string line) =>
			File.AppendAllText(Path.Combine(Folder, $"artwork-{platformName}-{testName}.txt"), string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} +{time.ElapsedMilliseconds} ms {line}\n"));

		public void Dispose() => Write($"end of the test; folder {Folder}");
	}
}
