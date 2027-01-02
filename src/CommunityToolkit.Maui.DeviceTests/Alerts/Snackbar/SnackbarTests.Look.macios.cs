using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

// The look of Android's snackbar on iOS and Mac Catalyst, in points
public partial class SnackbarTests
{
	const string wrappingMessage = "Enter a name. The name field cannot stay empty, so type your first and last name before you continue.";
	const string longActionText = "undo_everything_and_go_back_to_start";

	[Fact]
	public async Task SnackbarWithOneLineHasAndroidsSize()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var window = AlertsApple.ShowWindowOfPhoneWidth();
			var snackbar = CreateLookSnackbar("Enter a name.", "OK", parentWindow: window);

			try
			{
				// Act
				await ShowAndLayOutAsync(snackbar);

				// Assert
				var safeArea = window.SafeAreaLayoutGuide.LayoutFrame;
				var (alert, label, button) = GetLookFrames(snackbar.View);
				AlertsApple.AssertClose(48, alert.Height);
				AlertsApple.AssertClose(safeArea.Left + 8, alert.Left);
				AlertsApple.AssertClose(safeArea.Right - 8, alert.Right);
				AlertsApple.AssertClose(16, label.Left + snackbar.View.GetLabel().LeftPadding);
				AlertsApple.AssertClose(alert.Width - 8, button.Right);
				AlertsApple.AssertClose(label.GetMidY(), button.GetMidY());
				AlertsApple.AssertClose(8, snackbar.View.GetLabel().RightPadding);
				Assert.True(button.Width >= 48 && button.Height >= 48, $"The action is {button.Width} by {button.Height}.");
			}
			finally
			{
				snackbar.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Fact]
	public async Task SnackbarIs8AboveTheBottomOfTheSafeArea()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Enter a name.", "OK");

			// Act
			await ShowAndLayOutAsync(snackbar);

			// Assert
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - 8, snackbar.View.Frame.Bottom);
		});
	}

	[Fact]
	public async Task SnackbarWithTwoLinesIsAsHighAsOnAndroid()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var window = AlertsApple.ShowWindowOfPhoneWidth();
			var snackbar = CreateLookSnackbar("Enter a name. The name field cannot stay empty.", "OK", parentWindow: window);

			try
			{
				// Act
				await ShowAndLayOutAsync(snackbar);

				// Assert
				AlertsApple.AssertClose(68, snackbar.View.Frame.Height, 1);
			}
			finally
			{
				snackbar.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Theory]
	[InlineData(wrappingMessage, false)]
	[InlineData("Saved.\nUndo?", false)]
	[InlineData(wrappingMessage, true)]
	public async Task LongActionGoesBelowAMessageThatDoesNotFitBesideIt(string message, bool isRightToLeft)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var window = AlertsApple.ShowWindowOfPhoneWidth();
			var snackbar = CreateLookSnackbar(message, longActionText, parentWindow: window);
			if (isRightToLeft)
			{
				((UIView)snackbar.View.GetActionButton()!.Superview!).SemanticContentAttribute = UISemanticContentAttribute.ForceRightToLeft;
			}

			try
			{
				// Act
				await ShowAndLayOutAsync(snackbar);

				// Assert
				var (alert, label, button) = GetLookFrames(snackbar.View);
				var textBottom = label.Bottom - 17;
				AlertsApple.AssertClose(textBottom + 2, button.Top);
				AlertsApple.AssertClose(alert.Height, button.Bottom);
				AlertsApple.AssertClose(isRightToLeft ? 8 : alert.Width - 8, isRightToLeft ? button.Left : button.Right);
				AlertsApple.AssertClose(8, label.Left);
			}
			finally
			{
				snackbar.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Fact]
	public async Task LongActionStaysBesideAShortMessage()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Saved", "Undo everything now");

			// Act
			await ShowAndLayOutAsync(snackbar);

			// Assert
			var (_, label, button) = GetLookFrames(snackbar.View);
			Assert.True(button.Width > 128, $"The action is only {button.Width} wide.");
			AlertsApple.AssertClose(label.GetMidY(), button.GetMidY());
			Assert.True(label.Right <= button.Left + 0.6, $"The message ends at {label.Right} and the action starts at {button.Left}.");
		});
	}

	[Fact]
	public async Task SnackbarWithoutActionTextEndsTheTextWhereAndroidDoes()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar(wrappingMessage, string.Empty);

			// Act
			await ShowAndLayOutAsync(snackbar);

			// Assert
			var label = snackbar.View.GetLabel();
			var labelFrame = label.ConvertRectToView(label.Bounds, snackbar.View);
			AlertsApple.AssertClose(16, snackbar.View.Bounds.Width - labelFrame.Right + label.RightPadding);
		});
	}

	[Theory]
	[InlineData("Saved", 320.0)]
	[InlineData(wrappingMessage, 576.0)]
	public async Task SnackbarInAWideWindowFitsItsTextBetween320And576(string message, double expectedWidth)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var window = AlertsApple.ShowWindowThatIsNotKey();
			window.Frame = new CGRect(0, 0, 700, 700);
			var snackbar = CreateLookSnackbar(message, "OK", parentWindow: window);
			try
			{
				// Act
				await ShowAndLayOutAsync(snackbar);

				// Assert
				AlertsApple.AssertClose(expectedWidth, snackbar.View.Frame.Width);
				AlertsApple.AssertClose(window.SafeAreaLayoutGuide.LayoutFrame.GetMidX(), snackbar.View.Frame.GetMidX());
			}
			finally
			{
				snackbar.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Fact]
	public async Task CornerRadiusDoesNotChangeThePaddings()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(30) };

			// Act
			await Snackbar.Make("Padding", () => { }, "Undo", longDuration, options).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			Assert.Equal(8, (double)alertView.GetLabel().LeftPadding);
			Assert.Equal(15.5, (double)alertView.GetLabel().TopPadding);
			Assert.Equal(new UIEdgeInsets(10, 8, 10, 8), alertView.GetActionButton()!.GetContentEdgeInsets());
			AlertsApple.AssertClose(48, alertView.Frame.Height);
			await AssertEventually(() => Math.Abs(alertView.GetBackground().Layer.CornerRadius - 24) < 0.6, timeout: 10000, message: "The corners were not shrunk to half the height.");
		});
	}

	[Fact]
	public async Task SnackbarAppearsWithAFadeAndGrows()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Appears", "OK");

			// Act
			snackbar.Show();

			// Assert
			AlertsApple.AssertClose(0.35, snackbar.View.GetAnimation("opacity").Duration, 0.001);
			if (UIAccessibility.IsReduceMotionEnabled)
			{
				Assert.Null(snackbar.View.Layer.AnimationForKey("transform"));
			}
			else
			{
				AlertsApple.AssertClose(0.35, snackbar.View.GetAnimation("transform").Duration, 0.001);
				AlertsApple.AssertClose(0.8, snackbar.View.Layer.PresentationLayer?.Transform.M11 ?? 0.8, 0.15);
			}

			await Task.CompletedTask;
		});
	}

	[Fact]
	public async Task SnackbarDisappearsWithAFadeOnly()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Disappears", "OK");
			await ShowAndWaitUntilShownAsync(snackbar);

			// Act
			snackbar.Dismiss();

			// Assert
			AlertsApple.AssertClose(0.2, snackbar.View.GetAnimation("opacity").Duration, 0.001);
			Assert.Null(snackbar.View.Layer.AnimationForKey("transform"));
		});
	}

	[Fact]
	public async Task ShownAndIsShownWaitForTheSnackbarToAppear()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var recorder = new SnackbarEventRecorder();
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			// Act
			var showTask = Snackbar.Make("Appears", duration: longDuration).Show();

			// Assert
			Assert.True(showTask.IsCompletedSuccessfully);
			Assert.False(Snackbar.IsShown);
			Assert.Equal(0, recorder.ShownCount);
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "Snackbar.IsShown never became true.");
			Assert.True(stopwatch.ElapsedMilliseconds >= 300, $"The snackbar was reported as shown after {stopwatch.ElapsedMilliseconds} ms.");
			Assert.Equal(1, recorder.ShownCount);
		});
	}

	[Fact]
	public async Task DismissCompletesOnceTheSnackbarIsGone()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = Snackbar.Make("Leaves", duration: longDuration);
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var alertView = AlertsApple.GetSingleAlertView();

			// Act
			var dismissTask = snackbar.Dismiss();

			// Assert
			Assert.False(dismissTask.IsCompleted);
			Assert.True(Snackbar.IsShown);
			Assert.NotNull(alertView.Window);
			await dismissTask.WaitAsync(dismissTimeout);
			Assert.False(Snackbar.IsShown);
			Assert.Null(alertView.Window);
		});
	}

	public enum Dismissal
	{
		Once,
		WhileItAppears,
		Twice,
		FromItsAction,
		AfterItsViewWasRemoved,
		WithoutAnimations
	}

	[Theory]
	[InlineData(Dismissal.Once)]
	[InlineData(Dismissal.WhileItAppears)]
	[InlineData(Dismissal.Twice)]
	[InlineData(Dismissal.FromItsAction)]
	[InlineData(Dismissal.AfterItsViewWasRemoved)]
	[InlineData(Dismissal.WithoutAnimations)]
	public async Task ShownAndDismissedAreRaisedOnceAndDismissedAfterTheSnackbarIsGone(Dismissal dismissal)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var events = new List<string>();
			var snackbar = CreateLookSnackbar("Events", "OK");
			snackbar.OnShown = () => events.Add("Shown");
			snackbar.OnDismissed = () => events.Add(snackbar.View.Window is null ? "Dismissed" : "Dismissed while in the window");
			snackbar.Show();
			if (dismissal is not Dismissal.WhileItAppears)
			{
				await AssertEventually(() => events.Count is 1, timeout: 10000, message: "OnShown was never invoked.");
			}

			if (dismissal is Dismissal.AfterItsViewWasRemoved)
			{
				snackbar.View.RemoveFromSuperview();
			}

			var wereAnimationsEnabled = UIView.AnimationsEnabled;
			UIView.AnimationsEnabled = dismissal is not Dismissal.WithoutAnimations;
			try
			{
				// Act
				if (dismissal is Dismissal.FromItsAction)
				{
					snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside);
				}
				else
				{
					snackbar.Dismiss();
				}

				if (dismissal is Dismissal.Twice)
				{
					snackbar.Dismiss();
				}
			}
			finally
			{
				UIView.AnimationsEnabled = wereAnimationsEnabled;
			}

			// Assert
			await AssertEventually(() => events.Contains("Dismissed"), timeout: 10000, message: $"OnDismissed was not invoked after the view had left: {string.Join(", ", events)}.");

			// A second invocation would arrive within the time of the appearing animation
			var laterAlert = new TestAlert { Duration = TimeSpan.Zero };
			laterAlert.Show();
			await laterAlert.DismissedTask.WaitAsync(dismissTimeout);
			Assert.Equal(new[] { "Shown", "Dismissed" }, events);
		});
	}

	// Android's Material snackbar: the next one is queued, and one that is replaced before it appears is dismissed without being shown
	[Fact]
	public async Task ThreeShowCallsLeaveTheLastSnackbar()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var recorder = new SnackbarEventRecorder();
			await Snackbar.Make("First", duration: longDuration).Show();
			await AssertEventually(() => recorder.ShownCount is 1, timeout: 10000, message: "The first snackbar was never shown.");

			// Act
			await Snackbar.Make("Second", duration: longDuration).Show();
			await Snackbar.Make("Third", duration: longDuration).Show();

			// Assert
			await AssertEventually(() => recorder.ShownCount is 2, timeout: 10000, message: "The third snackbar was never shown.");
			Assert.Equal("Third", AlertsApple.GetSingleAlertView().GetLabel().Text);
			Assert.Equal(new[] { nameof(Snackbar.Shown), nameof(Snackbar.Dismissed), nameof(Snackbar.Dismissed), nameof(Snackbar.Shown) }, recorder.Sequence);
		});
	}

	[Fact]
	public async Task NextSnackbarAppearsWhenTheOneThatItReplacesHasLeft()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			await Snackbar.Make("First", duration: longDuration).Show();
			var firstAlertView = AlertsApple.GetSingleAlertView();

			// Act
			using var second = (Snackbar)Snackbar.Make("Second", duration: longDuration);
			await second.Show();

			// Assert
			var secondAlertView = AlertsApple.GetAlertViews().Single(alertView => alertView != firstAlertView);
			Assert.NotNull(firstAlertView.Superview);
			Assert.Empty(secondAlertView.Subviews);
			await AssertEventually(() => firstAlertView.Superview is null && secondAlertView.Subviews.Length > 0, timeout: 10000, message: "The second snackbar did not take the place of the first one.");
		});
	}

	[Fact]
	public async Task SecondTapOnTheActionReachesNeitherTheActionNorThePage()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Tap", "OK");
			await ShowAndWaitUntilShownAsync(snackbar);
			var button = snackbar.View.GetActionButton()!;
			var center = button.ConvertPointToView(new CGPoint(button.Bounds.GetMidX(), button.Bounds.GetMidY()), AlertsApple.KeyWindow);

			// Act
			button.SendActionForControlEvents(UIControlEvent.TouchUpInside);

			// Assert
			var hitView = AlertsApple.KeyWindow.HitTest(center, null);
			Assert.NotNull(hitView);
			Assert.True(hitView.IsDescendantOfView(snackbar.View), $"A tap would reach {hitView.GetType().Name}.");
			Assert.False(hitView.IsDescendantOfView(button), "A second tap would run the action again.");
		});
	}

	[Fact]
	public async Task SnackbarLeavesWhileAFingerScrolls()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Scrolling", "OK");
			snackbar.Duration = TimeSpan.FromMilliseconds(100);
			snackbar.Show();

			// Act: the run loop of the main thread is in this mode while a finger scrolls
			var end = DateTime.UtcNow.AddSeconds(1.5);
			while (DateTime.UtcNow < end)
			{
				NSRunLoop.Main.RunUntil(NSRunLoopMode.UITracking, NSDate.FromTimeIntervalSinceNow(0.1));
			}

			// Assert
			Assert.Null(AlertsApple.GetTimer(snackbar));
		});
	}

	[Fact]
	public async Task SnackbarThatIsDismissedWhileItAppearsIsCollected()
	{
		SetupBuilder();
		WeakReference snackbarReference = null!, alertViewReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateLookSnackbar("Collected", "OK");
			snackbarReference = new WeakReference(snackbar);
			alertViewReference = new WeakReference(snackbar.View);
			snackbar.Show();

			// Act
			snackbar.Dismiss();

			// Assert
			await AlertsApple.WaitForNoAlertViewAsync();
			snackbar.Dispose();
		});

		await AssertionExtensions.WaitForGC(snackbarReference, alertViewReference);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarSkipsItsAnimationsOnlyWithoutAScreenReader(bool isScreenReaderRunning)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var shownCount = 0;
			var snackbar = CreateLookSnackbar("Read aloud", "OK");
			snackbar.View.IsScreenReaderRunning = () => isScreenReaderRunning;
			snackbar.OnShown = () => shownCount++;

			// Act
			snackbar.Show();

			// Assert
			Assert.Equal(isScreenReaderRunning ? 1 : 0, shownCount);
			Assert.Equal(isScreenReaderRunning, snackbar.View.Layer.AnimationForKey("opacity") is null);

			// Act
			await AssertEventually(() => shownCount is 1, timeout: 10000, message: "OnShown was never invoked.");
			snackbar.Dismiss();

			// Assert
			Assert.Equal(isScreenReaderRunning, snackbar.View.Superview is null);
		});
	}

	[Fact]
	public async Task ShowAnnouncesTheMessageToVoiceOverOnce()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var announcements = new List<string>();
			var snackbar = CreateLookSnackbar("Enter a name.", "OK");
			snackbar.PostAnnouncement = announcements.Add;

			// Act
			snackbar.Show();

			// Assert
			Assert.Equal(new[] { "Enter a name." }, announcements);
		});
	}

	[Theory]
	[InlineData(1.0)]
	[InlineData(0.5)]
	public async Task SnackbarCastsAndroidsShadow(double backgroundAlpha)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var window = AlertsApple.KeyWindow;
			using var page = new UIView(window.Bounds) { BackgroundColor = UIColor.White };
			window.AddSubview(page);
			try
			{
				// Above a view, so that the shadow is inside the window where the window has no safe area below the snackbar
				using var anchor = new UIView(new CGRect(0, window.Bounds.GetMidY(), window.Bounds.Width, 20));
				page.AddSubview(anchor);
				var snackbar = CreateLookSnackbar("Shadow", "OK", backgroundColor: UIColor.White.ColorWithAlpha((nfloat)backgroundAlpha));
				snackbar.Anchor = anchor;
				await ShowAndWaitUntilShownAsync(snackbar);

				// Act
				var image = await VisualBehaviorHelpers.GetImageAsync(window, MauiContext);

				// Assert
				var box = snackbar.View.Frame;
				foreach (var (distance, darkness) in new[] { (1, 0.20), (4, 0.17), (8, 0.12), (12, 0.055) })
				{
					AlertsApple.AssertClose(darkness * backgroundAlpha, 1 - image.GetBrightness(box.GetMidX(), box.Bottom + distance), 0.03);
				}

				AlertsApple.AssertClose(0, 1 - image.GetBrightness(box.GetMidX(), box.Top - 5), 0.02);
			}
			finally
			{
				page.RemoveFromSuperview();
			}
		});
	}

	static TestPlatformSnackbar CreateLookSnackbar(string message, string actionText, UIColor? backgroundColor = null, UIWindow? parentWindow = null) =>
		new(message, backgroundColor ?? UIColor.LightGray, new CGRect(4, 4, 4, 4), UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, actionText, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, parentWindow)
		{
			Duration = longDuration
		};

	static async Task ShowAndLayOutAsync(TestPlatformSnackbar snackbar)
	{
		snackbar.Show();
		await AlertsApple.WaitForLayoutAsync(snackbar.View);
	}

	static async Task ShowAndWaitUntilShownAsync(TestPlatformSnackbar snackbar)
	{
		var isShown = false;
		snackbar.OnShown = () => isShown = true;
		snackbar.Show();
		await AssertEventually(() => isShown, timeout: 10000, message: "OnShown was never invoked.");
	}

	// The frames of the label and of the action in the drawn box
	static (CGRect Alert, CGRect Label, CGRect Button) GetLookFrames(AlertView alertView)
	{
		var label = alertView.GetLabel();
		var button = alertView.GetActionButton()!;

		return (alertView.Frame, label.ConvertRectToView(label.Bounds, alertView), button.ConvertRectToView(button.Bounds, alertView));
	}
}
