using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Windows.Graphics.Imaging;
using WElementTheme = Microsoft.UI.Xaml.ElementTheme;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRenderTargetBitmap = Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap;

namespace CommunityToolkit.Maui.DeviceTests;

// Fork-only: saves pictures of the popovers for a person to look at. Never part of the PR
public partial class PopoverTests
{
	[Theory]
	[InlineData("top", false)]
	[InlineData("bottom", false)]
	[InlineData("leading", false)]
	[InlineData("trailing", false)]
	[InlineData("window-edge", false)]
	[InlineData("red-translucent", false)]
	[InlineData("top", true)]
	[InlineData("bottom", true)]
	[InlineData("leading", true)]
	[InlineData("trailing", true)]
	[InlineData("window-edge", true)]
	[InlineData("red-translucent", true)]
	public Task ASnapshotOfThePopoverIsSaved(string scenario, bool isDarkTheme) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var folder = Path.GetDirectoryName(HeadlessTestRunner.TestResultsFile);
		Skip.If(string.IsNullOrEmpty(folder), "There is no results folder in a visual run.");
		var root = (anchor.Handler?.PlatformView as WFrameworkElement)?.XamlRoot?.Content as WFrameworkElement ?? throw new InvalidOperationException("The anchor is not in a window.");
		root.RequestedTheme = isDarkTheme ? WElementTheme.Dark : WElementTheme.Light;
		await Task.Delay(300);

		var popover = CreatePopover(out var getPresenter, new VerticalStackLayout { Children = { new Label { Text = "Popover content" }, new Label { Text = "A second line of text" } } });
		popover.Padding = 12;
		if (scenario is "red-translucent")
		{
			popover.BackgroundColor = Colors.Red.WithAlpha(0.5f);
		}

		var placement = scenario switch
		{
			"top" => PopoverPlacement.Top,
			"leading" => PopoverPlacement.Leading,
			"trailing" => PopoverPlacement.Trailing,
			_ => PopoverPlacement.Bottom
		};

		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		await Task.Delay(500);

		// Act
		await SaveSnapshotAsync(root, (getPresenter().NativeFlyout?.Content is Microsoft.UI.Xaml.FrameworkElement flyoutContent ? FindFlyoutPresenter(flyoutContent) : null) ?? throw new InvalidOperationException("The flyout is not shown."), Path.Combine(folder ?? string.Empty, $"popover-{scenario}-{(isDarkTheme ? "dark" : "light")}.png"));

		// Assert
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: scenario is "window-edge" ? LayoutOptions.Start : null);

	// A flyout is not inside the window's element tree, so the window and the flyout are drawn separately and the flyout is laid over the window
	static async Task SaveSnapshotAsync(WFrameworkElement root, WFlyoutPresenter flyoutPresenter, string path)
	{
		var (pageWidth, pageHeight, page) = await RenderAsync(root);
		var (flyoutWidth, flyoutHeight, flyout) = await RenderAsync(flyoutPresenter);
		var pixelsPerDip = pageWidth / root.ActualWidth;
		var flyoutBounds = GetBoundsInWindow(flyoutPresenter);
		var (left, top) = ((int)Math.Round(flyoutBounds.X * pixelsPerDip), (int)Math.Round(flyoutBounds.Y * pixelsPerDip));

		for (var row = 0; row < flyoutHeight; row++)
		{
			for (var column = 0; column < flyoutWidth; column++)
			{
				var (pageColumn, pageRow) = (left + column, top + row);
				if (pageColumn < 0 || pageColumn >= pageWidth || pageRow < 0 || pageRow >= pageHeight)
				{
					continue;
				}

				var source = ((row * flyoutWidth) + column) * 4;
				var target = ((pageRow * pageWidth) + pageColumn) * 4;
				var remaining = 255 - flyout[source + 3];

				for (var channel = 0; channel < 4; channel++)
				{
					page[target + channel] = (byte)Math.Min(255, flyout[source + channel] + ((page[target + channel] * remaining) / 255));
				}
			}
		}

		Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new InvalidOperationException("The path has no folder."));
		await using var fileStream = File.Create(path);
		var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, fileStream.AsRandomAccessStream());
		encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)pageWidth, (uint)pageHeight, 96, 96, page);
		await encoder.FlushAsync();
	}

	static async Task<(int Width, int Height, byte[] Pixels)> RenderAsync(WFrameworkElement element)
	{
		var bitmap = new WRenderTargetBitmap();
		await bitmap.RenderAsync(element);
		return (bitmap.PixelWidth, bitmap.PixelHeight, (await bitmap.GetPixelsAsync()).ToArray());
	}
}