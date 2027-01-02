using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using UIKit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

// The look of the toast of Android 12 and later on iOS and Mac Catalyst, in points
public partial class ToastTests
{
	const string longToastText = "Enter a name. The name field cannot stay empty, so type your first and last name before you continue. "
		+ "We use it on your profile, on every receipt and in the messages that we send to you.";

	public enum ToastDismissal
	{
		Once,
		Twice,
		WhileItAppears,
		AfterItWasDisposed
	}

	[Fact]
	public async Task ToastKeepsAndroidsColorsInDarkMode()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var window = AlertsApple.KeyWindow;
			var style = window.OverrideUserInterfaceStyle;
			window.OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;
			try
			{
				// Act
				await Toast.Make("Dark", ToastDuration.Long).Show();

				// Assert
				var alertView = AlertsApple.GetSingleAlertView();
				await AlertsApple.WaitForLayoutAsync(alertView);
				AlertsApple.AssertColor(238 / 255d, 237 / 255d, 244 / 255d, 1, alertView.GetBackground().BackgroundColor!.GetResolvedColor(alertView.TraitCollection));
				AlertsApple.AssertColor(26 / 255d, 27 / 255d, 33 / 255d, 1, alertView.GetLabel().TextColor!.GetResolvedColor(alertView.TraitCollection));
			}
			finally
			{
				window.OverrideUserInterfaceStyle = style;
			}
		});
	}

	[Fact]
	public async Task ToastWithOneLineIsAPillThatFitsItsText()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Toast.Make("Enter a name.", ToastDuration.Long).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var label = alertView.GetLabel();
			var textWidth = label.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue)).Width;
			AlertsApple.AssertClose(44, alertView.Frame.Height);
			// 16 before the icon, the icon, 10 beside it, and 16 after the text
			AlertsApple.AssertClose(16 + 24 + textWidth + 16 + 10, alertView.Frame.Width, 1);
			await AssertEventually(() => Math.Abs(alertView.GetBackground().Layer.CornerRadius - 22) < 0.6, timeout: 10000, message: "The pill was not rounded to half its height.");
			// A continuous corner flattens the ends of a pill
			Assert.Equal(CoreAnimation.CACornerCurve.Circular, alertView.GetBackground().Layer.CornerCurve);
		});
	}

	[Fact]
	public async Task ToastShowsTheIconOfTheAppInACircleBeforeItsText()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Toast.Make(longToastText, ToastDuration.Long).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var imageView = Assert.IsType<UIImageView>(alertView.GetContainer().ArrangedSubviews[0], exactMatch: false);
			Assert.NotNull(imageView.Image);
			var icon = imageView.ConvertRectToView(imageView.Bounds, alertView);
			var label = alertView.GetLabel();
			var text = label.ConvertRectToView(label.Bounds, alertView);
			AlertsApple.AssertClose(16, icon.Left);
			AlertsApple.AssertClose(24, icon.Width);
			AlertsApple.AssertClose(24, icon.Height);
			AlertsApple.AssertClose(alertView.Bounds.GetMidY(), icon.GetMidY());
			AlertsApple.AssertClose(10, text.Left + label.LeftPadding - icon.Right);
			Assert.Equal(12, (double)imageView.Layer.CornerRadius);
			// A Mac icon stands in a margin, which the circle leaves out
			Assert.Equal(OperatingSystem.IsMacCatalyst() ? 824.0 / 1024 : 1, (double)imageView.Layer.ContentsRect.Width, 3);
		});
	}

	[Fact]
	public async Task LongToastEndsAfterTwoLines()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Toast.Make(longToastText, ToastDuration.Long).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var label = alertView.GetLabel();
			AlertsApple.AssertClose(AlertsApple.IsKeyWindowWide ? 580 : 320, alertView.Frame.Width);
			Assert.InRange((double)alertView.Frame.Height, 59, 61);
			Assert.Equal(longToastText, label.Text);
			Assert.Equal(UILineBreakMode.TailTruncation, label.LineBreakMode);
		});
	}

	[Fact]
	public async Task LongToastInAWideWindowIs580Wide()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			using var window = AlertsApple.ShowWindowThatIsNotKey();
			window.Frame = new CGRect(0, 0, 700, 700);
			var toast = new TestPlatformToast(longToastText, UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 6)
			{
				Duration = TimeSpan.FromSeconds(30),
				ParentWindow = window
			};
			try
			{
				// Act
				toast.Show();

				// Assert
				await AlertsApple.WaitForLayoutAsync(toast.View);
				AlertsApple.AssertClose(580, toast.View.Frame.Width);
			}
			finally
			{
				toast.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Theory]
	[InlineData(-1, 1)]
	[InlineData(1, 2)]
	public async Task TextThatFitsTheWidestToastIsNotCut(double pointsOverTheLimit, int expectedLines)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			const string text = "A message near the limit";
			var font = UIFont.SystemFontOfSize(14)!;
			using var measureLabel = new UILabel { Text = text, Font = font };
			var textWidth = measureLabel.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue)).Width;
			// The icon takes 40 and stands 10 before the text, so the padding after the text takes up the rest
			var trailingPadding = (nfloat)(320 + pointsOverTheLimit - 40 - 10 - textWidth);
			using var window = AlertsApple.ShowWindowOfPhoneWidth();
			var toast = new LimitToast(text, font, new UIEdgeInsets(13, 16, 13, trailingPadding), window) { Duration = TimeSpan.FromSeconds(30) };
			try
			{
				// Act
				toast.Show();

				// Assert
				await AlertsApple.WaitForLayoutAsync(toast.View);
				var label = toast.View.GetLabel();
				var lines = (int)Math.Round((toast.View.Frame.Height - 26) / font.LineHeight);
				Assert.True(expectedLines == lines, $"{lines} lines: view {toast.View.Frame}, label {label.Frame}, intrinsic {label.IntrinsicContentSize}, text {textWidth}, padding {label.LeftPadding}+{label.RightPadding}.");
			}
			finally
			{
				toast.Dismiss();
				window.Hidden = true;
			}
		});
	}

	[Fact]
	public async Task ToastIs48AboveTheBottomOfTheSafeArea()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var toast = Toast.Make("Above the bottom", ToastDuration.Long);

			// Act
			await toast.Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			AlertsApple.AssertClose(AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame.Bottom - 48, alertView.Frame.Bottom);
		});
	}

	[Fact]
	public async Task ToastIs48AboveTheSafeAreaAnd8AboveTheKeyboard()
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no software keyboard.");
		SetupBuilder();
		var field = new Entry { VerticalOptions = LayoutOptions.Start };

		await AttachAndRun(new VerticalStackLayout { field }, async _ =>
		{
			// Arrange
			var window = AlertsApple.KeyWindow;
			// Longer than a Toast lasts: on a slow simulator the keyboard takes several seconds
			var toast = new TestPlatformToast("Moves", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 16) { Duration = TimeSpan.FromSeconds(30) };
			try
			{
				toast.Show();
				var alertView = toast.View;
				await AlertsApple.WaitForLayoutAsync(alertView);
				AlertsApple.AssertClose(window.SafeAreaLayoutGuide.LayoutFrame.Bottom - 48, alertView.Frame.Bottom);

				// Act
				var keyboardTop = await AlertsApple.DockInputViewAsync(field, 200);

				// Assert
				await AssertEventually(() => Math.Abs(alertView.Frame.Bottom - (keyboardTop - 8)) < 0.6, timeout: 10000, message: $"The toast ends at {alertView.Frame.Bottom}, the keyboard starts at {keyboardTop}.");

				// Act
				await AlertsApple.UndockInputViewAsync(window);

				// Assert
				await AssertEventually(() => Math.Abs(alertView.Frame.Bottom - (window.SafeAreaLayoutGuide.LayoutFrame.Bottom - 48)) < 0.6, timeout: 10000, message: $"The toast ends at {alertView.Frame.Bottom} after the keyboard closed.");
			}
			finally
			{
				toast.Dismiss();
			}
		});
	}

	[Fact]
	public async Task TapOnAToastReachesThePage()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			await Toast.Make("Tap through", ToastDuration.Long).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);

			// Act
			var hitView = AlertsApple.KeyWindow.HitTest(alertView.Center, null);

			// Assert
			Assert.NotNull(hitView);
			Assert.False(hitView.IsDescendantOfView(alertView));
		});
	}

	[Fact]
	public async Task ToastStaysAboveAModalPageThatOpensLater()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var window = AlertsApple.KeyWindow;
			await Toast.Make("Above", ToastDuration.Long).Show();
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			using var modalPage = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.FullScreen };
			modalPage.View!.BackgroundColor = UIColor.Black;

			// Act
			await window.RootViewController!.PresentViewControllerAsync(modalPage, false);
			try
			{
				// Assert: the pill's color just inside its top edge
				await AssertEventually(async () =>
				{
					var image = await VisualBehaviorHelpers.GetImageAsync(window, MauiContext);
					return image.GetBrightness(alertView.Frame.GetMidX(), alertView.Frame.Top + 5) > 0.9;
				}, timeout: 10000, message: "The modal page covers the toast.");
			}
			finally
			{
				await modalPage.DismissViewControllerAsync(false);
			}
		});
	}

	[Fact]
	public async Task ToastCastsAShadow()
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
				await Toast.Make("Shadow", ToastDuration.Long).Show();
				var alertView = AlertsApple.GetSingleAlertView();
				await AssertEventually(() => alertView.Layer.AnimationKeys is null or [] && alertView.Frame.Width > 0, timeout: 10000, message: "The toast did not finish appearing.");

				// Act
				var image = await VisualBehaviorHelpers.GetImageAsync(window, MauiContext);

				// Assert
				var box = alertView.Frame;
				Assert.InRange(1 - image.GetBrightness(box.GetMidX(), box.Bottom + 1), 0.10, 0.22);
				AlertsApple.AssertClose(0, 1 - image.GetBrightness(box.GetMidX(), box.Top - 5), 0.02);
			}
			finally
			{
				page.RemoveFromSuperview();
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ToastAppearsAndDisappearsWithAndroidsAnimations(bool isReduceMotionEnabled)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var toast = new TestPlatformToast("Animated", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 6) { Duration = TimeSpan.FromSeconds(30) };
			var alertView = toast.View;
			alertView.IsReduceMotionEnabled = () => isReduceMotionEnabled;

			// Act
			toast.Show();

			// Assert
			var container = alertView.GetContainer();
			AlertsApple.AssertClose(0.066, alertView.GetAnimation("opacity").Duration, 0.001);
			AlertsApple.AssertClose(0.283, container.GetAnimation("opacity").Duration, 0.001);
			// Before UIKit commits them, the begin time of an animation is its delay
			AlertsApple.AssertClose(0, alertView.GetAnimation("opacity").BeginTime, 0.001);
			AlertsApple.AssertClose(0.05, container.GetAnimation("opacity").BeginTime, 0.001);
			AssertScales(alertView, 0.333);
			if (!isReduceMotionEnabled)
			{
				AlertsApple.AssertClose(0.9, alertView.GetStartScale(), 0.001);
				AlertsApple.AssertCurve(alertView.GetAnimation("transform"), 0, 0, 0, 1);
			}

			// Act
			await AssertEventually(() => alertView.Layer.AnimationKeys is null or [] && container.Layer.AnimationKeys is null or [], timeout: 10000, message: "The toast did not finish appearing.");
			toast.Dismiss();

			// Assert
			AlertsApple.AssertClose(0.1, alertView.GetAnimation("opacity").Duration, 0.001);
			AlertsApple.AssertClose(0.166, container.GetAnimation("opacity").Duration, 0.001);
			AlertsApple.AssertClose(0.15, alertView.GetAnimation("opacity").BeginTime, 0.001);
			AlertsApple.AssertClose(0, container.GetAnimation("opacity").BeginTime, 0.001);
			AssertScales(alertView, 0.25);
			if (!isReduceMotionEnabled)
			{
				AlertsApple.AssertClose(0.9, alertView.Transform.A, 0.001);
				AlertsApple.AssertCurve(alertView.GetAnimation("transform"), 0.3, 0, 1, 1);
			}
			await AlertsApple.WaitForNoAlertViewAsync();
		});

		void AssertScales(AlertView alertView, double duration)
		{
			if (isReduceMotionEnabled)
			{
				Assert.Null(alertView.Layer.AnimationForKey("transform"));
				return;
			}

			AlertsApple.AssertClose(duration, alertView.GetAnimation("transform").Duration, 0.001);
		}
	}

	[Theory]
	[InlineData(ToastDismissal.Once)]
	[InlineData(ToastDismissal.Twice)]
	[InlineData(ToastDismissal.WhileItAppears)]
	[InlineData(ToastDismissal.AfterItWasDisposed)]
	public async Task DismissedToastLeavesAfterItsAnimation(ToastDismissal dismissal)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var toast = Toast.Make("Leaves", ToastDuration.Long);
			await toast.Show();
			var alertView = AlertsApple.GetSingleAlertView();
			if (dismissal is not ToastDismissal.WhileItAppears)
			{
				await AssertEventually(() => alertView.Layer.AnimationKeys is null or [], timeout: 10000, message: "The toast did not finish appearing.");
			}

			if (dismissal is ToastDismissal.AfterItWasDisposed)
			{
				toast.Dispose();
			}

			// Act
			await toast.Dismiss();
			if (dismissal is ToastDismissal.Twice)
			{
				await toast.Dismiss();
			}

			// Assert
			Assert.NotNull(alertView.Superview);
			await AssertEventually(() => alertView.Superview is null && GetPlatformToast() is null, timeout: 10000, message: "The toast stayed in the window.");
		});
	}

	[Fact]
	public async Task ShowAnnouncesTheMessageOfAToastToVoiceOver()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			var announcements = new List<string>();
			var toast = new TestPlatformToast("Saved", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, 0)
			{
				Duration = TimeSpan.FromSeconds(30),
				PostAnnouncement = announcements.Add
			};

			// Act
			toast.Show();

			// Assert
			Assert.Equal(new[] { "Saved" }, announcements);
			toast.Dismiss();
		});
	}

	sealed class LimitToast : PlatformToast
	{
		public LimitToast(string message, UIFont font, UIEdgeInsets messagePadding, UIWindow parentWindow)
			: base(message, UIColor.White, CGRect.Empty, UIColor.Black, font, 0, messagePadding)
		{
			ParentWindow = parentWindow;
		}

		public AlertView View => AlertView;
	}
}