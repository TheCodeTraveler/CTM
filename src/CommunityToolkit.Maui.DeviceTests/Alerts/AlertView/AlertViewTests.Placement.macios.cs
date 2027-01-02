using CommunityToolkit.Maui.Core.Views;
using CoreFoundation;
using CoreGraphics;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class AlertViewTests
{
	const double spacingAroundTheAlert = 8;

	[Fact]
	public async Task ViewWithoutAnAnchorSitsAtTheBottomOfTheSafeArea()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var alertView = CreateAlertView(false);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);
				Assert.True(alertView.GetPlace().Top >= safeArea.Top + spacingAroundTheAlert);
			}
			finally
			{
				alertView.Dismiss();
			}
		});
	}

	[Fact]
	public async Task AnchorFurtherDownPlacesTheViewAboveTheAnchor()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44), BackgroundColor = UIColor.Blue };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				var anchorTop = anchor.ConvertRectToView(anchor.Bounds, AlertsApple.KeyWindow).Top;
				AlertsApple.AssertClose(anchorTop - spacingAroundTheAlert, alertView.GetPlace().Bottom);
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	// The room needed is the height of the view with the spacing above and below it
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0.5, true)]
	public async Task AnchorWithRoomForTheViewAndItsSpacingAboveItDecidesThePlacement(double extraRoom, bool isPlacedAboveTheAnchor)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			double viewHeight;
			var measuredView = CreateAlertView(false);
			try
			{
				await AddToKeyWindowAndLayOutAsync(measuredView);
				viewHeight = measuredView.Bounds.Height;
			}
			finally
			{
				measuredView.Dismiss();
			}

			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			var anchorTop = safeArea.Top + viewHeight + (2 * spacingAroundTheAlert) + extraRoom;
			var anchor = new UIView { Frame = new CGRect(20, anchorTop, 120, 44) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				AlertsApple.AssertClose((isPlacedAboveTheAnchor ? anchorTop : safeArea.Bottom) - spacingAroundTheAlert, alertView.GetPlace().Bottom);
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task MessageTooLongForTheRoomAboveTheAnchorIsShownCompleteAtTheBottom()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			var anchor = new UIView { Frame = new CGRect(20, safeArea.Top + 100, 120, 44) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			var message = new UILabel { Lines = 0, Text = string.Join('\n', Enumerable.Repeat("Line", 8)) };
			alertView.AddChild(message);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);
				Assert.True(message.Frame.Height >= message.IntrinsicContentSize.Height - 0.6, $"The message is {message.Frame.Height} high instead of {message.IntrinsicContentSize.Height}.");
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2645
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task MessageTooLongForTheScreenFillsTheSafeAreaWithItsSpacing(bool isAnchorAtTheBottom)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			var anchor = new UIView { Frame = new CGRect(20, isAnchorAtTheBottom ? safeArea.Bottom - 30 : safeArea.Top, 120, 30) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			alertView.AddChild(new UILabel { Lines = 0, Text = string.Join('\n', Enumerable.Repeat("Line", 200)) });
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				AlertsApple.AssertClose(safeArea.Top + spacingAroundTheAlert, alertView.GetPlace().Top);
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);

				// Act: the shrunk view must not count as one that fits above its anchor on the next layout pass
				await alertView.LayOutAgainAsync();

				// Assert
				AlertsApple.AssertClose(safeArea.Top + spacingAroundTheAlert, alertView.GetPlace().Top);
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	// An anchor that fills the page, or almost, leaves too little room for even a short message
	[Theory]
	[InlineData(0, 0)]
	[InlineData(30, 30)]
	public async Task AnchorThatFillsThePageLeavesTheViewWhereItGoesWithoutAnAnchor(double heightAbove, double heightBelow)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			var anchor = new UIView { Frame = new CGRect(safeArea.Left, safeArea.Top + heightAbove, safeArea.Width, safeArea.Height - heightAbove - heightBelow) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				// Act
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Assert
				var label = Assert.IsType<UILabel>(Assert.Single(alertView.Children));
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);
				Assert.True(label.Frame.Height >= label.IntrinsicContentSize.Height - 0.6, $"The message is {label.Frame.Height} high instead of {label.IntrinsicContentSize.Height}.");

				// Act
				await alertView.LayOutAgainAsync();

				// Assert
				AlertsApple.AssertClose(safeArea.Bottom - spacingAroundTheAlert, alertView.GetPlace().Bottom);
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task AnchorThatMovesDoesNotMoveTheView()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsApple.KeyWindow;
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44) };
			window.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				await AddToKeyWindowAndLayOutAsync(alertView);
				var place = alertView.GetPlace();

				// Act
				anchor.Frame = new CGRect(20, window.SafeAreaLayoutGuide.LayoutFrame.Top, 120, 44);

				// Assert
				await alertView.AssertStaysAsync(place);

				// Act
				anchor.Frame = new CGRect(20, window.Bounds.Height + 100, 120, 44);

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task AnchorThatReturnsToTheWindowRightAfterTheViewIsShownDecidesThePlacement()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44) };
			var alertView = CreateAlertView(false, anchor);
			try
			{
				await AddToKeyWindowAndLayOutAsync(alertView);

				// Act
				AlertsApple.KeyWindow.AddSubview(anchor);

				// Assert
				await AssertEventually(() => Math.Abs(alertView.GetPlace().Bottom - (anchor.Frame.Top - spacingAroundTheAlert)) <= 0.5, timeout: 5000,
					message: "The alert view did not move above its anchor.");
			}
			finally
			{
				alertView.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task LayoutOfAViewThatIsNotSetUpAddsNoConstraints()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var alertView = CreateAlertView(false);

			// Act
			var exception = Record.Exception(alertView.LayoutSubviews);

			// Assert
			Assert.Null(exception);
			Assert.Empty(alertView.Constraints);
		});
	}

	[Fact]
	public async Task AnchorRemovedFromTheHierarchyWhileTheViewIsShownDoesNotMoveTheView()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				await AddToKeyWindowAndLayOutAsync(alertView);
				var place = alertView.GetPlace();

				// Act
				anchor.RemoveFromSuperview();

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				alertView.Dismiss();
			}
		});
	}

	// A page transition while a Snackbar anchored to a view of the page is shown (https://github.com/CommunityToolkit/Maui/issues/2827): the
	// page's view leaves the window with the anchor still in it, so the anchor keeps its superview but no longer has a common ancestor with
	// the alert view
	[Fact]
	public async Task AnchorWhosePageLeavesTheWindowWhileTheViewIsShownDoesNotMoveTheView()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var page = new UIView { Frame = AlertsApple.KeyWindow.Bounds };
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44) };
			page.AddSubview(anchor);
			AlertsApple.KeyWindow.AddSubview(page);
			var alertView = CreateAlertView(false, anchor);
			try
			{
				await AddToKeyWindowAndLayOutAsync(alertView);
				var place = alertView.GetPlace();

				// Act
				page.RemoveFromSuperview();

				// Assert
				Assert.NotNull(anchor.Superview);
				await alertView.AssertStaysAsync(place);
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				alertView.Dismiss();
				page.RemoveFromSuperview();
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RemovingThePageOfTheAnchorDoesNotMoveTheView(bool isMessageWrapping)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsApple.KeyWindow;
			var page = new UIView { Frame = window.Bounds };
			var anchor = new UIView { Frame = new CGRect(20, 400, 120, 44) };
			page.AddSubview(anchor);
			window.AddSubview(page);
			var alertView = CreateAlertView(true, anchor);
			if (isMessageWrapping)
			{
				var label = Assert.IsType<UILabel>(Assert.Single(alertView.Children));
				label.Lines = 0;
				label.Text = string.Join(' ', Enumerable.Repeat("A message that wraps onto several lines.", 4));
			}
			try
			{
				await AddToKeyWindowAndLayOutAsync(alertView);
				AlertsApple.AssertClose(anchor.Frame.Top - spacingAroundTheAlert, alertView.GetPlace().Bottom);
				var place = alertView.GetPlace();

				// Act
				page.RemoveFromSuperview();

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				alertView.Dismiss();
				page.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task AlertViewRemovedWithoutDismissStopsListeningToTheKeyboard()
	{
		// Arrange
		SetupBuilder();
		WeakReference alertViewReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			var alertView = CreateAlertView(false);
			await AddToKeyWindowAndLayOutAsync(alertView);
			alertViewReference = new WeakReference(alertView);

			// Act
			alertView.RemoveFromSuperview();
		});

		// Assert
		await AssertionExtensions.WaitForGC(alertViewReference);
	}

	static TestAlertView CreateAlertView(bool shouldFillAndExpandHorizontally, UIView? anchor = null)
	{
		var alertView = new TestAlertView(shouldFillAndExpandHorizontally) { AnchorView = anchor };
		alertView.VisualOptions.BackgroundColor = UIColor.LightGray;
		alertView.AddChild(new UILabel { Text = "Alert view test" });
		return alertView;
	}

	static async Task AddToKeyWindowAndLayOutAsync(TestAlertView alertView)
	{
		var window = AlertsApple.KeyWindow;
		window.AddSubview(alertView);
		alertView.Setup();
		window.LayoutIfNeeded();

		await AssertEventually(() =>
		{
			window.LayoutIfNeeded();
			return alertView.Bounds.Width > 0 && alertView.Bounds.Height > 0;
		}, timeout: 10000, message: "The alert view was never laid out.");

		await alertView.LayOutAgainAsync();
	}
}

static class AlertPlace
{
	// Not the frame: it is undefined while an alert grows from a smaller scale
	public static CGRect GetPlace(this UIView view) =>
		new(view.Center.X - (view.Bounds.Width / 2), view.Center.Y - (view.Bounds.Height / 2), view.Bounds.Width, view.Bounds.Height);

	public static Task LayOutAgainAsync(this UIView view)
	{
		view.SetNeedsLayout();

		return (view.Window ?? AlertsApple.KeyWindow).LayOutAsync();
	}

	// An alert is placed on the turn of the main queue after the layout pass that found a change
	public static async Task LayOutAsync(this UIWindow window)
	{
		window.LayoutIfNeeded();

		var nextTurnSource = new TaskCompletionSource();
		DispatchQueue.MainQueue.DispatchAsync(nextTurnSource.SetResult);
		await nextTurnSource.Task;

		window.LayoutIfNeeded();
	}

	public static async Task AssertStaysAsync(this UIView view, CGRect place)
	{
		await view.LayOutAgainAsync();

		var newPlace = view.GetPlace();
		AlertsApple.AssertClose(place.Top, newPlace.Top);
		AlertsApple.AssertClose(place.Bottom, newPlace.Bottom);
	}
}
