using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Extensions;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	const double spacingAroundTheSnackbar = 8;

	[Fact]
	public async Task ShowAnchoredToAViewNearTheTopPlacesTheSnackbarAtTheBottom()
	{
		// Arrange
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };

		await AttachAndRun(anchor, async handler =>
		{
			var platformAnchor = (UIView)handler.PlatformView!;

			// Act
			await Snackbar.Make("Enter a name.", () => { }, "Undo", longDuration, anchor: anchor).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			Assert.Same(platformAnchor, alertView.AnchorView);
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
			alertView.Dismiss();
		});
	}

	[Fact]
	public async Task ShowAnchoredToAViewFurtherDownPlacesTheSnackbarAboveIt()
	{
		// Arrange
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, Margin = new Thickness(0, 400, 0, 0), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
		var layout = new VerticalStackLayout { Children = { anchor } };

		await AttachAndRun(layout, async handler =>
		{
			var platformAnchor = (UIView)anchor.Handler!.PlatformView!;

			// Act
			await Snackbar.Make("Enter a name.", () => { }, "Undo", longDuration, anchor: anchor).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			Assert.Same(platformAnchor, alertView.AnchorView);
			AssertIsAbove(alertView, platformAnchor);
			alertView.Dismiss();
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarOfAHiddenAnchorIsShownAtTheBottom(bool isHiddenRightBeforeShow)
	{
		// Arrange
		SetupBuilder();
		var anchor = new Button { Text = "Delete", HeightRequest = 44, IsVisible = isHiddenRightBeforeShow };
		var layout = new Grid { Children = { new VerticalStackLayout { Margin = new Thickness(0, 400, 0, 0), Children = { anchor } } } };

		await AttachAndRun(layout, async _ =>
		{
			// Act
			anchor.IsVisible = false;
			await Snackbar.Make("Deleted", duration: longDuration, anchor: anchor).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/3674: the user presses Save at the end of a long form, and the message is about another field.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOfAFieldThatIsScrolledOffTheScreenStaysAtTheBottomWhenTheFieldScrollsIn(bool isFieldAboveTheScreen)
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollTo(scrollView, isFieldAboveTheScreen ? GetMaximumOffset(scrollView) : 0);

			// Act
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
			AssertIsShownInFull(alertView);
			var place = alertView.GetPlace();

			// Act
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea());

			// Assert
			await alertView.AssertStaysAsync(place);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarDoesNotMoveWhenItsFieldScrollsOffTheScreenAndBack(bool isFieldLeavingAtTheTop)
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			var middle = GetMiddleOfTheSafeArea();
			var topOffTheScreen = isFieldLeavingAtTheTop ? -100 - (double)fieldView.Frame.Height : (double)AlertsApple.KeyWindow.Bounds.Height + 100;
			ScrollFieldTo(scrollView, fieldView, middle);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AssertIsAbove(alertView, fieldView);
			var place = alertView.GetPlace();

			// Act & Assert
			ScrollFieldInSteps(scrollView, fieldView, topOffTheScreen, () => Assert.Equal(place, alertView.GetPlace()));
			await alertView.AssertStaysAsync(place);

			// Act
			ScrollFieldTo(scrollView, fieldView, middle);

			// Assert
			await alertView.AssertStaysAsync(place);

			// Act: in one jump
			ScrollTo(scrollView, isFieldLeavingAtTheTop ? GetMaximumOffset(scrollView) : 0);

			// Assert
			await alertView.AssertStaysAsync(place);
			AssertIsShownInFull(alertView);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarDoesNotMoveWhenTheLayoutOfThePageChanges()
	{
		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea());
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			var place = alertView.GetPlace();
			var fieldTop = fieldView.GetFrameInKeyWindow().Top;

			// Act: an error message appears above the field
			var form = (VerticalStackLayout)field.Parent;
			form.Insert(form.IndexOf(field), new Label { Text = "Enter a name.", HeightRequest = 100 });

			// Assert
			await AssertEventually(() => fieldView.GetFrameInKeyWindow().Top > fieldTop + 50, timeout: 10000, message: "The field never moved down.");
			await alertView.AssertStaysAsync(place);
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
				await alertView.LayOutAgainAsync();
				var buttonView = (UIView)button.Handler!.PlatformView!;
				var expectedBottom = isAnchoredToThePage
					? (double)otherWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar
					: buttonView.ConvertRectToView(buttonView.Bounds, otherWindow).Top - spacingAroundTheSnackbar;
				AlertsApple.AssertClose(expectedBottom, alertView.GetPlace().Bottom);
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

	[Fact]
	public async Task AnchoredSnackbarIsPlacedAgainWhenTheWindowIsResized()
	{
		// Arrange
		SetupBuilder();

		await RunInAWindowWithAFooterAsync(async (window, layout, footer) =>
		{
			var footerView = (UIView)footer.Handler!.PlatformView!;
			var alertView = await ShowAnchoredSnackbarAsync(window, footer);
			AssertIsAbove(alertView, footerView);
			var fullFrame = window.Frame;

			foreach (var frame in new[] { new CGRect(0, 0, fullFrame.Width, fullFrame.Height - 200), new CGRect(0, 0, fullFrame.Width - 60, fullFrame.Height - 300), fullFrame })
			{
				var footerTop = footerView.ConvertRectToView(footerView.Bounds, window).Top;

				// Act
				window.Frame = frame;

				// Assert
				await window.LayOutAsync();
				Assert.NotEqual(footerTop, footerView.ConvertRectToView(footerView.Bounds, window).Top);
				AssertIsAbove(alertView, footerView);
			}

			var place = alertView.GetPlace();

			// Act: the anchor moves, and the window stays as it is
			layout.Padding = new Thickness(0, 0, 0, 100);

			// Assert
			await alertView.AssertStaysAsync(place);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarAtItsWidthLimitIsPlacedAgainWhenOnlyTheHeightChanges()
	{
		// Arrange
		SetupBuilder();

		await RunInAWindowWithAFooterAsync(async (window, _, footer) =>
		{
			var footerView = (UIView)footer.Handler!.PlatformView!;
			var alertView = await ShowAnchoredSnackbarAsync(window, footer);
			var size = alertView.Bounds.Size;

			// Act
			window.Frame = new CGRect(0, 0, window.Frame.Width, window.Frame.Height - 200);

			// Assert
			await window.LayOutAsync();
			Assert.Equal(size, alertView.Bounds.Size);
			AssertIsAbove(alertView, footerView);
		});
	}

	[Fact]
	public async Task SnackbarGoesToTheBottomWhenTheWindowIsResizedAfterItsAnchorWasRemoved()
	{
		// Arrange
		SetupBuilder();

		await RunInAWindowWithAFooterAsync(async (window, layout, footer) =>
		{
			var alertView = await ShowAnchoredSnackbarAsync(window, footer);
			layout.Remove(footer);
			await window.LayOutAsync();

			// Act
			window.Frame = new CGRect(0, 0, window.Frame.Width, window.Frame.Height - 200);

			// Assert
			await window.LayOutAsync();
			AlertsApple.AssertClose(window.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarIsPlacedAgainWhenThePhoneIsRotated()
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "A Mac window is resized, not rotated.");
		Skip.If(UIDevice.CurrentDevice.UserInterfaceIdiom is UIUserInterfaceIdiom.Pad, "UIKit doesn't rotate an app that supports several windows on an iPad.");

		// Arrange
		SetupBuilder();

		await RunInAWindowWithAFooterAsync(async (window, _, footer) =>
		{
			var runnerWindow = AlertsApple.KeyWindow;
			var scene = window.WindowScene ?? throw new InvalidOperationException("The window has no scene.");
			var footerView = (UIView)footer.Handler!.PlatformView!;
			window.MakeKeyAndVisible();
			try
			{
				var alertView = await ShowAnchoredSnackbarAsync(window, footer, "Enter a name. The name field cannot stay empty, so type your first and last name.");
				AssertIsAbove(alertView, footerView);

				// Act
				WindowSceneRotation.Request(scene, UIInterfaceOrientationMask.LandscapeRight);

				// Assert
				await AssertEventually(() => window.Bounds.Width > window.Bounds.Height, timeout: 10000, message: "The window never turned to landscape.");
				await AssertBecomesAboveAsync(alertView, footerView);
				AssertTextIsComplete(alertView);

				// Act
				WindowSceneRotation.Request(scene, UIInterfaceOrientationMask.Portrait);

				// Assert
				await AssertEventually(() => window.Bounds.Height > window.Bounds.Width, timeout: 10000, message: "The window never turned back to portrait.");
				await AssertBecomesAboveAsync(alertView, footerView);
				AssertTextIsComplete(alertView);
			}
			finally
			{
				WindowSceneRotation.Request(scene, UIInterfaceOrientationMask.Portrait);
				runnerWindow.MakeKeyAndVisible();
				await AssertEventually(() => runnerWindow.Bounds.Height > runnerWindow.Bounds.Width, timeout: 10000, message: "The runner's window stayed in landscape.");
				await DockAnInputViewUntilItHasItsHeightAsync(runnerWindow);
			}
		});
	}

	// Right after a rotation, UIKit docks the next input view at the height of its accessory view only: the tests that follow would not get their keyboard
	static async Task DockAnInputViewUntilItHasItsHeightAsync(UIWindow window)
	{
		if (OperatingSystem.IsMacCatalyst())
		{
			return;
		}

		const int inputViewHeight = 100;
		var dockedHeight = 0d;
		using var keyboardObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, keyboard) => dockedHeight = keyboard.FrameEnd.Height);
		using var inputView = new UIView(new CGRect(0, 0, 0, inputViewHeight));
		using var textField = new UITextField { InputView = inputView };
		window.AddSubview(textField);
		try
		{
			await AssertEventually(() =>
			{
				textField.ResignFirstResponder();
				textField.BecomeFirstResponder();
				return dockedHeight >= inputViewHeight;
			}, timeout: 10000, interval: 300, message: "UIKit never docked an input view at its height after the rotation.");
		}
		finally
		{
			// Removing the field first would close its input view with nothing waiting for the end of the closing
			await AlertsApple.EndEditingInEveryWindowAsync();
			textField.RemoveFromSuperview();
		}
	}

	static void AssertIsAbove(AlertView alertView, UIView anchorView) =>
		AlertsApple.AssertClose(anchorView.ConvertRectToView(anchorView.Bounds, alertView.Superview).Top - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);

	static async Task AssertBecomesAboveAsync(AlertView alertView, UIView anchorView)
	{
		try
		{
			await AssertEventually(() => Math.Abs(anchorView.ConvertRectToView(anchorView.Bounds, alertView.Superview).Top - spacingAroundTheSnackbar - alertView.GetPlace().Bottom) <= 0.6, timeout: 10000);
		}
		catch (Xunit.Sdk.XunitException)
		{
			// The assertion below says where the view is instead
		}

		AssertIsAbove(alertView, anchorView);
	}

	static void AssertTextIsComplete(AlertView alertView)
	{
		var label = alertView.GetLabel();
		Assert.True(label.Frame.Height >= label.IntrinsicContentSize.Height - 0.6, $"The message is {label.Frame.Height} high instead of {label.IntrinsicContentSize.Height}.");
	}

	static async Task<AlertView> ShowAnchoredSnackbarAsync(UIWindow window, VisualElement anchor, string message = "Enter a name.")
	{
		await Snackbar.Make(message, duration: longDuration, anchor: anchor).Show();

		var alertView = Assert.Single(window.Subviews.OfType<AlertView>());
		await AlertsApple.WaitForLayoutAsync(alertView);
		await window.LayOutAsync();

		return alertView;
	}

	// A window of its own, which a test can resize
	Task RunInAWindowWithAFooterAsync(Func<UIWindow, Grid, Button, Task> runTest) => InvokeOnMainThreadAsync(async () =>
	{
		var footer = new Button { Text = "Save", HeightRequest = 44 };
		var layout = new Grid { RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)] };
		layout.Add(footer, 0, 1);
		var page = new ContentPage { Content = layout };
		var window = AlertsApple.ShowWindowThatIsNotKey();
		window.RootViewController = page.ToUIViewController(MauiContext);
		try
		{
			await AssertEventually(() => footer.Handler?.PlatformView is UIView { Window: not null } footerView && footerView.Bounds.Height > 0, timeout: 10000, message: "The footer was never laid out.");

			await runTest(window, layout, footer);
		}
		finally
		{
			await Snackbar.Make(string.Empty).Dismiss();
			window.Hidden = true;
			window.RootViewController = null;
			page.Handler?.DisconnectHandler();
		}
	});
}

// Real .NET MAUI navigation needs a .NET MAUI window, which the runner doesn't have
[Category(TestCategory.Snackbar)]
[Collection(TestCollections.DisableParallelization)]
public partial class SnackbarInAMauiWindowTests : MauiWindowHostTestBase
{
	const double spacingAroundTheSnackbar = 8;

	static readonly TimeSpan longDuration = TimeSpan.FromSeconds(30);
	static readonly TimeSpan showTimeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public async Task SnackbarShownWhileItsPageAppearsIsInFrontOfThePageAtItsPlace(bool isPageModal, bool isAnchored)
	{
		// Arrange
		SetupBuilder();
		var button = new Button { Text = "Save", HeightRequest = 44, VerticalOptions = LayoutOptions.End };
		var page = new ContentPage { Content = new Grid { Children = { button } } };
		var rootPage = new ContentPage();
		var navigationPage = new NavigationPage(rootPage);
		var showTaskSource = new TaskCompletionSource<Task>();
		page.Appearing += (_, _) => showTaskSource.TrySetResult(Snackbar.Make("Saved.", () => { }, "Undo", longDuration, anchor: isAnchored ? button : null).Show());

		await RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, rootPage, async host =>
		{
			try
			{
				// Act
				if (isPageModal)
				{
					await host.Window.Navigation.PushModalAsync(page, true);
				}
				else
				{
					await navigationPage.PushAsync(page, true);
				}

				await (await showTaskSource.Task.WaitAsync(showTimeout));
				var alertView = GetSingleAlertView(host.PlatformWindow);

				// Assert: the page enters the window after it appears, and UIKit can still be presenting it then
				await AssertEventually(() => button.Handler?.PlatformView is UIView { Window: not null } buttonView
					&& host.PlatformWindow.RootViewController?.PresentedViewController?.IsBeingPresented is not true
					&& Math.Abs(alertView.GetPlace().Bottom - (isAnchored
						? buttonView.ConvertRectToView(buttonView.Bounds, alertView.Superview).Top
						: host.PlatformWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom) + spacingAroundTheSnackbar) <= 0.6,
					timeout: 5000, message: "The Snackbar never got to its place.");
				AssertIsInFrontAndItsActionTakesTaps(alertView, host.PlatformWindow);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarShownRightAfterShowPopupIsInFrontOfThePopup(bool isAnchored)
	{
		// Arrange
		SetupBuilder();
		var rootPage = new ContentPage();
		var button = new Button { Text = "Save", HeightRequest = 44 };
		var popupContent = new VerticalStackLayout { Spacing = 200, Children = { new Label { Text = "Popup" }, button } };

		await RunInMauiWindowAsync(new NavigationPage(rootPage), isPagePresentedModally: false, rootPage, async host =>
		{
			try
			{
				// Act
				rootPage.ShowPopup(popupContent);
				await Snackbar.Make("Saved.", () => { }, "Undo", longDuration, anchor: isAnchored ? button : null).Show();
				var alertView = GetSingleAlertView(host.PlatformWindow);

				// Assert
				await AssertEventually(() => button.Handler?.PlatformView is UIView { Window: not null }
					&& host.PlatformWindow.RootViewController?.PresentedViewController?.IsBeingPresented is false,
					timeout: 5000, message: "The popup was never presented.");
				await AlertsApple.WaitForLayoutAsync(alertView);
				await alertView.LayOutAgainAsync();
				AssertIsInFrontAndItsActionTakesTaps(alertView, host.PlatformWindow);
				if (isAnchored)
				{
					await AssertIsAboveAsync(alertView, button);
				}
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnchoredSnackbarShownWhileItsPageAppearsAgainIsAboveItsAnchor(bool wasCoveredByAModalPage)
	{
		// Arrange
		SetupBuilder();
		var button = new Button { Text = "Save", HeightRequest = 44, VerticalOptions = LayoutOptions.End };
		var page = new ContentPage { Content = new Grid { Children = { button } } };
		var navigationPage = new NavigationPage(page);
		var otherPage = new ContentPage { Content = new Label { Text = "Edit" } };

		await RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, page, async host =>
		{
			if (wasCoveredByAModalPage)
			{
				await host.Window.Navigation.PushModalAsync(otherPage, true);
			}
			else
			{
				await navigationPage.PushAsync(otherPage, true);
			}

			var showTaskSource = new TaskCompletionSource<Task>();
			page.Appearing += (_, _) => showTaskSource.TrySetResult(Snackbar.Make("Saved.", duration: longDuration, anchor: button).Show());
			try
			{
				// Act
				if (wasCoveredByAModalPage)
				{
					await host.Window.Navigation.PopModalAsync(true);
				}
				else
				{
					await navigationPage.PopAsync(true);
				}

				await (await showTaskSource.Task.WaitAsync(showTimeout));

				// Assert
				await AssertIsAboveAsync(GetSingleAlertView(host.PlatformWindow), button);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	[Fact]
	public async Task AnchoredSnackbarDoesNotMoveWhenAnotherPageIsShown()
	{
		// Arrange
		SetupBuilder();
		var button = new Button { Text = "Save", HeightRequest = 44, VerticalOptions = LayoutOptions.End };
		var page = new ContentPage { Content = new Grid { Children = { button } } };
		var navigationPage = new NavigationPage(page);

		await RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, page, async host =>
		{
			try
			{
				await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();
				var alertView = GetSingleAlertView(host.PlatformWindow);
				await AssertIsAboveAsync(alertView, button);
				var place = alertView.GetPlace();

				// Act
				await navigationPage.PushAsync(new ContentPage { Content = new Label { Text = "Another page" } }, true);

				// Assert
				await alertView.AssertStaysAsync(place);

				// Act
				await navigationPage.PopAsync(true);

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	[Fact]
	public async Task SnackbarKeepsItsPlaceWhenItsModalPageCloses()
	{
		// Arrange
		SetupBuilder();
		var page = new ContentPage();
		var button = new Button { Text = "Save", HeightRequest = 44, VerticalOptions = LayoutOptions.End };
		var modalPage = new ContentPage { Content = new Grid { Children = { button } } };

		await RunInMauiWindowAsync(new NavigationPage(page), isPagePresentedModally: false, page, async host =>
		{
			await host.Window.Navigation.PushModalAsync(modalPage, true);
			await modalPage.OnLoadedAsync(showTimeout);
			try
			{
				await Snackbar.Make("Saved.", duration: longDuration, anchor: button).Show();
				var alertView = GetSingleAlertView(host.PlatformWindow);
				await AssertIsAboveAsync(alertView, button);
				var place = alertView.GetPlace();

				// Act
				await host.Window.Navigation.PopModalAsync(true);

				// Assert
				await alertView.AssertKeepsItsPlaceAsync(place);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	[Fact]
	public async Task SnackbarOfAPoppedPageDoesNotKeepThePageAlive()
	{
		// Arrange
		SetupBuilder();
		var rootPage = new ContentPage();
		var navigationPage = new NavigationPage(rootPage);

		await RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, rootPage, async host =>
		{
			try
			{
				// Act
				var pageReference = await ShowOnAPushedPageAndPopItAsync(navigationPage, host.PlatformWindow);

				// Assert
				await AssertionExtensions.WaitForGC(pageReference);
				Assert.Single(host.PlatformWindow.Subviews.OfType<AlertView>());
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
			}
		});
	}

	static async Task<WeakReference> ShowOnAPushedPageAndPopItAsync(NavigationPage navigationPage, UIWindow window)
	{
		var button = new Button { Text = "Save", HeightRequest = 44, VerticalOptions = LayoutOptions.End };
		var page = new ContentPage { Content = new Grid { Children = { button } } };
		await navigationPage.PushAsync(page, false);
		await page.OnLoadedAsync(showTimeout);
		await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();
		var alertView = GetSingleAlertView(window);
		await AssertIsAboveAsync(alertView, button);
		var place = alertView.GetPlace();
		await navigationPage.PopAsync(false);
		await alertView.AssertKeepsItsPlaceAsync(place);

		return new WeakReference(page);
	}

	static AlertView GetSingleAlertView(UIWindow window) => Assert.Single(window.Subviews.OfType<AlertView>());

	// UIKit gives a tap to the front-most view at that point, so a page above the Snackbar would take it
	static void AssertIsInFrontAndItsActionTakesTaps(AlertView alertView, UIWindow window)
	{
		Assert.Same(alertView, window.Subviews[^1]);
		var actionButton = Assert.IsType<PaddedButton>(alertView.GetActionButton());
		var hitView = window.HitTest(actionButton.ConvertPointToView(new CGPoint(actionButton.Bounds.GetMidX(), actionButton.Bounds.GetMidY()), window), null);
		Assert.True(hitView?.IsDescendantOfView(actionButton), $"A tap on the action reaches {hitView?.GetType().Name ?? "nothing"}.");
	}

	static async Task AssertIsAboveAsync(AlertView alertView, VisualElement anchor)
	{
		await AlertsApple.WaitForLayoutAsync(alertView);
		await alertView.LayOutAgainAsync();

		var anchorView = (UIView)anchor.Handler!.PlatformView!;
		AlertsApple.AssertClose(anchorView.ConvertRectToView(anchorView.Bounds, alertView.Superview).Top - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
	}
}