using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	const double dockedInputViewHeight = 260;
	const double spacingAboveTheKeyboard = 10;

	static readonly TimeSpan keyboardTimeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarShownWhileTheKeyboardIsOpenIsAboveIt(bool isToast)
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Act
			if (isToast)
			{
				await Toast.Make("Above the keyboard", ToastDuration.Long).Show();
			}
			else
			{
				await Snackbar.Make("Above the keyboard", duration: longDuration).Show();
			}

			// Assert
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAboveTheKeyboard);
		});
	}

	[Fact]
	public async Task SnackbarShownWhileTheKeyboardIsOpenDoesNotSlideUpFromBehindIt()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Act
			await Snackbar.Make("Already there", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAboveTheKeyboard);

			// Assert
			AotSafeAssert.Empty(alertView.Layer.AnimationKeys ?? []);
		});
	}

	[Fact]
	public async Task ShownSnackbarFollowsTheKeyboardAsItOpensGrowsAndCloses()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			await Snackbar.Make("Follows the keyboard", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var bottomWithoutKeyboard = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - 10;

			// Act
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Assert
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAboveTheKeyboard);

			// Act
			var tallerKeyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight + 80);

			// Assert
			await AssertBottomBecomesAsync(alertView, tallerKeyboardTop - spacingAboveTheKeyboard);

			// Act
			await AlertsApple.HideTheSoftwareKeyboardAsync();

			// Assert
			await AssertBottomBecomesAsync(alertView, bottomWithoutKeyboard);
		});
	}

	[Fact]
	public async Task ShownSnackbarMovesWithTheAnimationOfTheKeyboard()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			await Snackbar.Make("Moves with the keyboard", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var animationKeysSource = new TaskCompletionSource<string[]>();

			// Read on a later turn of the main thread, when every observer of the notification has run, the one of the alert view included
			using var keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((_, keyboard) =>
			{
				if (keyboard.AnimationDuration > 0)
				{
					alertView.BeginInvokeOnMainThread(() => animationKeysSource.TrySetResult(alertView.Layer.AnimationKeys ?? []));
				}
			});

			// Act
			await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Assert
			Assert.NotEmpty(await animationKeysSource.Task.WaitAsync(keyboardTimeout));
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarShownWhileTheKeyboardOpensEndsUpAboveIt(bool isShownAfterTheKeyboardAnnouncedItsFrame)
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var frameAnnouncedSource = new TaskCompletionSource();
			using var keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((_, _) => frameAnnouncedSource.TrySetResult());

			// Act
			var keyboardTopTask = AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			if (isShownAfterTheKeyboardAnnouncedItsFrame)
			{
				await frameAnnouncedSource.Task.WaitAsync(keyboardTimeout);
				await Task.Yield();
			}

			await Snackbar.Make("While it opens", duration: longDuration).Show();
			var keyboardTop = await keyboardTopTask;

			// Assert
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAboveTheKeyboard);
		});
	}

	[Fact]
	public async Task SnackbarOnAFullScreenModalPageIsAboveTheKeyboard()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var field = new Entry { Text = "Name", VerticalOptions = LayoutOptions.Start };
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { field } } };
			var modalViewController = page.ToUIViewController(MauiContext);
			modalViewController.ModalPresentationStyle = UIModalPresentationStyle.FullScreen;
			var rootViewController = AlertsApple.KeyWindow.RootViewController ?? throw new InvalidOperationException("The key window has no root view controller.");
			await rootViewController.PresentViewControllerAsync(modalViewController, false);
			try
			{
				var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

				// Act
				await Snackbar.Make("On a modal page", duration: longDuration).Show();

				// Assert
				var alertView = AlertsApple.GetSingleAlertView();
				Assert.Same(alertView, AlertsApple.KeyWindow.Subviews[^1]);
				await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAboveTheKeyboard);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
				await AlertsApple.HideTheSoftwareKeyboardAsync();
				await modalViewController.DismissViewControllerAsync(false);
				page.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task DismissedSnackbarStopsListeningToTheKeyboard()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();
		WeakReference alertViewReference = null!;

		await RunWithFieldAsync(async field =>
		{
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			var snackbar = Snackbar.Make("Listening", duration: longDuration);
			await snackbar.Show();
			alertViewReference = new WeakReference(AlertsApple.GetSingleAlertView());
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAboveTheKeyboard);

			// Act
			await snackbar.Dismiss().WaitAsync(dismissTimeout);
		});

		// Assert
		await AssertionExtensions.WaitForGC(alertViewReference);
	}

	[Fact]
	public async Task ShowingASnackbarKeepsTheTextAndSelectionOfTheFocusedField()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			var textField = (UITextField)field.Handler!.PlatformView!;
			var selectionStart = textField.GetPosition(textField.BeginningOfDocument, 1);
			var selectionEnd = textField.GetPosition(textField.BeginningOfDocument, 3);
			textField.SelectedTextRange = textField.GetTextRange(selectionStart, selectionEnd);
			var editingEndedCount = 0;
			textField.EditingDidEnd += (_, _) => editingEndedCount++;

			// Act
			await Snackbar.Make("Keeps the field", duration: longDuration).Show();

			// The Snackbar only gets above the keyboard once the focused field has reloaded its input views
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAboveTheKeyboard);

			// Assert
			Assert.True(textField.IsFirstResponder);
			Assert.Equal(0, editingEndedCount);
			Assert.Equal("Name", textField.Text);
			var selection = textField.SelectedTextRange ?? throw new InvalidOperationException("The text field has no selection.");
			Assert.Equal(1, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, selection.Start));
			Assert.Equal(3, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, selection.End));
		});
	}

	static void SkipWithoutASoftwareKeyboard() => Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no software keyboard.");

	static async Task AssertBottomBecomesAsync(AlertView alertView, double expectedBottom)
	{
		try
		{
			await AssertEventually(() => Math.Abs(alertView.Frame.Bottom - expectedBottom) <= 0.6, timeout: 10000);
		}
		catch (XunitException)
		{
			// The assertion below says where the view is instead
		}

		AlertsApple.AssertClose(expectedBottom, alertView.Frame.Bottom);
	}

	async Task RunWithFieldAsync(Func<Entry, Task> runTest)
	{
		var field = new Entry { Text = "Name", VerticalOptions = LayoutOptions.Start };

		await AttachAndRun(field, async _ =>
		{
			try
			{
				await runTest(field);
			}
			finally
			{
				await AlertsApple.HideTheSoftwareKeyboardAsync();
			}
		});
	}

	static double GetMaximumOffset(UIScrollView scrollView) => scrollView.ContentSize.Height - scrollView.Bounds.Height;

	static double GetMiddleOfTheSafeArea() => AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.GetMidY();

	static void ScrollTo(UIScrollView scrollView, double offset)
	{
		scrollView.SetContentOffset(new CGPoint(0, offset), false);
		AlertsApple.KeyWindow.LayoutIfNeeded();
	}

	static void ScrollFieldTo(UIScrollView scrollView, UIView fieldView, double top) =>
		ScrollTo(scrollView, scrollView.ContentOffset.Y + fieldView.GetFrameInKeyWindow().Top - top);

	// Small steps, like a slow finger: a placement that is only wrong on the way is gone after one jump to the end
	static void ScrollFieldInSteps(UIScrollView scrollView, UIView fieldView, double top, Action assertPlacement)
	{
		var startTop = (double)fieldView.GetFrameInKeyWindow().Top;
		var steps = (int)Math.Ceiling(Math.Abs(top - startTop) / 10);

		for (var step = 1; step <= steps; step++)
		{
			// Act
			ScrollFieldTo(scrollView, fieldView, startTop + ((top - startTop) * step / steps));

			// Assert
			assertPlacement();
		}
	}

	static void AssertIsShownInFull(AlertView alertView)
	{
		var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
		var label = alertView.GetLabel();

		Assert.True(alertView.Frame.Top >= safeArea.Top - 0.6 && alertView.Frame.Bottom <= safeArea.Bottom + 0.6, $"The snackbar at {alertView.Frame} is not inside the safe area {safeArea}.");
		Assert.True(label.Frame.Height >= label.IntrinsicContentSize.Height - 0.6, $"The message is {label.Frame.Height} high instead of {label.IntrinsicContentSize.Height}.");
	}

	// Either side counts: after scrolling back, the Snackbar stays below its field until it no longer fits there
	static void AssertIsNextToItsFieldOrAtTheEdge(AlertView alertView, UIView fieldView)
	{
		var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
		var fieldFrame = fieldView.GetFrameInKeyWindow();
		var topBelowTheField = Math.Max((double)fieldFrame.Bottom + 10, (double)safeArea.Top + AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy);
		var bottomAboveTheField = Math.Min((double)fieldFrame.Top, (double)safeArea.Bottom - AlertsApple.SpacingAtTheEdgeTheAnchorLeftBy);

		Assert.True(Math.Abs(alertView.Frame.Top - topBelowTheField) <= 0.6 || Math.Abs(alertView.Frame.Bottom - bottomAboveTheField) <= 0.6,
			$"The snackbar at {alertView.Frame} is neither below (top {topBelowTheField}) nor above (bottom {bottomAboveTheField}) its field at {fieldFrame}.");
	}

	async Task RunWithLongFormAsync(Func<Entry, UIView, UIScrollView, Task> runTest)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var field = new Entry { Text = "Name", HeightRequest = 44 };
			var form = new ScrollView { Content = new VerticalStackLayout { Children = { new BoxView { HeightRequest = 1500 }, field, new BoxView { HeightRequest = 1500 } } } };
			var page = new ContentPage { Content = form };
			page.ToHandler(MauiContext);
			var pageView = (UIView)page.Handler!.PlatformView!;
			pageView.Frame = AlertsApple.KeyWindow.Bounds;
			AlertsApple.KeyWindow.AddSubview(pageView);
			try
			{
				var scrollView = Assert.IsType<UIScrollView>(form.Handler!.PlatformView, exactMatch: false);
				await AssertEventually(() => scrollView.ContentSize.Height > 3000, timeout: 10000, message: "The form was never laid out.");

				await runTest(field, (UIView)field.Handler!.PlatformView!, scrollView);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
				pageView.RemoveFromSuperview();
				page.Handler?.DisconnectHandler();
			}
		});
	}
}