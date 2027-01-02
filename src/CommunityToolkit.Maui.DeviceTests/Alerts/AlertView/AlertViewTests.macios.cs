using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.AlertView)]
[Collection(TestCollections.DisableParallelization)]
public partial class AlertViewTests : AlertsTestBase
{
	[Fact]
	public async Task ParentViewIsTheKeyWindow()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var alertView = new AlertView(false);

			Assert.Same(AlertsApple.KeyWindow, alertView.ParentView);
		});
	}

	[Fact]
	public async Task ConstructorThrowsWhenThereIsNoKeyWindow()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var window = AlertsApple.KeyWindow;

			window.Hidden = true;
			try
			{
				var exception = Assert.Throws<InvalidOperationException>(() => new AlertView(true));
				Assert.Equal("KeyWindow is not found", exception.Message);
			}
			finally
			{
				window.Hidden = false;
				window.MakeKeyAndVisible();
			}
		});
	}

	[Fact]
	public async Task ContainerIsAHorizontalStackViewThatCentersWithEqualSpacing()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Act
			var alertView = new TestAlertView(false);

			// Assert
			Assert.Equal(UILayoutConstraintAxis.Horizontal, alertView.ContainerView.Axis);
			Assert.Equal(UIStackViewAlignment.Center, alertView.ContainerView.Alignment);
			Assert.Equal(UIStackViewDistribution.EqualSpacing, alertView.ContainerView.Distribution);
			Assert.False(alertView.ContainerView.TranslatesAutoresizingMaskIntoConstraints);
		});
	}

	[Fact]
	public async Task AddChildAppendsToChildrenAndToTheContainersArrangedSubviewsInOrder()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var alertView = new TestAlertView(false);
			var first = new UILabel();
			var second = new UIButton();
			Assert.Empty(alertView.Children);
			Assert.Empty(alertView.ContainerView.ArrangedSubviews);

			alertView.AddChild(first);
			alertView.AddChild(second);

			Assert.Equal(new UIView[] { first, second }, alertView.Children);
			Assert.Equal(new UIView[] { first, second }, alertView.ContainerView.ArrangedSubviews);
		});
	}

	[Fact]
	public async Task VisualOptionsDefaultToAGrayBackgroundAndAnEmptyCornerRadius()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var options = new AlertViewVisualOptions();
			var alertView = new AlertView(false);

			AlertsApple.AssertColor(0.5, 0.5, 0.5, 1, options.BackgroundColor);
			Assert.Equal(CGRect.Empty, options.CornerRadius);
			Assert.NotNull(alertView.VisualOptions);
			Assert.Equal(CGRect.Empty, alertView.VisualOptions.CornerRadius);
		});
	}

	[Fact]
	public async Task SetupAddsTheContainerWithARoundedBackgroundBuiltFromTheVisualOptions()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var alertView = new TestAlertView(false);
			var child = new UILabel { Text = "Child" };
			alertView.AddChild(child);
			alertView.VisualOptions.BackgroundColor = UIColor.Red;
			alertView.VisualOptions.CornerRadius = new CGRect(1, 2, 3, 4);
			AlertsApple.KeyWindow.AddSubview(alertView);

			// Act
			alertView.Setup();

			// Assert
			Assert.False(alertView.TranslatesAutoresizingMaskIntoConstraints);
			Assert.Equal(2, alertView.Subviews.Length);
			Assert.Same(alertView.ContainerView, alertView.Subviews[1]);

			Assert.Same(child, Assert.Single(alertView.ContainerView.Subviews));
			var background = Assert.IsType<RoundedView>(alertView.Subviews[0]);
			AlertsApple.AssertColor(1, 0, 0, 1, background.BackgroundColor);
			Assert.Equal(1, (double)background.LeftPadding);
			Assert.Equal(2, (double)background.TopPadding);
			Assert.Equal(3, (double)background.RightPadding);
			Assert.Equal(4, (double)background.BottomPadding);
			Assert.Equal(UIViewAutoresizing.FlexibleHeight | UIViewAutoresizing.FlexibleWidth, background.AutoresizingMask);
		});
	}

	[Fact]
	public async Task DismissRemovesTheViewFromTheKeyWindow()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var alertView = new AlertView(false);
			AlertsApple.KeyWindow.AddSubview(alertView);
			Assert.NotNull(alertView.Superview);

			alertView.Dismiss();

			Assert.Null(alertView.Superview);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task HorizontalConstraintsFillTheSafeAreaOnlyWhenRequested(bool shouldFillAndExpandHorizontally)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var alertView = CreateAlertView(shouldFillAndExpandHorizontally);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;

				if (shouldFillAndExpandHorizontally)
				{
					AlertsApple.AssertClose(safeArea.Left + 8, alertView.Frame.Left);
					AlertsApple.AssertClose(safeArea.Right - 8, alertView.Frame.Right);
				}
				else
				{
					Assert.True(alertView.Frame.Width < safeArea.Width - 16, $"Expected a compact view, got {alertView.Frame} in {safeArea}.");
					AlertsApple.AssertClose(safeArea.GetMidX(), alertView.Frame.GetMidX());
				}
			}
			finally
			{
				alertView.Dismiss();
			}
		});
	}

	[Fact]
	public async Task LayoutKeepsTheVerticalContainerOfADerivedClass()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var alertView = new TestAlertView(false);
			var first = new UILabel { Text = "First" };
			var second = new UILabel { Text = "Second" };
			alertView.AddChild(first);
			alertView.AddChild(second);
			alertView.ContainerView.Axis = UILayoutConstraintAxis.Vertical;
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				Assert.Equal(UILayoutConstraintAxis.Vertical, alertView.ContainerView.Axis);
				Assert.True(second.Frame.Top >= first.Frame.Bottom, $"The second child starts at {second.Frame.Top}, and the first ends at {first.Frame.Bottom}.");
			}
			finally
			{
				alertView.Dismiss();
			}
		});
	}

	[Fact]
	public async Task ContainerIsInsetFromTheSidesOnly()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var alertView = CreateAlertView(false);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				var container = alertView.ContainerView.Frame;
				AlertsApple.AssertClose(8, container.Left);
				AlertsApple.AssertClose(0, container.Top);
				AlertsApple.AssertClose(alertView.Bounds.Width - 8, container.Right);
				AlertsApple.AssertClose(alertView.Bounds.Height, container.Bottom);
				Assert.True(container.Height >= 48, $"The container is {container.Height} high.");
			}
			finally
			{
				alertView.Dismiss();
			}
		});
	}
}