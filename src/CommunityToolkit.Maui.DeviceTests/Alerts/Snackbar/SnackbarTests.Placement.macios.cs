using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	[Fact]
	public async Task ShowAnchoredToAViewNearTheTopPlacesTheSnackbarBelowIt()
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };

		await AttachAndRun(anchor, async handler =>
		{
			var platformAnchor = (UIView)handler.PlatformView!;

			await Snackbar.Make("Below the anchor", () => { }, "Undo", longDuration, anchor: anchor).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			Assert.Same(platformAnchor, alertView.AnchorView);
			var anchorBottom = platformAnchor.ConvertRectToView(platformAnchor.Bounds, AlertsApple.KeyWindow).Bottom;
			AlertsApple.AssertClose(anchorBottom + 10, alertView.Frame.Top);
			alertView.Dismiss();
		});
	}

	[Fact]
	public async Task ShowAnchoredToAViewFurtherDownPlacesTheSnackbarAboveIt()
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, Margin = new Thickness(0, 400, 0, 0), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
		var layout = new VerticalStackLayout { Children = { anchor } };

		await AttachAndRun(layout, async handler =>
		{
			var platformAnchor = (UIView)anchor.Handler!.PlatformView!;

			await Snackbar.Make("Above the anchor", () => { }, "Undo", longDuration, anchor: anchor).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			Assert.Same(platformAnchor, alertView.AnchorView);
			var anchorTop = platformAnchor.ConvertRectToView(platformAnchor.Bounds, AlertsApple.KeyWindow).Top;
			AlertsApple.AssertClose(anchorTop, alertView.Frame.Bottom);
			alertView.Dismiss();
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/3674: the user presses Save at the end of a long form, and the message is about another field.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOfAFieldThatIsScrolledOffTheScreenIsShownWhereItGoesWithoutAnAnchor(bool isFieldAboveTheScreen)
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, _, scrollView) =>
		{
			ScrollTo(scrollView, isFieldAboveTheScreen ? GetMaximumOffset(scrollView) : 0);

			// Act
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - 10, alertView.Frame.Bottom);
			AssertIsShownInFull(alertView);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOfAFieldThatScrollsOntoTheScreenMovesNextToTheField(bool isFieldAboveTheScreen)
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollTo(scrollView, isFieldAboveTheScreen ? GetMaximumOffset(scrollView) : 0);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);

			// Act
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea());

			// Assert
			AssertIsShownInFull(alertView);
			AssertIsNextToItsFieldOrAtTheEdge(alertView, fieldView);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarFollowsItsFieldToTheEdgeOfTheSafeAreaAndBack(bool isFieldLeavingAtTheTop)
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			var middle = GetMiddleOfTheSafeArea();
			var topOffTheScreen = isFieldLeavingAtTheTop ? -100 - (double)fieldView.Frame.Height : (double)AlertsApple.KeyWindow.Bounds.Height + 100;
			ScrollFieldTo(scrollView, fieldView, middle);

			// Act
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			void AssertFollowsItsField()
			{
				AssertIsShownInFull(alertView);
				AssertIsNextToItsFieldOrAtTheEdge(alertView, fieldView);
			}

			// Assert
			AssertFollowsItsField();

			// Act & Assert
			ScrollFieldInSteps(scrollView, fieldView, topOffTheScreen, AssertFollowsItsField);

			// Assert
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			if (isFieldLeavingAtTheTop)
			{
				AlertsApple.AssertClose(safeArea.Top + AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy, alertView.Frame.Top);
			}
			else
			{
				AlertsApple.AssertClose(safeArea.Bottom - AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy, alertView.Frame.Bottom);
			}

			// Act & Assert
			ScrollFieldInSteps(scrollView, fieldView, middle, AssertFollowsItsField);
		});
	}

	[Fact]
	public async Task SnackbarAboveItsFieldMovesBelowItWhenItNoLongerFitsAbove()
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea());

			// Act
			await Snackbar.Make(string.Join(' ', Enumerable.Repeat("A message that wraps onto several lines.", 8)), duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var messageHeight = alertView.GetLabel().Frame.Height;

			// Assert
			AlertsApple.AssertClose(fieldView.GetFrameInKeyWindow().Top, alertView.Frame.Bottom);

			// Act & Assert
			ScrollFieldInSteps(scrollView, fieldView, -100 - (double)fieldView.Frame.Height, () =>
			{
				AssertIsShownInFull(alertView);
				AssertIsNextToItsFieldOrAtTheEdge(alertView, fieldView);
				AlertsApple.AssertClose(messageHeight, alertView.GetLabel().Frame.Height);
			});

			// Assert
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Top + AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy, alertView.Frame.Top);
		});
	}

	[Fact]
	public async Task SnackbarReturnsToItsFieldAfterOneJumpOffTheScreenAndBack()
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			var middle = GetMiddleOfTheSafeArea();
			ScrollFieldTo(scrollView, fieldView, middle);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);

			// Act
			ScrollTo(scrollView, GetMaximumOffset(scrollView));

			// Assert
			AssertIsShownInFull(alertView);
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Top + AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy, alertView.Frame.Top);

			// Act
			ScrollFieldTo(scrollView, fieldView, middle);

			// Assert
			AssertIsShownInFull(alertView);
			AssertIsNextToItsFieldOrAtTheEdge(alertView, fieldView);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2638. The key window is the one that the user touched last, which can be another one.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarIsShownInTheWindowOfItsAnchor(bool isAnchoredToThePage)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var button = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
			var page = new ContentPage { Content = new Grid { Children = { button } } };
			page.ToHandler(MauiContext);
			var pageView = (UIView)page.Handler!.PlatformView!;
			var otherWindow = AlertsApple.ShowWindowThatIsNotKey();
			pageView.Frame = otherWindow.Bounds;
			otherWindow.AddSubview(pageView);
			otherWindow.LayoutIfNeeded();
			try
			{
				// Act
				await Snackbar.Make("In the window of the anchor", duration: longDuration, anchor: isAnchoredToThePage ? page : button).Show();

				// Assert
				Assert.NotSame(AlertsApple.KeyWindow, otherWindow);
				Assert.Empty(AlertsApple.GetAlertViews());
				var alertView = Assert.Single(otherWindow.Subviews.OfType<AlertView>());
				Assert.Same(otherWindow, alertView.ParentView);
				await AlertsApple.WaitForLayoutAsync(alertView);
				var expectedBottom = isAnchoredToThePage
					? (double)otherWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - 10
					: ((UIView)button.Handler!.PlatformView!).ConvertRectToView(((UIView)button.Handler.PlatformView!).Bounds, otherWindow).Top;
				AlertsApple.AssertClose(expectedBottom, alertView.Frame.Bottom);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
				page.Handler?.DisconnectHandler();
				otherWindow.Hidden = true;
			}
		});
	}

	// A full-screen modal page takes the view of the page below it, and the anchor in it, out of the window.
	[Fact]
	public async Task SnackbarIsShownInTheMauiWindowOfAnAnchorWhoseViewIsInNoWindow()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var button = new Button { Text = "Covered anchor" };
			var page = new ContentPage { Content = new Grid { Children = { button } } };
			page.ToHandler(MauiContext);
			var otherWindow = AlertsApple.ShowWindowThatIsNotKey();
			var mauiWindow = new Window(page) { Handler = new PlatformWindowHandler(otherWindow) };
			try
			{
				Assert.Same(mauiWindow, button.Window);
				Assert.Null(((UIView)button.Handler!.PlatformView!).Window);

				// Act
				await Snackbar.Make("In the window of the anchor", duration: longDuration, anchor: button).Show();

				// Assert
				Assert.Empty(AlertsApple.GetAlertViews());
				Assert.Single(otherWindow.Subviews.OfType<AlertView>());
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
				page.Handler?.DisconnectHandler();
				otherWindow.Hidden = true;
			}
		});
	}
}