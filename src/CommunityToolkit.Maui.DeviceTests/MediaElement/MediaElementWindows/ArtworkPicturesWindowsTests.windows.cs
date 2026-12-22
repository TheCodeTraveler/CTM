using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.DirectX;
using Application = Microsoft.Maui.Controls.Application;
using MediaPlayerElement = Microsoft.UI.Xaml.Controls.MediaPlayerElement;
using Window = Microsoft.Maui.Controls.Window;
using WinColor = Windows.UI.Color;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY, never for the pull request: pictures of the real screen that show the artwork change while media stays loaded.
// A test fails only when it cannot take a picture: what the picture shows is written next to it, for a person to judge.
[Category(TestCategory.ArtworkPicturesWindows)]
[Collection(TestCollections.DisableParallelization)]
public class ArtworkPicturesWindowsTests : WinMediaTestBase
{
	const int audioSeconds = 120;
	const int pictureWaitTimeout = 20000;

	[Fact]
	public async Task PicturesOfTheArtworkOfPlayingAudio()
	{
		// Arrange
		await RequireMediaPlayerAsync();
		await RequireDecoderAsync();
		var audioPath = WriteTemporaryFile("silence.wav", CreateSilentWav(audioSeconds));
		var artworkA = await CreateArtworkSourceAsync("A", WinColor.FromArgb(255, 220, 0, 0));
		var artworkB = await CreateArtworkSourceAsync("B", WinColor.FromArgb(255, 0, 0, 220));

		// Act & Assert
		await RunInAWindowAsync("audio", artworkA, MediaSource.FromFile(audioPath)!, async screen =>
		{
			await screen.SavePictureAsync("audio-1-artwork-a", shares => shares.Red > 0.15);

			screen.MediaElement.MetadataArtworkSource = artworkB;
			await screen.SavePictureAsync("audio-2-artwork-b", shares => shares.Blue > 0.15);

			screen.MediaElement.MetadataArtworkSource = null;
			await screen.SavePictureAsync("audio-3-no-artwork", shares => shares.Red + shares.Blue < 0.02);
		});
	}

	[Fact]
	public async Task PicturesOfTheArtworkOfAPlayingVideo()
	{
		// Arrange
		// No RequireVideoRenderingAsync: the CI jobs declare rendering missing without asking the runner, and the pictures are how to find out
		await RequireMediaPlayerAsync();
		await RequireDecoderAsync();
		var artworkA = await CreateArtworkSourceAsync("A", WinColor.FromArgb(255, 220, 0, 0));
		var artworkB = await CreateArtworkSourceAsync("B", WinColor.FromArgb(255, 0, 0, 220));

		await RunInAWindowAsync("video", artworkA, MediaSource.FromResource(WinMediaAssets.VideoRelativePath)!, async screen =>
		{
			screen.Log($"VideoRendering probe: {await WinMediaProbe.VideoRenderingUnavailableReason ?? "this runner renders video"}");
			await screen.SavePictureAsync("video-1-artwork-a-set", shares => shares.Colors > 50);

			// Act
			screen.MediaElement.MetadataArtworkSource = artworkB;
			await Task.Delay(TimeSpan.FromSeconds(2));

			// Assert
			await screen.SavePictureAsync("video-2-artwork-b-over-playing-video", shares => shares.Colors > 50);
		});
	}

	// The CI runners have no audio device, so audio never opens there. The player also shows its poster when it has no media of its own to show.
	[Fact]
	public async Task PicturesOfThePosterOfAPlayerWithoutAPicture()
	{
		// Arrange
		await RequireMediaPlayerAsync();
		await RequireDecoderAsync();
		var artworkA = await CreateArtworkSourceAsync("A", WinColor.FromArgb(255, 220, 0, 0));
		var artworkB = await CreateArtworkSourceAsync("B", WinColor.FromArgb(255, 0, 0, 220));

		// Act & Assert
		await RunInAWindowAsync("poster", artworkA, MediaSource.FromResource(WinMediaAssets.VideoRelativePath)!, async screen =>
		{
			screen.TakeTheVideoAway();
			await screen.SavePictureAsync("poster-1-artwork-a", shares => shares.Red > 0.15);

			screen.MediaElement.MetadataArtworkSource = artworkB;
			await screen.SavePictureAsync("poster-2-artwork-b", shares => shares.Blue > 0.15);

			screen.MediaElement.MetadataArtworkSource = null;
			await screen.SavePictureAsync("poster-3-no-artwork", shares => shares.Red + shares.Blue < 0.02);
		});
	}

	static async Task RunInAWindowAsync(string testName, MediaSource artwork, MediaSource source, Func<PlayerOnScreen, Task> takePictures)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			// The window makes itself Essentials' active window, which DeviceDisplay reads in later tests, and closing it doesn't undo that
			var activeWindowBefore = WindowStateManager.Default.GetActiveWindow();
			var application = Application.Current ?? throw new InvalidOperationException("The runner has no .NET MAUI application.");
			var mediaElement = new MediaElement
			{
				ShouldShowPlaybackControls = false,
				ShouldAutoPlay = true,
				ShouldLoopPlayback = true,
				ShouldMute = true,
				MetadataArtworkSource = artwork,
				Source = source,
				WidthRequest = 320,
				HeightRequest = 240
			};
			var page = new ContentPage
			{
				BackgroundColor = Colors.White,
				Content = new VerticalStackLayout { Padding = 24, Children = { mediaElement } }
			};
			var window = new Window(page) { Title = "Artwork pictures", X = 80, Y = 60, Width = 640, Height = 480 };

			try
			{
				application.OpenWindow(window);
				await page.OnLoadedAsync(TimeSpan.FromSeconds(20));
				var platformWindow = (Microsoft.UI.Xaml.Window)(window.Handler?.PlatformView ?? throw new InvalidOperationException("The window has no platform window."));
				if (platformWindow.AppWindow.Presenter is OverlappedPresenter presenter)
				{
					presenter.IsAlwaysOnTop = true;
				}

				var screen = new PlayerOnScreen(testName, mediaElement, platformWindow);
				await screen.WaitForTheMediaAsync();
				await takePictures(screen);
				screen.Log($"end of the test; state {mediaElement.CurrentState}");
			}
			finally
			{
				page.DisconnectHandlers();
				application.CloseWindow(window);
				if (activeWindowBefore is not null)
				{
					WindowStateManager.Default.OnPlatformWindowInitialized(activeWindowBefore);
				}
			}
		});
	}

	static string PictureFolder
	{
		get
		{
			var results = Path.GetDirectoryName(HeadlessTestRunner.TestResultsFile) is string { Length: > 0 } folder ? folder : Path.GetTempPath();
			return Directory.CreateDirectory(Path.Combine(results, "fork-pictures")).FullName;
		}
	}

	string WriteTemporaryFile(string fileName, byte[] content)
	{
		var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{fileName}");
		File.WriteAllBytes(path, content);
		RegisterCleanup(() =>
		{
			try
			{
				File.Delete(path);
			}
			catch (IOException)
			{
				// The closed player can still hold the file for a moment, and the cache folder is disposable
			}
		});
		return path;
	}

	async Task<MediaSource> CreateArtworkSourceAsync(string letter, WinColor background)
	{
		const int side = 320;
		var path = WriteTemporaryFile($"artwork-{letter}.png", []);
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), side, side, 96);
		using (var drawing = target.CreateDrawingSession())
		{
			using var format = new CanvasTextFormat
			{
				FontFamily = "Segoe UI",
				FontSize = 240,
				FontWeight = Microsoft.UI.Text.FontWeights.Bold,
				HorizontalAlignment = CanvasHorizontalAlignment.Center,
				VerticalAlignment = CanvasVerticalAlignment.Center
			};
			drawing.Clear(background);
			drawing.DrawText(letter, new Windows.Foundation.Rect(0, 0, side, side), WinColor.FromArgb(255, 255, 255, 255), format);
		}

		await target.SaveAsync(path, CanvasBitmapFileFormat.Png);
		return MediaSource.FromFile(path)!;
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

	readonly record struct PictureShares(double Red, double Blue, int Colors);

	sealed record ScreenPicture(byte[] Pixels, int Width, int Height);

	sealed class PlayerOnScreen(string testName, MediaElement mediaElement, Microsoft.UI.Xaml.Window platformWindow)
	{
		readonly Stopwatch time = Stopwatch.StartNew();
		readonly MediaPlayerElement player = WinMediaHandler.GetPlayerElement((MauiMediaElement)(mediaElement.Handler?.PlatformView ?? throw new InvalidOperationException("The media element has no platform view.")));
		readonly nint windowHandle = WinMediaWindowing.GetHandle(platformWindow);

		public MediaElement MediaElement => mediaElement;

		public void Log(string line) =>
			File.AppendAllText(Path.Combine(PictureFolder, $"artwork-windows-{testName}.txt"), string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} +{time.ElapsedMilliseconds} ms {line}\n"));

		// Only the native player loses its media: the MediaElement keeps its Source, so a change of the artwork updates the media that opened
		public void TakeTheVideoAway()
		{
			Log($"poster before the video is taken away: {DescribePoster()}");
			player.SetMediaPlayer(new Windows.Media.Playback.MediaPlayer());
		}

		string DescribePoster() => (player.PosterSource is BitmapImage poster ? $"{poster.PixelWidth}x{poster.PixelHeight}" : "none")
			+ $", poster image in the template: {FindPosterImage(player)?.Visibility.ToString() ?? "not found"}";

		static Microsoft.UI.Xaml.Controls.Image? FindPosterImage(Microsoft.UI.Xaml.DependencyObject parent)
		{
			for (var index = 0; index < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
			{
				var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, index);
				if ((child as Microsoft.UI.Xaml.Controls.Image ?? FindPosterImage(child)) is Microsoft.UI.Xaml.Controls.Image image)
				{
					return image;
				}
			}

			return null;
		}

		public async Task WaitForTheMediaAsync()
		{
			var isPlaying = await AssertHelpers.Wait(() => mediaElement.CurrentState is MediaElementState.Playing, decodeTimeoutMilliseconds, 50);
			var isForeground = await WinMediaWindowing.TryBringToForegroundAsync(windowHandle);
			Log($"playing: {isPlaying}, state {mediaElement.CurrentState}; window in front: {isForeground} ({WinMediaWindowing.DescribeForegroundWindow()})");
		}

		public async Task SavePictureAsync(string step, Func<PictureShares, bool> showsWhatIsExpected)
		{
			var waited = Stopwatch.StartNew();
			var isShown = false;
			while (!isShown && waited.ElapsedMilliseconds < pictureWaitTimeout)
			{
				isShown = CaptureScreen(out _) is ScreenPicture candidate && showsWhatIsExpected(Measure(candidate));
				await Task.Delay(300);
			}

			await Task.Delay(500);
			var picture = CaptureScreen(out var captureError);
			var fileName = $"artwork-windows-{step}";

			// XAML's own rendering: it has the poster but never the video, and it works where the screen cannot be read
			var rendered = new RenderTargetBitmap();
			await rendered.RenderAsync(player);
			if (rendered.PixelWidth > 0)
			{
				var buffer = await rendered.GetPixelsAsync();
				var renderedPixels = new byte[buffer.Length];
				using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(buffer))
				{
					reader.ReadBytes(renderedPixels);
				}

				await SavePixelsAsync(renderedPixels, rendered.PixelWidth, rendered.PixelHeight, $"{fileName}-rendered-player.png");
			}

			Log($"{fileName}-rendered-player.png: {rendered.PixelWidth}x{rendered.PixelHeight}; poster {DescribePoster()}");
			Assert.True(picture is not null, $"{fileName}.png: {captureError}");

			await SavePixelsAsync(picture.Pixels, picture.Width, picture.Height, $"{fileName}.png");
			var shares = Measure(picture);
			var bounds = GetPlayerBoundsOnScreen();
			Log(string.Create(CultureInfo.InvariantCulture,
				$"{fileName}.png: expected picture seen: {isShown} after {waited.ElapsedMilliseconds} ms; screen {picture.Width}x{picture.Height}; player on the screen {bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height}; "
				+ $"red {shares.Red:P0}, blue {shares.Blue:P0}, {shares.Colors} colors in the player; {mediaElement.CurrentState} at {player.MediaPlayer.PlaybackSession.Position}; {WinMediaWindowing.DescribeForegroundWindow()}"));
		}

		static async Task SavePixelsAsync(byte[] pixels, int width, int height, string fileName)
		{
			using var bitmap = CanvasBitmap.CreateFromBytes(CanvasDevice.GetSharedDevice(), pixels, width, height, DirectXPixelFormat.B8G8R8A8UIntNormalized);
			await bitmap.SaveAsync(Path.Combine(PictureFolder, fileName), CanvasBitmapFileFormat.Png);
		}

		Windows.Graphics.RectInt32 GetPlayerBoundsOnScreen()
		{
			var scale = player.XamlRoot.RasterizationScale;
			var bounds = player.TransformToVisual(null).TransformBounds(new Windows.Foundation.Rect(0, 0, player.ActualWidth, player.ActualHeight));
			var clientOrigin = new ScreenPoint();
			ClientToScreen(windowHandle, ref clientOrigin);
			return new Windows.Graphics.RectInt32(clientOrigin.X + (int)(bounds.X * scale), clientOrigin.Y + (int)(bounds.Y * scale), (int)(bounds.Width * scale), (int)(bounds.Height * scale));
		}

		PictureShares Measure(ScreenPicture picture)
		{
			var bounds = GetPlayerBoundsOnScreen();
			int red = 0, blue = 0, total = 0;
			var colors = new HashSet<int>();
			for (var y = Math.Max(0, bounds.Y); y < Math.Min(picture.Height, bounds.Y + bounds.Height); y += 2)
			{
				for (var x = Math.Max(0, bounds.X); x < Math.Min(picture.Width, bounds.X + bounds.Width); x += 2)
				{
					var offset = ((y * picture.Width) + x) * 4;
					byte b = picture.Pixels[offset], g = picture.Pixels[offset + 1], r = picture.Pixels[offset + 2];
					colors.Add((r << 16) | (g << 8) | b);
					total++;
					red += r > 180 && g < 60 && b < 60 ? 1 : 0;
					blue += b > 180 && r < 60 && g < 60 ? 1 : 0;
				}
			}

			return total is 0 ? default : new PictureShares((double)red / total, (double)blue / total, colors.Count);
		}

		// BitBlt of the screen has what the desktop window manager composed, video included
		static ScreenPicture? CaptureScreen(out string error)
		{
			const int sourceCopy = 0x00CC0020;
			const int captureLayeredWindows = 0x40000000;

			error = string.Empty;
			var width = GetSystemMetrics(0);
			var height = GetSystemMetrics(1);
			var screenContext = GetDC(0);
			var pictureContext = CreateCompatibleDC(screenContext);
			var bitmap = CreateCompatibleBitmap(screenContext, width, height);
			var previousBitmap = SelectObject(pictureContext, bitmap);
			try
			{
				if (!BitBlt(pictureContext, 0, 0, width, height, screenContext, 0, 0, sourceCopy | captureLayeredWindows))
				{
					error = string.Create(CultureInfo.InvariantCulture, $"BitBlt of the screen failed with error {Marshal.GetLastPInvokeError()}.");
					return null;
				}

				SelectObject(pictureContext, previousBitmap);
				var pixels = new byte[width * height * 4];
				var format = new BitmapFormat { HeaderSize = 40, Width = width, Height = -height, Planes = 1, BitsPerPixel = 32 };
				if (GetDIBits(pictureContext, bitmap, 0, (uint)height, pixels, ref format, 0) is 0)
				{
					error = string.Create(CultureInfo.InvariantCulture, $"GetDIBits failed with error {Marshal.GetLastPInvokeError()}.");
					return null;
				}

				// GDI leaves the alpha channel at 0
				for (var alpha = 3; alpha < pixels.Length; alpha += 4)
				{
					pixels[alpha] = 255;
				}

				return new ScreenPicture(pixels, width, height);
			}
			finally
			{
				SelectObject(pictureContext, previousBitmap);
				DeleteObject(bitmap);
				DeleteDC(pictureContext);
				ReleaseDC(0, screenContext);
			}
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	struct ScreenPoint
	{
		public int X;
		public int Y;
	}

	// BITMAPINFO with room for a color table, which GetDIBits may write
	[StructLayout(LayoutKind.Sequential, Size = 40 + (256 * 4))]
	struct BitmapFormat
	{
		public uint HeaderSize;
		public int Width;
		public int Height;
		public ushort Planes;
		public ushort BitsPerPixel;
	}

	[DllImport("user32.dll")]
	static extern int GetSystemMetrics(int index);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool ClientToScreen(nint windowHandle, ref ScreenPoint point);

	[DllImport("user32.dll")]
	static extern nint GetDC(nint windowHandle);

	[DllImport("user32.dll")]
	static extern int ReleaseDC(nint windowHandle, nint deviceContext);

	[DllImport("gdi32.dll")]
	static extern nint CreateCompatibleDC(nint deviceContext);

	[DllImport("gdi32.dll")]
	static extern nint CreateCompatibleBitmap(nint deviceContext, int width, int height);

	[DllImport("gdi32.dll")]
	static extern nint SelectObject(nint deviceContext, nint graphicsObject);

	[DllImport("gdi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, int operation);

	[DllImport("gdi32.dll", SetLastError = true)]
	static extern int GetDIBits(nint deviceContext, nint bitmap, uint firstLine, uint lineCount, byte[] pixels, ref BitmapFormat format, uint usage);

	[DllImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool DeleteObject(nint graphicsObject);

	[DllImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool DeleteDC(nint deviceContext);
}
