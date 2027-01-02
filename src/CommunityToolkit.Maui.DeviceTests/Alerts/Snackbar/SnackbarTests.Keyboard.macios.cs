using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	const double dockedInputViewHeight = 260;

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
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);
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
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);

			// Assert
			Assert.DoesNotContain(alertView.Layer.AnimationKeys ?? [], IsMovement);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShownSnackbarFollowsTheKeyboardAsItOpensGrowsAndCloses(bool isToast)
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			// Longer than a Toast lasts: on a slow simulator the keyboard takes several seconds
			var toast = isToast
				? new TestPlatformToast("Follows the keyboard", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 6) { Duration = TimeSpan.FromSeconds(30) }
				: null;

			try
			{
				if (toast is null)
				{
					await Snackbar.Make("Follows the keyboard", duration: longDuration).Show();
				}
				else
				{
					toast.Show();
				}

				var alertView = AlertsApple.GetSingleAlertView();
				await AlertsApple.WaitForLayoutAsync(alertView);
				await alertView.LayOutAgainAsync();
				var bottomWithoutKeyboard = alertView.GetPlace().Bottom;

				// Act
				var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

				// Assert
				await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);

				// Act
				var tallerKeyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight + 80);

				// Assert
				await AssertBottomBecomesAsync(alertView, tallerKeyboardTop - spacingAroundTheSnackbar);

				// Act
				await AlertsApple.EndEditingInEveryWindowAsync();

				// Assert
				await AssertBottomBecomesAsync(alertView, bottomWithoutKeyboard);
			}
			finally
			{
				toast?.Dismiss();
			}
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
			Assert.Contains(await animationKeysSource.Task.WaitAsync(keyboardTimeout), IsMovement);
		});
	}

	[Fact]
	public async Task SnackbarSlidesWithTheDurationAndCurveOfTheKeyboard()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Slides with the keyboard", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The Snackbar never appeared.");
			var window = AlertsApple.KeyWindow;
			try
			{
				// Act
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - 300, window.Bounds.Width, 300), animationDuration: 0.4, animationCurve: UIViewAnimationCurve.Linear);

				// Assert
				var slide = alertView.GetAnimation("position");
				Assert.Equal(0.4, slide.Duration, 3);
				AlertsApple.AssertCurve(slide, 0, 0, 1, 1);
				var bottom = (double)alertView.GetPlace().Bottom;
				AlertsApple.AssertClose(window.Bounds.Height - 300 - spacingAroundTheSnackbar, bottom);

				// The shadow is set, not animated, at the place where the slide ends
				AlertsApple.AssertClose(Math.Min(8.4, (0.0123 * bottom) - 2.6), alertView.Layer.ShadowOffset.Height, 0.01);
			}
			finally
			{
				PostClosedKeyboard(window);
			}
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
			var alertView = AlertsApple.GetSingleAlertView();
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);
			if (isShownAfterTheKeyboardAnnouncedItsFrame)
			{
				Assert.DoesNotContain(alertView.Layer.AnimationKeys ?? [], IsMovement);
			}
		});
	}

	// "Save" closes the keyboard, and the app focuses the next field and shows "Saved" while it still closes
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarShownWhenTheNextFieldGetsTheFocusWhileTheKeyboardClosesIsAboveTheKeyboard(bool isToast)
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();
		var field = new Entry { Text = "Name" };
		var nextField = new Entry { Text = "Next name" };

		await RunAndEndEditingAsync(new VerticalStackLayout { Children = { field, nextField } }, async () =>
		{
			await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			var inputView = ((UITextField)field.Handler!.PlatformView!).InputView!;
			await AlertsApple.CloseKeyboardHalfwayAsync(inputView, AlertsApple.KeyWindow);

			// Longer than a Toast lasts: on a slow simulator the keyboard takes several seconds
			var toast = isToast
				? new TestPlatformToast("Saved", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 6) { Duration = TimeSpan.FromSeconds(30) }
				: null;

			try
			{
				// Act
				var keyboardTopTask = AlertsApple.DockInputViewAsync(nextField, dockedInputViewHeight);
				if (toast is null)
				{
					await Snackbar.Make("Saved", duration: longDuration).Show();
				}
				else
				{
					toast.Show();
				}

				// Assert
				var keyboardTop = await keyboardTopTask;
				await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);
			}
			finally
			{
				toast?.Dismiss();
			}
		});
	}

	// On an iPad, UIKit adds its shortcuts bar above the input view of a field without the Done bar of .NET MAUI
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarOfAFieldWithoutADoneBarIsAboveWhatUIKitAddsToTheInputView(bool isShownWhileTheInputViewOpens)
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var textField = new UITextField { Frame = new CGRect(20, 100, 200, 44) };
			AlertsApple.KeyWindow.AddSubview(textField);
			try
			{
				var keyboardTopTask = AlertsApple.DockInputViewAsync(textField, dockedInputViewHeight);
				if (!isShownWhileTheInputViewOpens)
				{
					await keyboardTopTask;
				}

				// Act
				await Snackbar.Make("Enter a name.", duration: longDuration).Show();

				// Assert
				var keyboardTop = await keyboardTopTask;
				await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);
			}
			finally
			{
				await AlertsApple.EndEditingInEveryWindowAsync();
				textField.RemoveFromSuperview();
			}
		});
	}

	// UIKit sends a Picker no action without a target, because its text field refuses it
	[Fact]
	public async Task SnackbarShownWhileAPickerIsOpenIsAboveIt()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();
		var picker = new Picker { Title = "Color", ItemsSource = new List<string> { "Red", "Green", "Blue" } };

		await RunAndEndEditingAsync(picker, async () =>
		{
			var pickerTop = await AlertsApple.FocusAndWaitForInputViewAsync((UITextField)picker.Handler!.PlatformView!);

			// Act
			await Snackbar.Make("Above the picker", duration: longDuration).Show();

			// Assert
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), pickerTop - spacingAroundTheSnackbar);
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
				await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);
			}
			finally
			{
				await Snackbar.Make(string.Empty).Dismiss();
				await AlertsApple.EndEditingInEveryWindowAsync();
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
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);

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
			await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);

			// Assert
			Assert.True(textField.IsFirstResponder);
			Assert.Equal(0, editingEndedCount);
			Assert.Equal("Name", textField.Text);
			var selection = textField.SelectedTextRange ?? throw new InvalidOperationException("The text field has no selection.");
			Assert.Equal(1, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, selection.Start));
			Assert.Equal(3, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, selection.End));
		});
	}

	[Fact]
	public async Task SnackbarOfAnAnchorBehindTheKeyboardReturnsToItsAnchorWhenTheKeyboardCloses()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAndButtonAsync(buttonTopMargin: null, async (field, button, _) =>
		{
			var buttonView = (UIView)button.Handler!.PlatformView!;
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			Assert.True(buttonView.GetFrameInKeyWindow().Top > keyboardTop, $"The button at {buttonView.GetFrameInKeyWindow()} is not behind the keyboard.");

			// Act
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);

			// Act
			await AlertsApple.EndEditingInEveryWindowAsync();

			// Assert
			await AssertBottomBecomesAsync(alertView, buttonView.GetFrameInKeyWindow().Top - spacingAroundTheSnackbar);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarDoesNotMoveWhenTheKeyboardOpensAndCloses()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAndButtonAsync(buttonTopMargin: 200, async (field, button, _) =>
		{
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AssertIsAbove(alertView, (UIView)button.Handler!.PlatformView!);
			var place = alertView.GetPlace();

			// Act
			await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Assert
			await alertView.AssertKeepsItsPlaceAsync(place);

			// Act
			await AlertsApple.UndockInputViewAsync(AlertsApple.KeyWindow);

			// Assert
			await alertView.AssertKeepsItsPlaceAsync(place);
		});
	}

	[Fact]
	public async Task SnackbarGoesToTheBottomWhenTheKeyboardClosesAfterItsAnchorWasRemoved()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAndButtonAsync(buttonTopMargin: 200, async (field, button, layout) =>
		{
			await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AssertIsAbove(alertView, (UIView)button.Handler!.PlatformView!);
			layout.Remove(button);

			// Act
			await AlertsApple.EndEditingInEveryWindowAsync();

			// Assert
			await AssertBottomBecomesAsync(alertView, AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar);
		});
	}

	[Fact]
	public async Task SnackbarShownJustBeforeTheKeyboardOpensDoesNotGrowOutOfTheCorner()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var animationKeysSource = new TaskCompletionSource<string[]>();
			AlertView? alertView = null;

			// Read on a later turn of the main thread, when every observer of the notification has run, the one of the alert view included
			using var keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((_, keyboard) =>
			{
				if (keyboard.AnimationDuration > 0 && alertView is not null)
				{
					alertView.BeginInvokeOnMainThread(() => animationKeysSource.TrySetResult(alertView.Layer.AnimationKeys ?? []));
				}
			});
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			alertView = AlertsApple.GetSingleAlertView();

			// Act: in the same turn as Show, before the first layout of the Snackbar
			var keyboardTopTask = AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Assert
			var animationKeys = await animationKeysSource.Task.WaitAsync(keyboardTimeout);
			Assert.DoesNotContain(animationKeys, static key => key.StartsWith("bounds", StringComparison.Ordinal));
			await AssertBottomBecomesAsync(alertView, await keyboardTopTask - spacingAroundTheSnackbar);
		});
	}

	// A page that is popped after Save leaves the window while the Snackbar still reads its anchor
	[Fact]
	public async Task SnackbarStaysWhenItsAnchorIsRemovedRightAfterTheKeyboardClosed()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAndButtonAsync(buttonTopMargin: 200, async (field, button, layout) =>
		{
			var window = AlertsApple.KeyWindow;
			await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			await Snackbar.Make("Saved.", duration: longDuration, anchor: button).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			AssertIsAbove(alertView, (UIView)button.Handler!.PlatformView!);
			var place = alertView.GetPlace();
			using var keyboardObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, keyboard) =>
			{
				if (window.ConvertRectFromCoordinateSpace(keyboard.FrameEnd, window.Screen.CoordinateSpace).Top >= window.Bounds.Bottom)
				{
					layout.Remove(button);
				}
			});

			// Act
			await AlertsApple.UndockInputViewAsync(window);

			// Assert
			Assert.DoesNotContain(button, layout.Children);
			await alertView.AssertKeepsItsPlaceAsync(place);
		});
	}

	// .NET MAUI can scroll to the focused field again after UIKit reports the keyboard as open, which can be long after it announced it
	[Fact]
	public async Task SnackbarFollowsAnAnchorThatMovesRightAfterTheKeyboardIsReportedOpen()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAndButtonAsync(buttonTopMargin: 300, async (_, button, _) =>
		{
			var window = AlertsApple.KeyWindow;
			var buttonView = (UIView)button.Handler!.PlatformView!;
			var keyboardFrame = new CGRect(0, window.Bounds.Height - 200, window.Bounds.Width, 200);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: button).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			try
			{
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, keyboardFrame, animationDuration: 0.25);
				var buttonTopMargin = button.Margin.Top;
				double? previousBottom = null;

				// The Snackbar follows the button only while it still reads its anchor
				await AssertEventually(() =>
				{
					var bottom = (double)alertView.GetPlace().Bottom;
					var didStay = previousBottom is double previous && Math.Abs(previous - bottom) <= 0.1;
					previousBottom = bottom;
					button.Margin = new Thickness(0, buttonTopMargin -= 3, 0, 0);

					return didStay;
				}, timeout: 5000, interval: 100, message: "The Snackbar never stopped following its anchor.");

				// Act
				PostKeyboardFrame(UIKeyboard.DidChangeFrameNotification, window, keyboardFrame);
				button.Margin = new Thickness(0, buttonTopMargin - 40, 0, 0);

				// Assert
				await AssertEventually(() => Math.Abs(alertView.GetPlace().Bottom - (buttonView.GetFrameInKeyWindow().Top - spacingAroundTheSnackbar)) <= 0.6, timeout: 5000,
					message: "The Snackbar did not follow its anchor after the keyboard was reported open.");
			}
			finally
			{
				PostClosedKeyboard(window);
			}
		});
	}

	// On iOS 27, the reload that a new alert sends first reports a frame without the input accessory view
	[Fact]
	public async Task SnackbarIgnoresAKeyboardFrameWithoutItsDoneBar()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var window = AlertsApple.KeyWindow;
			try
			{
				// Act
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - 300, window.Bounds.Width, 300));

				// Assert
				await AssertBottomBecomesAsync(alertView, window.Bounds.Height - 300 - spacingAroundTheSnackbar);
				var place = alertView.GetPlace();

				// Act
				PostKeyboardFrame(UIKeyboard.DidChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - 256, window.Bounds.Width, 256));

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				PostClosedKeyboard(window);
			}
		});
	}

	[Fact]
	public async Task SnackbarShownOverAnInputViewIgnoresAKeyboardFrameWithoutItsDoneBar()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithFieldAsync(async field =>
		{
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AssertBottomBecomesAsync(alertView, keyboardTop - spacingAroundTheSnackbar);
			var place = alertView.GetPlace();
			var window = AlertsApple.KeyWindow;

			// Act
			PostKeyboardFrame(UIKeyboard.DidChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - dockedInputViewHeight, window.Bounds.Width, dockedInputViewHeight));

			// Assert
			await alertView.AssertStaysAsync(place);
		});
	}

	[Fact]
	public async Task SnackbarStaysBelowTheTopOfTheSafeAreaAboveAVeryTallKeyboard()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var window = AlertsApple.KeyWindow;
			var safeAreaTop = window.SafeAreaLayoutGuide.LayoutFrame.Top;
			var height = alertView.Bounds.Height;
			try
			{
				// Act: a keyboard that leaves 20 points below the top of the safe area
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, safeAreaTop + 20, window.Bounds.Width, window.Bounds.Height - safeAreaTop - 20));

				// Assert
				await AssertEventually(() => Math.Abs(alertView.GetPlace().Top - safeAreaTop - spacingAroundTheSnackbar) <= 0.6, timeout: 10000,
					message: $"The Snackbar never ended {spacingAroundTheSnackbar} below the top of the safe area ({safeAreaTop}).");
				AlertsApple.AssertClose(height, alertView.Bounds.Height);
			}
			finally
			{
				PostClosedKeyboard(window);
			}
		});
	}

	// For example an error message that appears in the same turn in which the keyboard closes
	[Fact]
	public async Task KeyboardChangeDoesNotAnimateAPendingLayoutOfThePage()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsApple.KeyWindow;
			using var pageView = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
			window.AddSubview(pageView);
			var heightConstraint = pageView.HeightAnchor.ConstraintEqualTo(44);
			NSLayoutConstraint.ActivateConstraints(
			[
				pageView.LeadingAnchor.ConstraintEqualTo(window.LeadingAnchor),
				pageView.TopAnchor.ConstraintEqualTo(window.TopAnchor),
				pageView.WidthAnchor.ConstraintEqualTo(100),
				heightConstraint
			]);
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			await alertView.LayOutAgainAsync();
			try
			{
				heightConstraint.Constant = 88;

				// Act
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - 300, window.Bounds.Width, 300), animationDuration: 0.25);

				// Assert
				Assert.Empty(pageView.Layer.AnimationKeys ?? []);
				Assert.Equal(88, (double)pageView.Bounds.Height);
			}
			finally
			{
				PostClosedKeyboard(window);
				pageView.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task SnackbarThatIsNotLaidOutYetDoesNotGrowOutOfTheCornerWhenAKeyboardIsReported()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsApple.KeyWindow;
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			Assert.True(alertView.Bounds.IsEmpty, $"The Snackbar is already laid out: {alertView.Bounds}.");
			try
			{
				// Act
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, window.Bounds.Height - 300, window.Bounds.Width, 300), animationDuration: 0.25);

				// Assert
				Assert.DoesNotContain(alertView.Layer.AnimationKeys ?? [], static key => key.StartsWith("bounds", StringComparison.Ordinal));
				await AssertBottomBecomesAsync(alertView, window.Bounds.Height - 300 - spacingAroundTheSnackbar);
			}
			finally
			{
				PostClosedKeyboard(window);
			}
		});
	}

	[Fact]
	public async Task FloatingKeyboardLeavesTheSnackbarAtTheBottom()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Enter a name.", duration: longDuration).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var window = AlertsApple.KeyWindow;
			var place = alertView.GetPlace();
			try
			{
				// Act: a keyboard in the middle of the window, as a floating keyboard on an iPad
				PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(40, window.Bounds.Height / 2, 320, 260));

				// Assert
				await alertView.AssertStaysAsync(place);
				AlertsApple.AssertClose(window.SafeAreaLayoutGuide.LayoutFrame.Bottom - spacingAroundTheSnackbar, alertView.GetPlace().Bottom);
			}
			finally
			{
				PostClosedKeyboard(window);
			}
		});
	}

	[Fact]
	public async Task AnchoredSnackbarStaysWhenThePageScrollsAfterTheKeyboardOpened()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea() - 100);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			try
			{
				await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
				await alertView.LayOutAgainAsync();
				AssertIsAbove(alertView, fieldView);

				// Act
				await ScrollUntilTheSnackbarStaysAsync(alertView, scrollView);
				var place = alertView.GetPlace();
				ScrollTo(scrollView, scrollView.ContentOffset.Y + 60);

				// Assert
				await alertView.AssertStaysAsync(place);
			}
			finally
			{
				await AlertsApple.EndEditingInEveryWindowAsync();
			}
		});
	}

	[Fact]
	public async Task ToastShownOverTheKeyboardDoesNotMoveASnackbarWhoseFieldWasScrolled()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea() - 100);
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			try
			{
				await alertView.LayOutAgainAsync();
				AssertIsAbove(alertView, fieldView);
				await ScrollUntilTheSnackbarStaysAsync(alertView, scrollView);
				ScrollTo(scrollView, scrollView.ContentOffset.Y + 60);
				var place = alertView.GetPlace();
				var wasTheKeyboardReported = false;
				using var keyboardObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, _) => wasTheKeyboardReported = true);

				// Act
				await Toast.Make("Saved.", ToastDuration.Long).Show();

				// What the Toast itself does for the system keyboard, which UIKit then reports again
				fieldView.ReloadInputViews();

				// Assert
				await AssertEventually(() => wasTheKeyboardReported && AlertsApple.KeyWindow.Subviews.OfType<AlertView>()
					.Any(toastView => toastView != alertView && Math.Abs(toastView.GetPlace().Bottom - (keyboardTop - spacingAroundTheSnackbar)) <= 0.6), timeout: 10000,
					message: "The Toast did not get above the keyboard.");
				await alertView.AssertKeepsItsPlaceAsync(place);
			}
			finally
			{
				await Toast.Make(string.Empty).Dismiss();
				await AlertsApple.EndEditingInEveryWindowAsync();
			}
		});
	}

	[Fact]
	public async Task AnchoredSnackbarStaysWhenThePageScrollsToTheNextFieldWithAnInputViewOfTheSameHeight()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await RunWithLongFormAsync(async (field, fieldView, scrollView) =>
		{
			ScrollFieldTo(scrollView, fieldView, GetMiddleOfTheSafeArea() - 100);
			var window = AlertsApple.KeyWindow;
			var keyboardTop = await AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);
			await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var doneBarHeight = fieldView.InputAccessoryView?.Frame.Height ?? 0;
			using var nextField = new UITextField { Frame = new CGRect(20, 100, 200, 44), InputAccessoryView = new UIView(new CGRect(0, 0, 0, doneBarHeight)) };
			window.AddSubview(nextField);
			try
			{
				await alertView.LayOutAgainAsync();
				AssertIsAbove(alertView, fieldView);
				await ScrollUntilTheSnackbarStaysAsync(alertView, scrollView);
				var place = alertView.GetPlace();

				// Act
				var nextKeyboardTopTask = AlertsApple.DockInputViewAsync(nextField, dockedInputViewHeight);
				ScrollTo(scrollView, scrollView.ContentOffset.Y + 60);

				// Assert
				AlertsApple.AssertClose(keyboardTop, await nextKeyboardTopTask);
				await alertView.AssertKeepsItsPlaceAsync(place);
			}
			finally
			{
				await AlertsApple.EndEditingInEveryWindowAsync();
				nextField.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task SnackbarDismissedWhileTheKeyboardOpensDoesNotLeak()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();
		WeakReference alertViewReference = null!;

		await RunWithFieldAndButtonAsync(buttonTopMargin: 200, async (field, button, _) =>
		{
			var snackbar = Snackbar.Make("Enter a name.", duration: longDuration, anchor: button);
			await snackbar.Show();
			alertViewReference = new WeakReference(AlertsApple.GetSingleAlertView());
			var keyboardTopTask = AlertsApple.DockInputViewAsync(field, dockedInputViewHeight);

			// Act
			await snackbar.Dismiss().WaitAsync(dismissTimeout);
			await keyboardTopTask;
		});

		// Assert
		await AssertionExtensions.WaitForGC(alertViewReference);
	}

	// While an input view opens, a reload makes iOS 26.5 report that it closed
	[Fact]
	public async Task ShowingASnackbarDoesNotReloadTheInputViewOfTheFocusedField()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var textField = new ReloadCountingTextField { Frame = new CGRect(20, 100, 200, 44), InputAccessoryView = new UIView(new CGRect(0, 0, 0, 44)) };
			AlertsApple.KeyWindow.AddSubview(textField);
			try
			{
				var keyboardTop = await AlertsApple.DockInputViewAsync(textField, dockedInputViewHeight);
				textField.ReloadCount = 0;

				// Act
				await Snackbar.Make("Enter a name.", duration: longDuration).Show();

				// Assert
				await AssertBottomBecomesAsync(AlertsApple.GetSingleAlertView(), keyboardTop - spacingAroundTheSnackbar);
				Assert.Equal(0, textField.ReloadCount);
			}
			finally
			{
				await AlertsApple.EndEditingInEveryWindowAsync();
				textField.RemoveFromSuperview();
			}
		});
	}

	// UIKit reports the system keyboard only after a reload. A view without text gets the focus without the keyboard, whose first start is slow on CI
	[Fact]
	public async Task ShowingASnackbarReloadsAFocusedViewWithoutItsOwnInputView()
	{
		SkipWithoutASoftwareKeyboard();

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var focusedView = new ReloadCountingView { Frame = new CGRect(20, 100, 200, 44) };
			AlertsApple.KeyWindow.AddSubview(focusedView);
			try
			{
				Assert.True(focusedView.BecomeFirstResponder(), "The view did not get the focus.");
				var reloadCountBeforeTheSnackbar = focusedView.ReloadCount;

				// Act
				await Snackbar.Make("Enter a name.", duration: longDuration).Show();

				// Assert
				Assert.Equal(reloadCountBeforeTheSnackbar + 1, focusedView.ReloadCount);
			}
			finally
			{
				focusedView.RemoveFromSuperview();
			}
		});
	}

	// Mac Catalyst reports no keyboard, so a reload would only disturb the focused field
	[Fact]
	public async Task ShowingASnackbarDoesNotReloadTheFocusedField()
	{
		Skip.IfNot(OperatingSystem.IsMacCatalyst(), "iOS reloads the input views of a field with the system keyboard, which makes UIKit report it.");

		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var textField = new ReloadCountingTextField { Frame = new CGRect(20, 100, 200, 44) };
			AlertsApple.KeyWindow.AddSubview(textField);
			try
			{
				Assert.True(textField.BecomeFirstResponder(), "The text field did not get the focus.");
				textField.ReloadCount = 0;

				// Act
				await Snackbar.Make("Enter a name.", duration: longDuration).Show();

				// Assert
				var alertView = AlertsApple.GetSingleAlertView();
				await AlertsApple.WaitForLayoutAsync(alertView);
				await alertView.LayOutAgainAsync();
				Assert.Equal(0, textField.ReloadCount);
			}
			finally
			{
				textField.RemoveFromSuperview();
			}
		});
	}

	// The Snackbar follows its field only until the reading of the anchor ends
	static async Task ScrollUntilTheSnackbarStaysAsync(AlertView alertView, UIScrollView scrollView)
	{
		double? previousBottom = null;

		await AssertEventually(() =>
		{
			var bottom = (double)alertView.GetPlace().Bottom;
			var didStay = previousBottom is double previous && Math.Abs(previous - bottom) <= 0.1;
			previousBottom = bottom;
			ScrollTo(scrollView, scrollView.ContentOffset.Y + 3);

			return didStay;
		}, timeout: 5000, message: "The Snackbar never stopped following its field.");
	}

	static void SkipWithoutASoftwareKeyboard() => Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no software keyboard.");

	// A Snackbar also fades and grows while it appears, which does not move it
	static bool IsMovement(string animationKey) => animationKey.StartsWith("position", StringComparison.Ordinal);

	// UIKit's notification with a frame of the test's own
	static void PostKeyboardFrame(NSString notification, UIWindow window, CGRect frameInWindow, double animationDuration = 0, UIViewAnimationCurve animationCurve = UIViewAnimationCurve.EaseInOut)
	{
		var frame = NSValue.FromCGRect(window.ConvertRectToCoordinateSpace(frameInWindow, window.Screen.CoordinateSpace));

		using var userInfo = NSDictionary.FromObjectsAndKeys(
			new NSObject[] { frame, frame, NSNumber.FromDouble(animationDuration), NSNumber.FromInt64((long)animationCurve) },
			new NSObject[] { UIKeyboard.FrameBeginUserInfoKey, UIKeyboard.FrameEndUserInfoKey, UIKeyboard.AnimationDurationUserInfoKey, UIKeyboard.AnimationCurveUserInfoKey });
		NSNotificationCenter.DefaultCenter.PostNotificationName(notification, null, userInfo);
	}

	static void PostClosedKeyboard(UIWindow window) =>
		PostKeyboardFrame(UIKeyboard.WillChangeFrameNotification, window, new CGRect(0, window.Bounds.Height, window.Bounds.Width, 300));

	static async Task AssertBottomBecomesAsync(AlertView alertView, double expectedBottom)
	{
		try
		{
			await AssertEventually(() => Math.Abs(alertView.GetPlace().Bottom - expectedBottom) <= 0.6, timeout: 10000);
		}
		catch (XunitException)
		{
			// The assertion below says where the view is instead
		}

		AlertsApple.AssertClose(expectedBottom, alertView.GetPlace().Bottom);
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

		var place = alertView.GetPlace();

		Assert.True(place.Top >= safeArea.Top - 0.6 && place.Bottom <= safeArea.Bottom + 0.6, $"The snackbar at {place} is not inside the safe area {safeArea}.");
		Assert.True(label.Frame.Height >= label.IntrinsicContentSize.Height - 0.6, $"The message is {label.Frame.Height} high instead of {label.IntrinsicContentSize.Height}.");
	}

	// A page as high as the window: AttachAndRun only gives a layout the height of its content
	Task RunWithFieldAndButtonAsync(double? buttonTopMargin, Func<Entry, Button, Grid, Task> runTest) => InvokeOnMainThreadAsync(async () =>
	{
		var field = new Entry { Text = "Name", VerticalOptions = LayoutOptions.Start };
		var button = new Button
		{
			Text = "Save",
			HeightRequest = 44,
			Margin = new Thickness(0, buttonTopMargin ?? 0, 0, 0),
			VerticalOptions = buttonTopMargin is null ? LayoutOptions.End : LayoutOptions.Start
		};
		var layout = new Grid { Children = { field, button } };
		var page = new ContentPage { Content = layout };
		page.ToHandler(MauiContext);
		var pageView = (UIView)page.Handler!.PlatformView!;
		pageView.Frame = AlertsApple.KeyWindow.Bounds;
		AlertsApple.KeyWindow.AddSubview(pageView);
		try
		{
			await AssertEventually(() => button.Handler?.PlatformView is UIView { Window: not null } buttonView && buttonView.Bounds.Height > 0, timeout: 10000, message: "The button was never laid out.");

			await runTest(field, button, layout);
		}
		finally
		{
			await Snackbar.Make(string.Empty).Dismiss();
			await AlertsApple.EndEditingInEveryWindowAsync();
			pageView.RemoveFromSuperview();
			page.Handler?.DisconnectHandler();
		}
	});

	Task RunWithFieldAsync(Func<Entry, Task> runTest)
	{
		var field = new Entry { Text = "Name", VerticalOptions = LayoutOptions.Start };

		return RunAndEndEditingAsync(field, () => runTest(field));
	}

	Task RunAndEndEditingAsync(View view, Func<Task> runTest) => AttachAndRun(view, async _ =>
	{
		try
		{
			await runTest();
		}
		finally
		{
			await AlertsApple.EndEditingInEveryWindowAsync();
		}
	});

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
				await AlertsApple.EndEditingInEveryWindowAsync();
				pageView.RemoveFromSuperview();
				page.Handler?.DisconnectHandler();
			}
		});
	}
}

public partial class SnackbarInAMauiWindowTests
{
	// .NET MAUI scrolls to the focused field, or moves the page up without a ScrollView, after UIKit announced the keyboard
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task SnackbarOfAFieldThatGetsTheFocusStaysVisible(bool isFieldInAScrollView, bool isFieldOffTheScreen)
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no software keyboard.");

		// Arrange
		SetupBuilder();
		var field = new Entry { Text = "Name", HeightRequest = 44 };
		View content = isFieldInAScrollView
			? new ScrollView { Content = new VerticalStackLayout { Children = { new BoxView { HeightRequest = isFieldOffTheScreen ? 1500 : 650 }, field, new BoxView { HeightRequest = 600 } } } }
			: new Grid { Children = { field } };
		if (!isFieldInAScrollView)
		{
			field.VerticalOptions = LayoutOptions.End;
			field.Margin = new Thickness(0, 0, 0, 40);
		}

		var page = new ContentPage { Content = content };

		// What an app does at startup, which the test app's runner does not
		KeyboardAutoManagerScroll.Connect();
		try
		{
			await RunInMauiWindowAsync(page, isPagePresentedModally: false, page, async host =>
			{
				var window = host.PlatformWindow;
				var fieldView = (UIView)field.Handler!.PlatformView!;
				var textField = (UITextField)fieldView;
				await AssertEventually(() => textField.Window is not null && textField.Bounds.Height > 0, timeout: 10000, message: "The field was never laid out.");
				try
				{
					await Snackbar.Make("Enter a name.", duration: longDuration, anchor: field).Show();
					var alertView = GetSingleAlertView(window);
					await AlertsApple.WaitForLayoutAsync(alertView);
					await alertView.LayOutAgainAsync();

					var keyboardTop = (double)window.Bounds.Bottom;
					CGRect GetFieldFrame() => fieldView.ConvertRectToView(fieldView.Bounds, window);

					// .NET MAUI can move the field more than once: only a place that stays for a while counts
					async Task AssertSettlesAboveTheFieldAsync()
					{
						var lastFieldTop = double.NaN;
						var settledPollCount = 0;

						try
						{
							await AssertEventually(() =>
							{
								var fieldFrame = GetFieldFrame();
								var isSettled = fieldFrame.Bottom <= keyboardTop + 0.6 && fieldFrame.Top == lastFieldTop
									&& Math.Abs(alertView.GetPlace().Bottom - (fieldFrame.Top - spacingAroundTheSnackbar)) <= 0.6;
								settledPollCount = isSettled ? settledPollCount + 1 : 0;
								lastFieldTop = fieldFrame.Top;
								return settledPollCount >= 8;
							}, timeout: 10000, interval: 100);
						}
						catch (XunitException)
						{
							throw new XunitException($"With the keyboard at {keyboardTop}, the field is at {GetFieldFrame()} and the Snackbar at {alertView.GetPlace()}.");
						}
					}

					// Act
					keyboardTop = await AlertsApple.DockInputViewAsync(field, 260);

					// Assert
					await AssertSettlesAboveTheFieldAsync();
					var placeWithTheKeyboard = alertView.GetPlace();

					// Act
					await AlertsApple.UndockInputViewAsync(window);
					keyboardTop = window.Bounds.Bottom;

					// Assert
					await AssertSettlesAboveTheFieldAsync();
					if (isFieldInAScrollView)
					{
						AlertsApple.AssertClose(placeWithTheKeyboard.Bottom, alertView.GetPlace().Bottom);
					}
				}
				finally
				{
					await Snackbar.Make(string.Empty).Dismiss();
					await AlertsApple.EndEditingInEveryWindowAsync();
				}
			});
		}
		finally
		{
			KeyboardAutoManagerScroll.Disconnect();
		}
	}
}

sealed class ReloadCountingTextField : UITextField
{
	public int ReloadCount { get; set; }

	public override void ReloadInputViews()
	{
		ReloadCount++;
		base.ReloadInputViews();
	}
}

sealed class ReloadCountingView : UIView
{
	public int ReloadCount { get; private set; }

	public override bool CanBecomeFirstResponder => true;

	public override void ReloadInputViews()
	{
		ReloadCount++;
		base.ReloadInputViews();
	}
}