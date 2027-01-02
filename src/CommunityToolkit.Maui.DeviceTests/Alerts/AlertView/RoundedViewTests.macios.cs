using CommunityToolkit.Maui.Core.Views;
using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.AlertView)]
[Collection(TestCollections.DisableParallelization)]
public class RoundedViewTests : AlertsTestBase
{
	[Fact]
	public async Task PaddingsAreKeptPerSide()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new RoundedView(1, 2, 3, 4);

			Assert.Equal(1, (double)view.LeftPadding);
			Assert.Equal(2, (double)view.TopPadding);
			Assert.Equal(3, (double)view.RightPadding);
			Assert.Equal(4, (double)view.BottomPadding);
		});
	}

	// Unlike a mask, the corner radius of the layer animates with the bounds
	[Fact]
	public async Task EqualRadiiRoundTheLayerWithoutAMask()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var view = new RoundedView(10, 10, 10, 10) { Frame = new CGRect(0, 0, 100, 40) };

			// Act
			view.LayoutSubviews();

			// Assert
			Assert.True(view.ClipsToBounds);
			Assert.Equal(10, (double)view.Layer.CornerRadius);
			Assert.Null(view.Layer.Mask);
		});
	}

	[Fact]
	public async Task UnequalRadiiClipTheViewToARoundedMaskCoveringTheRect()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var view = new RoundedView(10, 12, 10, 10);
			var rect = new CGRect(0, 0, 100, 40);

			// Act
			view.Draw(rect);

			// Assert
			Assert.True(view.ClipsToBounds);
			var mask = Assert.IsType<CAShapeLayer>(view.Layer.Mask);
			Assert.Equal(rect, mask.Frame);
			Assert.NotNull(mask.Path);
			Assert.Equal(0, (double)view.Layer.CornerRadius);
		});
	}

	[Theory]
	[InlineData(28, 22)]
	[InlineData(10, 10)]
	public async Task RoundedViewShrinksCornersThatDoNotFit(double radius, double expectedRadius)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var view = new RoundedView((nfloat)radius, (nfloat)radius, (nfloat)radius, (nfloat)radius) { Frame = new CGRect(0, 0, 100, 44) };

			// Act
			view.LayoutSubviews();

			// Assert
			Assert.Equal(expectedRadius, (double)view.Layer.CornerRadius, 3);
		});
	}

	[Fact]
	public async Task UnequalCornersThatDoNotFitShrinkByOneFactor()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange: the top left and bottom left radii are 60 together, in a view that is 30 high
			var view = new RoundedView(40, 20, 0, 0) { Frame = new CGRect(0, 0, 100, 30) };

			// Act
			view.LayoutSubviews();

			// Assert
			var path = Assert.IsType<CAShapeLayer>(view.Layer.Mask).Path!.BoundingBox;
			AlertsApple.AssertClose(0, path.Left);
			AlertsApple.AssertClose(0, path.Top);
			AlertsApple.AssertClose(100, path.Right);
			AlertsApple.AssertClose(30, path.Bottom);
			Assert.True(AlertsApple.IsInsideMask(view, new CGPoint(3.5, 3.5)));
			Assert.False(AlertsApple.IsInsideMask(view, new CGPoint(5, 25)));
		});
	}

	// RoundedView(left, top, right, bottom): AlertView builds it from CGRect(BottomLeft, TopLeft, TopRight, BottomRight), so each
	// padding value must round the corner it names: left -> bottom left, top -> top left, right -> top right, bottom -> bottom right.
	[Theory]
	[InlineData(AlertCorner.TopLeft)]
	[InlineData(AlertCorner.TopRight)]
	[InlineData(AlertCorner.BottomLeft)]
	[InlineData(AlertCorner.BottomRight)]
	public async Task OnlyTheRequestedCornerIsRounded(AlertCorner roundedCorner)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new RoundedView(
				roundedCorner is AlertCorner.BottomLeft ? 30 : 0,
				roundedCorner is AlertCorner.TopLeft ? 30 : 0,
				roundedCorner is AlertCorner.TopRight ? 30 : 0,
				roundedCorner is AlertCorner.BottomRight ? 30 : 0)
			{
				Frame = new CGRect(0, 0, 100, 60)
			};
			view.LayoutSubviews();

			var points = new Dictionary<AlertCorner, CGPoint>
			{
				[AlertCorner.TopLeft] = new(1, 1),
				[AlertCorner.TopRight] = new(98.5, 1),
				[AlertCorner.BottomLeft] = new(1, 58.5),
				[AlertCorner.BottomRight] = new(98.5, 58.5)
			};

			foreach (var (corner, point) in points)
			{
				Assert.Equal(corner != roundedCorner, AlertsApple.IsInsideMask(view, point));
			}
		});
	}

	[Fact]
	public async Task RoundedViewDoesNotLeakAfterItIsRemovedFromTheWindow()
	{
		// Arrange
		SetupBuilder();
		WeakReference viewReference = null!;

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new RoundedView(10, 12, 10, 10) { Frame = new CGRect(0, 0, 100, 40) };
			viewReference = new WeakReference(view);

			// Act
			AlertsApple.KeyWindow.AddSubview(view);
			view.LayoutSubviews();

			// Assert
			Assert.NotNull(view.Layer.Mask);

			// Act
			view.RemoveFromSuperview();
		});

		// Assert
		await AssertionExtensions.WaitForGC(viewReference);
	}

	[Fact]
	public async Task MaskFollowsTheViewBoundsEvenWhenTheViewIsNotAtTheOrigin()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new RoundedView(10, 12, 10, 10) { Frame = new CGRect(20, 30, 100, 40) };

			// Act
			view.LayoutSubviews();

			// Assert
			var mask = Assert.IsType<CAShapeLayer>(view.Layer.Mask);
			Assert.Equal(view.Bounds, mask.Frame);
		});
	}
}