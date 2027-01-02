using System.Diagnostics;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using CoreText;
using Foundation;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ToastTests
{
	[Fact]
	public async Task ShowAddsOneAlertViewWithAMessageLabelAndNoActionButton()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Toast.Make("Structure").Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			Assert.Same(AlertsApple.KeyWindow, alertView.Superview);
			Assert.Single(alertView.Children.OfType<PaddedLabel>());
			Assert.Equal("Structure", alertView.GetLabel().Text);
			Assert.Null(alertView.GetActionButton());
		});
	}

	[Fact]
	public async Task ToastHasAndroidsColorsCornersPaddingsAndLineLimit()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var toast = Toast.Make("Defaults");

			// Act
			await toast.Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			var label = alertView.GetLabel();
			AlertsApple.AssertColor(238 / 255d, 237 / 255d, 244 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(26 / 255d, 27 / 255d, 33 / 255d, 1, label.TextColor);
			Assert.Equal(14, (double)label.Font.PointSize);
			Assert.Equal(new CGRect(28, 28, 28, 28), alertView.VisualOptions.CornerRadius);
			Assert.Equal(28, (double)alertView.GetBackground().LeftPadding);
			Assert.Equal(10, (double)label.LeftPadding);
			Assert.Equal(13, (double)label.BottomPadding);
			Assert.Equal(2, (int)label.Lines);
			var attributes = label.AttributedText!.GetCoreTextAttributes(0, out _);
			Assert.Equal(0, attributes!.KerningAdjustment!.Value, 3);
		});
	}

	[Fact]
	public async Task TextSizeSetsTheFontSizeOfTheMessage()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Toast.Make("Big", ToastDuration.Short, 31).Show();

			Assert.Equal(31, (double)AlertsApple.GetSingleAlertView().GetLabel().Font.PointSize);
		});
	}

	// The fire date of the NSTimer that hides the toast pins its duration in both directions, which the tests that wait for the toast to go
	// away cannot do: they allow for a busy main thread.
	[Theory]
	[InlineData(ToastDuration.Short, 2.0)]
	[InlineData(ToastDuration.Long, 3.5)]
	public async Task DurationIsHandedToThePlatformToast(ToastDuration duration, double expectedSeconds)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var before = NSDate.Now.SecondsSinceReferenceDate;
			await Toast.Make("Duration", duration).Show();
			var after = NSDate.Now.SecondsSinceReferenceDate;

			var platformToast = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);
			Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), platformToast.Duration);
			AlertsApple.AssertTimerFiresAfterTheDuration(platformToast, TimeSpan.FromSeconds(expectedSeconds), before, after);
		});
	}

	[Fact]
	public async Task ToastIsCenteredInTheSafeAreaAndDoesNotFillTheWidth()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Toast.Make("Centered").Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			Assert.True(alertView.Frame.Width < safeArea.Width - 20, $"The toast is {alertView.Frame.Width} wide in a safe area of {safeArea.Width}.");
			AlertsApple.AssertClose(safeArea.GetMidX(), alertView.Frame.GetMidX());
		});
	}

	// UIKit only accepts calls from the main thread, and the binding checks it in Debug builds.
	[Fact]
	public async Task ShowOffTheUiThreadThrowsUIKitThreadAccessExceptionAndShowsNothing()
	{
		Skip.IfNot(UIApplication.CheckForIllegalCrossThreadCalls, "UIKit does not check the thread of its callers in this build.");
		SetupBuilder();

		await Assert.ThrowsAsync<UIKitThreadAccessException>(() => Task.Run(() => Toast.Make("Off the UI thread").Show()));

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(GetPlatformToast());
			Assert.Empty(AlertsApple.GetAlertViews());
		});
	}

	// Dismiss fails the same way off the UI thread, because Alert.Dismiss removes the view through UIKit.
	[Fact]
	public async Task DismissOffTheUiThreadThrowsUIKitThreadAccessExceptionAndKeepsTheToast()
	{
		Skip.IfNot(UIApplication.CheckForIllegalCrossThreadCalls, "UIKit does not check the thread of its callers in this build.");
		SetupBuilder();
		var toast = Toast.Make("Stays", ToastDuration.Long);
		await InvokeOnMainThreadAsync(() => ShowAndWaitForDisplayAsync(toast));

		await Assert.ThrowsAsync<UIKitThreadAccessException>(() => Task.Run(() => toast.Dismiss()));

		await InvokeOnMainThreadAsync(async () =>
		{
			Assert.Equal(new[] { "Stays" }, await GetDisplayedTextsAsync());
			Assert.NotNull(GetPlatformToast());
		});
	}

	// Android's next toast waits until the one that it replaces has left
	[Fact]
	public async Task ShowLetsTheDisplayedToastLeaveBeforeTheNextOneAppears()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			await Toast.Make("First", ToastDuration.Long).Show();
			var first = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);
			var firstAlertView = Assert.Single(GetToastAlertViews());

			// Act
			await Toast.Make("Second", ToastDuration.Long).Show();

			// Assert
			var secondAlertView = GetToastAlertViews().Single(alertView => alertView != firstAlertView);
			Assert.Null(AlertsApple.GetTimer(first));
			Assert.NotNull(firstAlertView.Superview);
			Assert.Empty(secondAlertView.Subviews);
			await AssertEventually(() => firstAlertView.Superview is null && secondAlertView.Subviews.Length > 0, timeout: 10000, message: "The second toast did not take the place of the first one.");
			Assert.Equal(new[] { "Second" }, await GetDisplayedTextsAsync());
		});
	}

	[Fact]
	public async Task EmptyTextDisplaysAnEmptyLabel()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Toast.Make(string.Empty).Show();

			Assert.Equal(string.Empty, AlertsApple.GetSingleAlertView().GetLabel().Text);
		});
	}

	// A slow simulator has added a second to the wait, so the timer, and not the upper limit, tells Short from Long (3.5 s)
	[Fact]
	public async Task ShortToastHidesItselfAfterAboutTwoSeconds()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			var before = NSDate.Now.SecondsSinceReferenceDate;
			var stopwatch = Stopwatch.StartNew();
			await Toast.Make("Short", ToastDuration.Short).Show();
			var after = NSDate.Now.SecondsSinceReferenceDate;

			// Assert
			var platformToast = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);
			AlertsApple.AssertTimerFiresAfterTheDuration(platformToast, TimeSpan.FromSeconds(2), before, after);

			// Act
			await AssertEventually(() => GetToastAlertViews().Count == 0, timeout: 10000, message: "The short toast never hid itself.");
			stopwatch.Stop();

			// Assert
			Assert.InRange(stopwatch.Elapsed.TotalSeconds, 1.9, 8);
		});
	}

	[Fact]
	public async Task LongToastHidesItselfAfterAboutThreeAndAHalfSeconds()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var stopwatch = Stopwatch.StartNew();
			await Toast.Make("Long", ToastDuration.Long).Show();

			await AssertEventually(() => GetToastAlertViews().Count == 0, timeout: 15000, message: "The long toast never hid itself.");
			stopwatch.Stop();

			Assert.InRange(stopwatch.Elapsed.TotalSeconds, 3.4, 8);
		});
	}

	[Fact]
	public async Task DismissLeavesTheSnackbarThatIsShownAlone()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Snackbar stays", () => { }, "Undo", TimeSpan.FromSeconds(30)).Show();
			await Toast.Make("Toast goes", ToastDuration.Long).Show();

			// Act
			await Toast.Make("Other").Dismiss();

			// Assert
			await AssertEventually(() => GetPlatformToast() is null, timeout: 10000, message: "The toast was never dismissed.");
			Assert.Equal(new[] { "Snackbar stays" }, AlertsApple.GetAlertViews().Select(alertView => alertView.GetLabel().Text).ToArray());
		});
	}

	[Fact]
	public async Task DismissedToastIsCollected()
	{
		SetupBuilder();
		WeakReference toastReference = null!, platformReference = null!, alertViewReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var toast = new Toast { Text = "Leak", Duration = ToastDuration.Long };
			await toast.Show();
			toastReference = new WeakReference(toast);
			platformReference = new WeakReference(GetPlatformToast());
			alertViewReference = new WeakReference(AlertsApple.GetSingleAlertView());

			// Act
			await toast.Dismiss();

			// Assert
			await AlertsApple.WaitForNoAlertViewAsync();
		});

		await AssertionExtensions.WaitForGC(toastReference, platformReference, alertViewReference);
	}

	// Disposing the platform toast leaves no visible trace but its own disposed state: the native label stays in the AlertView (UIKit retains
	// it), so the tests read PlatformToast's isDisposed flag.
	[Fact]
	public async Task DisposeDisposesThePlatformToast()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var toast = new Toast { Text = "Dispose", Duration = ToastDuration.Long };
			await toast.Show();
			var platformToast = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);
			Assert.False(AlertsApple.IsDisposed(platformToast));

			toast.Dispose();

			Assert.True(AlertsApple.IsDisposed(platformToast));
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingManagedStateKeepsThePlatformToast()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var toast = new DisposableToast { Text = "Finalizer path", Duration = ToastDuration.Long };
			await toast.Show();
			var platformToast = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);

			toast.CallDispose(false);

			Assert.False(AlertsApple.IsDisposed(platformToast));
		});
	}

	[Fact]
	public async Task SecondDisposeOfTheSameToastDoesNotDisposeALaterPlatformToast()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Toast { Text = "First", Duration = ToastDuration.Long };
			await first.Show();
			first.Dispose();
			await ShowAndWaitForDisplayAsync(new Toast { Text = "Second", Duration = ToastDuration.Long });
			var laterPlatformToast = Assert.IsType<PlatformToast>(GetPlatformToast(), exactMatch: false);

			// Act
			first.Dispose();

			// Assert
			Assert.False(AlertsApple.IsDisposed(laterPlatformToast));
			Assert.Equal(new[] { "Second" }, await GetDisplayedTextsAsync());
		});
	}

	static async Task ShowAndWaitForDisplayAsync(IToast toast)
	{
		await toast.Show();

		// The toast that it replaces is still in the window while it leaves
		await AssertHelpers.AssertEventually(() => GetToastAlertViews() is [var alertView] && alertView.Subviews.Length > 0, timeout: 10000, message: "The toast was never displayed.");
	}

	static Task<bool> IsDisplayedAsync() => Task.FromResult(GetToastAlertViews().Count > 0);

	static Task<IReadOnlyList<string>> GetDisplayedTextsAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. GetToastAlertViews().Select(alertView => alertView.GetLabel().Text ?? string.Empty)]);

	// Disposing a toast that is displayed only disposes the managed wrapper of its label here: nothing has to be taken off screen first.
	static Task TakeTheToastOffScreenBeforeItIsDisposedAsync() => Task.CompletedTask;

	// A Toast is the AlertView without an action button; a Snackbar has one.
	static List<AlertView> GetToastAlertViews() => [.. AlertsApple.GetAlertViews().Where(alertView => alertView.GetActionButton() is null)];

	// A subclass can reach the protected Dispose(bool): a Toast has no finalizer, so the false overload is otherwise unreachable.
	sealed class DisposableToast : Toast
	{
		public void CallDispose(bool isDisposing) => Dispose(isDisposing);
	}
}