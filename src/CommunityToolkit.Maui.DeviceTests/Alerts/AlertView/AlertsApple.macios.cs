using System.Reflection;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

static class AlertsApple
{
	public static UIWindow KeyWindow => TryGetKeyWindow() ?? throw new InvalidOperationException("The test app has no key window.");

	public static UIWindow? TryGetKeyWindow() => UIApplicationExtensions.GetKeyWindow(UIApplication.SharedApplication);

	public static List<AlertView> GetAlertViews() => [.. TryGetKeyWindow()?.Subviews.OfType<AlertView>() ?? []];

	public static AlertView GetSingleAlertView() => Assert.Single(GetAlertViews());

	public static CGRect GetFrameInKeyWindow(this UIView view) => view.ConvertRectToView(view.Bounds, KeyWindow);

	public static Task WaitForNoAlertViewAsync() =>
		AssertEventually(() => GetAlertViews().Count is 0, timeout: 10000, message: "An alert view is still in the window.");

	public static CoreAnimation.CAAnimation GetAnimation(this UIView view, string keyPath) =>
		view.Layer.AnimationForKey(keyPath)
			?? throw new XunitException($"No {keyPath} animation: the layer animates {string.Join(", ", view.Layer.AnimationKeys ?? [])}.");

	// The scale that a "transform" animation starts at, relative to the scale that it ends at
	public static double GetStartScale(this UIView view) =>
		Assert.IsType<NSValue>(Assert.IsType<CoreAnimation.CABasicAnimation>(view.GetAnimation("transform"), exactMatch: false).From, exactMatch: false).CATransform3DValue.M11;

	// The control points of the cubic timing curve of an animation
	public static void AssertCurve(CoreAnimation.CAAnimation animation, double firstX, double firstY, double secondX, double secondY)
	{
		var timingFunction = animation.TimingFunction ?? throw new XunitException("The animation has no timing function.");
		var first = timingFunction.GetControlPoint(1);
		var second = timingFunction.GetControlPoint(2);
		AssertClose(firstX, first.X, 0.001);
		AssertClose(firstY, first.Y, 0.001);
		AssertClose(secondX, second.X, 0.001);
		AssertClose(secondY, second.Y, 0.001);
	}

	public static UIStackView GetContainer(this AlertView alertView) => Assert.Single(alertView.Subviews.OfType<UIStackView>());

	public static RoundedView GetBackground(this AlertView alertView) => Assert.Single(alertView.Subviews.OfType<RoundedView>());

	public static PaddedLabel GetLabel(this AlertView alertView) => Assert.Single(alertView.Children.OfType<PaddedLabel>());

	public static PaddedButton? GetActionButton(this AlertView alertView) => alertView.Children.OfType<PaddedButton>().SingleOrDefault();

	// The attributed title is what the button draws
	public static string GetDrawnText(this UIButton button) => GetDrawnTitle(button).Value ?? string.Empty;

	public static UIColor? GetDrawnTextColor(this UIButton button) => GetDrawnTitle(button).GetAttribute(UIStringAttributeKey.ForegroundColor, 0, out _) as UIColor;

	public static UIFont GetDrawnFont(this UIButton button) =>
		GetDrawnTitle(button).GetAttribute(UIStringAttributeKey.Font, 0, out _) as UIFont ?? throw new XunitException("The title has no font.");

	public static double GetLetterSpacing(this UIButton button, int letterIndex) =>
		(GetDrawnTitle(button).GetAttribute(UIStringAttributeKey.KerningAdjustment, letterIndex, out _) as NSNumber)?.DoubleValue ?? 0;

	static NSAttributedString GetDrawnTitle(UIButton button) =>
		button.GetAttributedTitle(UIControlState.Normal) ?? throw new XunitException("The button has no attributed title.");

	// PaddedButton pads its title with UIButton.ContentEdgeInsets, which UIKit marks obsolete from iOS 15 on (a button without a
	// UIButtonConfiguration still honors it): the tests read what the toolkit wrote.
#pragma warning disable CA1422
	public static UIEdgeInsets GetContentEdgeInsets(this UIButton button) => button.ContentEdgeInsets;
#pragma warning restore CA1422

	// Layout results are fractional (pixel snapping, fitted sizes): compare positions within half a point.
	public static void AssertClose(double expected, double actual, double tolerance = 0.6) =>
		Assert.True(Math.Abs(expected - actual) <= tolerance, $"Expected {expected} (+/- {tolerance}) but was {actual}.");

	// Compares against literal values, not against MAUI's own color conversion.
	public static void AssertColor(double red, double green, double blue, double alpha, UIColor? actual)
	{
		Assert.NotNull(actual);
		actual.GetRGBA(out var actualRed, out var actualGreen, out var actualBlue, out var actualAlpha);
		Assert.Equal(red, (double)actualRed, 2);
		Assert.Equal(green, (double)actualGreen, 2);
		Assert.Equal(blue, (double)actualBlue, 2);
		Assert.Equal(alpha, (double)actualAlpha, 2);
	}

	public static UIWindow ShowWindowThatIsNotKey()
	{
		var keyWindow = KeyWindow;

		return new UIWindow(keyWindow.WindowScene ?? throw new InvalidOperationException("The key window has no scene."))
		{
			Frame = keyWindow.Frame,
			RootViewController = new UIViewController(),
			Hidden = false
		};
	}

	// A wide window, as on a Mac, has Android's tablet layout
	public static bool IsKeyWindowWide => KeyWindow.Bounds.Width >= 600 && KeyWindow.TraitCollection.VerticalSizeClass is not UIUserInterfaceSizeClass.Compact;

	public static UIWindow ShowWindowOfPhoneWidth()
	{
		var window = ShowWindowThatIsNotKey();
		window.Frame = new CGRect(0, 0, Math.Min(402, window.Frame.Width), window.Frame.Height);

		return window;
	}

	public static async Task WaitForLayoutAsync(AlertView alertView)
	{
		var window = alertView.Window ?? KeyWindow;
		await AssertEventually(() =>
		{
			window.LayoutIfNeeded();
			return alertView.Frame.Width > 0 && alertView.Frame.Height > 0;
		}, timeout: 10000, message: "The alert view was never laid out.");
	}

	// UIKit reports a docked custom input view like the software keyboard, also with a hardware keyboard connected, and without the slow first
	// bring-up of the system keyboard on CI simulators. Returns the top of what is docked, in the window of the field
	public static Task<double> DockInputViewAsync(Entry field, double inputViewHeight) =>
		DockInputViewAsync(field.Handler?.PlatformView as UITextField ?? throw new InvalidOperationException("The Entry has no native text field."), inputViewHeight);

	public static Task<double> DockInputViewAsync(UITextField textField, double inputViewHeight)
	{
		textField.InputView = new UIView(new CGRect(0, 0, 0, inputViewHeight));

		return FocusAndWaitForInputViewAsync(textField);
	}

	public static async Task<double> FocusAndWaitForInputViewAsync(UITextField textField)
	{
		var inputView = textField.InputView ?? throw new InvalidOperationException("The text field has no input view of its own.");
		var window = textField.Window ?? throw new InvalidOperationException("The text field is in no window.");

		// .NET MAUI gives its text fields an accessory view, which is docked on top of the input view
		var dockedHeight = inputView.Frame.Height + (textField.InputAccessoryView?.Frame.Height ?? 0);

		var keyboardFrame = await ChangeKeyboardAsync(window,
			changeKeyboard: () =>
			{
				textField.ReloadInputViews();
				textField.BecomeFirstResponder();
			},
			// The top: UIKit also reports the end of the closing of an earlier keyboard, with a frame just below the window
			isExpected: frame => inputView.Window is not null && frame.Height >= dockedHeight - 0.5 && frame.Top < window.Bounds.Bottom && frame.Bottom >= window.Bounds.Bottom,
			describeFailure: frame => $"The docked input view did not show: the text field {(textField.IsFirstResponder ? "is" : "is not")} the first responder, the input view {(inputView.Window is null ? "is not" : "is")} in a window, and UIKit's last keyboard frame is {frame}.");

		return keyboardFrame.Top;
	}

	// For what a test does while the keyboard closes, which takes UIKit 0.4 seconds
	public static async Task CloseKeyboardHalfwayAsync(UIView inputView, UIWindow window)
	{
		var inputWindow = inputView.Window ?? throw new InvalidOperationException("The input view is in no window.");
		window.EndEditing(true);

		bool IsHalfwayOut() => inputView.Layer.PresentationLayer is CoreAnimation.CALayer inputLayer && inputWindow.Layer.PresentationLayer is CoreAnimation.CALayer windowLayer
			&& inputLayer.ConvertRectToLayer(inputLayer.Bounds, windowLayer).Top >= windowLayer.Bounds.Height - (inputLayer.Bounds.Height / 2);

		// On a slow simulator, it can be gone before the first look at it
		await AssertEventually(() => inputView.Window is null || IsHalfwayOut(), timeout: 10000, interval: 10, message: "The input view did not slide out.");
	}

	// For a docked input view: a view can also have the focus without one, and then UIKit reports nothing
	public static Task UndockInputViewAsync(UIWindow window)
	{
		var inputView = FindFirstResponder(window)?.InputView;

		// After the focus moved between two fields with accessory views, the last report of iOS 26.5 can be about an accessory view alone
		bool HasInputViewLeft() => inputView is not null && inputView.Window is null;

		return ChangeKeyboardAsync(window,
			changeKeyboard: () => window.EndEditing(true),
			isExpected: frame => frame.Top >= window.Bounds.Bottom - 0.5 || (frame != CGRect.Empty && HasInputViewLeft()),
			describeFailure: frame => $"The docked input view did not close: it {(HasInputViewLeft() ? "is not" : "is")} in a window, and UIKit's last keyboard frame is {frame}.");
	}

	// An alert view only hears of an open keyboard from the focused view, so without one a keyboard of an earlier test cannot move it
	public static async Task EndEditingInEveryWindowAsync()
	{
		var windows = KeyWindow.WindowScene?.Windows ?? [KeyWindow];

		// The next test must not start while the keyboard of this one still closes
		if (Array.Find(windows, HasDockedInputView) is UIWindow windowWithADockedInputView)
		{
			await UndockInputViewAsync(windowWithADockedInputView);
		}

		await AssertEventually(() =>
		{
			foreach (var window in windows)
			{
				window.EndEditing(true);
			}

			return Array.TrueForAll(windows, static window => FindFirstResponder(window) is null);
		}, timeout: 10000, message: "Ending editing in every window of the scene left a view with the focus.");
	}

	public static (byte[] Pixels, int Width, int Height) ReadPixels(UIImage image)
	{
		var cgImage = image.CGImage!;
		var width = (int)cgImage.Width;
		var height = (int)cgImage.Height;
		var pixels = new byte[width * height * 4];

		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(pixels, width, height, 8, 4 * width, colorSpace, CGBitmapFlags.ByteOrder32Big | CGBitmapFlags.PremultipliedLast);
		context.DrawImage(new CGRect(0, 0, width, height), cgImage);

		return (pixels, width, height);
	}

	public static bool IsInsideMask(UIView view, CGPoint point)
	{
		var mask = Assert.IsType<CoreAnimation.CAShapeLayer>(view.Layer.Mask);
		return mask.Path!.ContainsPoint(point, false);
	}

	// PlatformToast.isDisposed: the only trace of PlatformToast.Dispose(bool) besides the message label it disposes.
	public static bool IsDisposed(PlatformToast platformToast) =>
		(bool)(typeof(PlatformToast).GetField("isDisposed", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(platformToast)
			?? throw new InvalidOperationException("PlatformToast.isDisposed was not found."));

	// Disposing the managed peer of a view created from managed code (a toolkit subclass such as PaddedLabel) leaves the native handle
	// valid while UIKit retains the view (its stack view does): the only trace is the private disposed property of NSObject (or just its
	// getter, where only that is kept).
	public static bool IsManagedPeerDisposed(NSObject peer)
	{
		var flags = BindingFlags.Instance | BindingFlags.NonPublic;
		var getter = typeof(NSObject).GetProperty("disposed", flags)?.GetMethod ?? typeof(NSObject).GetMethod("get_disposed", flags)
			?? throw new InvalidOperationException("NSObject.disposed was not found: this .NET for iOS version keeps the disposed state elsewhere.");
		return (bool)getter.Invoke(peer, null)!;
	}

	public static NSTimer? GetTimer(Alert alert) =>
		(NSTimer?)(typeof(Alert).GetField("timer", BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException("Alert.timer was not found.")).GetValue(alert);

	// NSTimer sets its fire date to the time it is created plus the interval, a negative interval included, although its documentation says
	// that it uses 0.1 ms for an interval that is not positive: a duration of -2 ms gave fire dates 1.2 to 1.7 ms before `before`. The margin
	// only absorbs floating point rounding.
	public static void AssertTimerFiresAfterTheDuration(Alert alert, TimeSpan duration, double before, double after, double secondsBeforeDurationStarts = 0)
	{
		var timer = GetTimer(alert);
		Assert.NotNull(timer);
		Assert.True(timer.IsValid, "The timer of the alert is not valid.");
		var fireDate = timer.FireDate;
		Assert.NotNull(fireDate);
		var interval = duration.TotalSeconds + secondsBeforeDurationStarts;
		Assert.InRange(fireDate.SecondsSinceReferenceDate, before + interval - 0.001, after + Math.Max(interval, 0.0001) + 0.001);
	}

	// UIKit can report a keyboard several times, and the end of an announced change can come much later: only a report that stays the last one counts
	static async Task<CGRect> ChangeKeyboardAsync(UIWindow window, Action changeKeyboard, Func<CGRect, bool> isExpected, Func<CGRect, string> describeFailure)
	{
		var keyboardFrame = CGRect.Empty;
		var isChangeAnnounced = false;
		var quietPollCount = 0;
		using var willChangeObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((_, _) =>
		{
			isChangeAnnounced = true;
			quietPollCount = 0;
		});
		using var didChangeObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, keyboard) =>
		{
			keyboardFrame = window.ConvertRectFromCoordinateSpace(keyboard.FrameEnd, window.Screen.CoordinateSpace);
			isChangeAnnounced = false;
			quietPollCount = 0;
		});

		changeKeyboard();

		try
		{
			await AssertEventually(() => ++quietPollCount > 5 && !isChangeAnnounced && isExpected(keyboardFrame), timeout: 10000);
		}
		catch (XunitException)
		{
			throw new XunitException(describeFailure(keyboardFrame));
		}

		return keyboardFrame;
	}

	static bool HasDockedInputView(UIView view) => FindFirstResponder(view)?.InputView is UIView { Window: not null };

	static UIView? FindFirstResponder(UIView view) => view.IsFirstResponder ? view : view.Subviews.Select(FindFirstResponder).FirstOrDefault(static responder => responder is not null);
}

public enum AlertCorner
{
	TopLeft,
	TopRight,
	BottomLeft,
	BottomRight
}

static class AlertAnimations
{
	// A snackbar's duration counts from the moment it is fully visible
	public const double SecondsASnackbarTakesToAppear = 0.35;
}

sealed class TestAlert : Alert
{
	public AlertView View => AlertView;
}

sealed class TestAlertView(bool shouldFillAndExpandHorizontally) : AlertView(shouldFillAndExpandHorizontally)
{
	public UIStackView ContainerView => Container;
}

sealed class TestPlatformToast(string message, UIColor backgroundColor, CGRect cornerRadius, UIColor textColor, UIFont font, double characterSpacing, nfloat padding)
	: PlatformToast(message, backgroundColor, cornerRadius, textColor, font, characterSpacing, padding)
{
	public AlertView View => AlertView;

	public void CallDispose(bool isDisposing) => Dispose(isDisposing);
}

sealed class TestPlatformSnackbar : PlatformSnackbar
{
	public TestPlatformSnackbar(string message, UIColor backgroundColor, CGRect cornerRadius, UIColor textColor, UIFont textFont, double characterSpacing, string actionButtonText, UIColor actionTextColor, UIFont actionButtonFont, nfloat padding, UIWindow? parentWindow = null)
		: base(message, backgroundColor, cornerRadius, textColor, textFont, characterSpacing, actionButtonText, actionTextColor, actionButtonFont, padding)
	{
		ParentWindow = parentWindow;
	}

	public AlertView View => AlertView;

	public void CallDispose(bool isDisposing) => Dispose(isDisposing);
}