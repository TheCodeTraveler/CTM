using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using CoreText;
using Foundation;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit.Sdk;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using Font = Microsoft.Maui.Font;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	static string? ActionCannotBeClickedReason => null;

	[Fact]
	public async Task ShowAddsOneAlertViewToTheKeyWindowWithTheLabelBeforeTheButton()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Snackbar.Make("Structure", () => { }, "Undo", longDuration).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			Assert.Same(AlertsApple.KeyWindow, alertView.Superview);
			Assert.Equal(2, alertView.Children.Count);
			Assert.IsType<PaddedLabel>(alertView.Children[0]);
			Assert.IsType<PaddedButton>(alertView.Children[1]);
			Assert.Equal("Structure", alertView.GetLabel().Text);
			Assert.Equal("Undo", alertView.GetActionButton()!.GetDrawnText());
			Assert.Equal(new UIView[] { alertView.Children[0], alertView.Children[1] }, alertView.GetContainer().ArrangedSubviews);
		});
	}

	// The default duration (3 s) comes from the constructor for an initializer and from Make for Make.
	[Fact]
	public async Task DefaultDurationOfThreeSecondsReachesThePlatformSnackbar()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await new Snackbar { Text = "Constructor default" }.Show();
			Assert.Equal(TimeSpan.FromSeconds(3), Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false).Duration);

			await Snackbar.Make("Make default").Show();
			Assert.Equal(TimeSpan.FromSeconds(3), Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false).Duration);
		});
	}

	[Fact]
	public async Task VisualOptionsAreAppliedToTheAlertViewParts()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallApplicationHandler();
			var options = new SnackbarOptions
			{
				BackgroundColor = Color.FromRgb(200, 10, 20),
				TextColor = Color.FromRgb(10, 20, 200),
				Font = Font.OfSize("Courier", 22),
				CharacterSpacing = 3,
				ActionButtonTextColor = Color.FromRgb(30, 200, 40),
				ActionButtonFont = Font.OfSize("Georgia", 18)
			};

			// Act
			await Snackbar.Make("Styled", () => { }, "Act", longDuration, options).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			var label = alertView.GetLabel();
			AlertsApple.AssertColor(200 / 255d, 10 / 255d, 20 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(10 / 255d, 20 / 255d, 200 / 255d, 1, label.TextColor);
			Assert.Equal("Courier", label.Font.FamilyName);
			Assert.Equal(22, (double)label.Font.PointSize);
			// The amount of kerning is pinned by CharacterSpacingKernsTheMessageBy100TimesTheValueOverThePointSize.
			var attributes = label.AttributedText!.GetCoreTextAttributes(0, out _);
			Assert.True(attributes!.KerningAdjustment > 0, $"The message is not spaced: KerningAdjustment is {attributes.KerningAdjustment}.");
			var button = alertView.GetActionButton()!;
			AlertsApple.AssertColor(30 / 255d, 200 / 255d, 40 / 255d, 1, button.GetDrawnTextColor());
			Assert.Equal("Georgia", button.GetDrawnFont().FamilyName);
			Assert.Equal(18, (double)button.GetDrawnFont().PointSize);
			Assert.Equal(0.0893 * 18, button.GetLetterSpacing(0), 3);
		});
	}

	// The expected values follow the unit documented on SnackbarOptions.CharacterSpacing; a MAUI Label with the same CharacterSpacing is
	// kerned by CharacterSpacing points instead.
	[Theory]
	[InlineData(3.0, 24.0, 12.5)]
	[InlineData(3.0, 12.0, 25.0)]
	[InlineData(0.5, 20.0, 2.5)]
	public async Task CharacterSpacingKernsTheMessageBy100TimesTheValueOverThePointSize(double characterSpacing, double fontSize, double expectedKerning)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallApplicationHandler();

			await Snackbar.Make("Spaced", () => { }, "Act", longDuration, new SnackbarOptions { Font = Font.OfSize("Courier", fontSize), CharacterSpacing = characterSpacing }).Show();

			var label = AlertsApple.GetSingleAlertView().GetLabel();
			Assert.Equal(fontSize, (double)label.Font.PointSize);
			Assert.Equal(expectedKerning, label.AttributedText!.GetCoreTextAttributes(0, out _)!.KerningAdjustment!.Value, 3);
		});
	}

	[Fact]
	public async Task DefaultVisualOptionsUseTheAlertDefaults()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Snackbar.Make("Defaults", duration: longDuration).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			AlertsApple.AssertColor(211 / 255d, 211 / 255d, 211 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(0, 0, 0, 1, alertView.GetLabel().TextColor);
			Assert.Equal(14, (double)alertView.GetLabel().Font.PointSize);
			AlertsApple.AssertColor(0, 0, 0, 1, alertView.GetActionButton()!.GetDrawnTextColor());
			Assert.Equal(14, (double)alertView.GetActionButton()!.TitleLabel.Font.PointSize);
			var attributes = alertView.GetLabel().AttributedText!.GetCoreTextAttributes(0, out _);
			Assert.Equal(0, attributes!.KerningAdjustment!.Value, 3);
		});
	}

	[Theory]
	[InlineData(AlertCorner.TopLeft)]
	[InlineData(AlertCorner.TopRight)]
	[InlineData(AlertCorner.BottomLeft)]
	[InlineData(AlertCorner.BottomRight)]
	public async Task CornerRadiusRoundsOnlyTheMatchingCorner(AlertCorner roundedCorner)
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions
			{
				CornerRadius = new CornerRadius(
					roundedCorner is AlertCorner.TopLeft ? 20 : 0,
					roundedCorner is AlertCorner.TopRight ? 20 : 0,
					roundedCorner is AlertCorner.BottomLeft ? 20 : 0,
					roundedCorner is AlertCorner.BottomRight ? 20 : 0)
			};

			await Snackbar.Make("Corners", () => { }, "Undo", longDuration, options).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var background = alertView.GetBackground();
			await AssertEventually(() => background.Layer.Mask is not null && background.Bounds.Width > 0, timeout: 10000, message: "The rounded background was never laid out.");
			var bounds = background.Bounds;
			var points = new Dictionary<AlertCorner, CGPoint>
			{
				[AlertCorner.TopLeft] = new(1, 1),
				[AlertCorner.TopRight] = new(bounds.Width - 1.5, 1),
				[AlertCorner.BottomLeft] = new(1, bounds.Height - 1.5),
				[AlertCorner.BottomRight] = new(bounds.Width - 1.5, bounds.Height - 1.5)
			};

			foreach (var (corner, point) in points)
			{
				Assert.Equal(corner != roundedCorner, AlertsApple.IsInsideMask(background, point));
			}
		});
	}

	[Fact]
	public async Task SnackbarWithADurationOfTimeSpanMaxValueStaysUntilItIsDismissed()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = Snackbar.Make("No internet connection", duration: TimeSpan.MaxValue);

			// Act
			await snackbar.Show();

			// Assert
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "Snackbar.IsShown never became true.");

			// Act
			await snackbar.Dismiss().WaitAsync(dismissTimeout);

			// Assert
			Assert.False(Snackbar.IsShown);
			Assert.Empty(AlertsApple.GetAlertViews());
		});
	}

	[Fact]
	public async Task SnackbarFillsTheSafeAreaWidth()
	{
		Skip.If(AlertsApple.IsKeyWindowWide, "In a wide window, a snackbar fits its text.");
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = Snackbar.Make("Full width", () => { }, "Undo", longDuration);

			// Act
			await snackbar.Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			AlertsApple.AssertClose(safeArea.Left + 8, alertView.Frame.Left);
			AlertsApple.AssertClose(safeArea.Right - 8, alertView.Frame.Right);
		});
	}

	[Fact]
	public async Task LongMessagesWrapOntoSeveralLines()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Short", () => { }, "Undo", longDuration).Show();
			var shortAlertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(shortAlertView);
			var shortHeight = shortAlertView.Frame.Height;
			await Snackbar.Make(string.Empty).Dismiss();
			await AlertsApple.WaitForNoAlertViewAsync();

			// Act
			await Snackbar.Make(string.Join(' ', Enumerable.Repeat("A very long snackbar message that has to wrap.", 40)), () => { }, "Undo", longDuration).Show();
			var longAlertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(longAlertView);

			// Assert
			Assert.Equal(0, (int)longAlertView.GetLabel().Lines);
			Assert.True(longAlertView.Frame.Height > shortHeight + 30, $"A long message should wrap onto several lines: {longAlertView.Frame.Height} is not taller than {shortHeight} plus two more lines.");
		});
	}

	// AlertView keeps its top at least 8 points below the top of the safe area instead of growing upwards off screen.
	[Fact]
	public async Task VeryLongSnackbarStaysWithinTheSafeArea()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Snackbar.Make(string.Join(' ', Enumerable.Repeat("A very long snackbar message that has to wrap.", 400)), () => { }, "Undo", longDuration).Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;

			Assert.True(alertView.Frame.Top >= safeArea.Top + 8 - 0.6, $"The alert view starts at {alertView.Frame.Top}, above the top of the safe area ({safeArea.Top}) plus 8.");
			AlertsApple.AssertClose(safeArea.Bottom - 8, alertView.Frame.Bottom);
		});
	}

	[Fact]
	public async Task EmptyMessageDisplaysAnEmptyLabel()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make(string.Empty, () => { }, "Undo", longDuration).Show();

			Assert.Equal(string.Empty, AlertsApple.GetSingleAlertView().GetLabel().Text);
		});
	}

	[Fact]
	public async Task EmptyActionButtonTextShowsNoButton()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = Snackbar.Make("No action text", () => { }, string.Empty, longDuration);

			// Act
			await snackbar.Show();

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			Assert.IsType<PaddedLabel>(Assert.Single(alertView.Children));
			Assert.Equal(string.Empty, Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false).ActionButtonText);
			Assert.Equal("No action text", alertView.GetLabel().Text);
		});
	}

	// UIKit only accepts calls from the main thread (the binding checks it in Debug builds).
	[Fact]
	public async Task ShowOffTheUiThreadThrowsUIKitThreadAccessExceptionAndShowsNothing()
	{
		Skip.IfNot(UIApplication.CheckForIllegalCrossThreadCalls, "UIKit does not check the thread of its callers in this build.");
		SetupBuilder();

		await Assert.ThrowsAsync<UIKitThreadAccessException>(() => Task.Run(() => Snackbar.Make("Off the UI thread", duration: longDuration).Show()));

		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(GetPlatformSnackbar());
			Assert.False(Snackbar.IsShown);
			Assert.Empty(AlertsApple.GetAlertViews());
		});
	}

	// Alert.Dismiss removes the view through UIKit, which fails off the UI thread the same way.
	[Fact]
	public async Task DismissOffTheUiThreadThrowsUIKitThreadAccessExceptionAndKeepsTheSnackbar()
	{
		Skip.IfNot(UIApplication.CheckForIllegalCrossThreadCalls, "UIKit does not check the thread of its callers in this build.");

		// Arrange
		SetupBuilder();
		using var recorder = new SnackbarEventRecorder();
		var snackbar = Snackbar.Make("Stays", duration: longDuration);
		await InvokeOnMainThreadAsync(() => snackbar.Show());
		await AssertHelpers.AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

		// Act & Assert
		await Assert.ThrowsAsync<UIKitThreadAccessException>(() => Task.Run(() => snackbar.Dismiss()));

		// Assert
		await InvokeOnMainThreadAsync(async () =>
		{
			Assert.Equal(new[] { "Stays" }, await GetVisibleMessagesAsync());
			Assert.True(Snackbar.IsShown);
			Assert.NotNull(GetPlatformSnackbar());
			Assert.Equal(new[] { nameof(Snackbar.Shown) }, recorder.Sequence);
		});
	}

	// A Show of the instance that shows the snackbar waits for its dismissal, as on Android, and checks the token while it waits
	[Fact]
	public async Task ShowAgainWithATokenCancelledWhileItsSnackbarLeavesThrowsAndShowsNothing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = Snackbar.Make("Shown twice", duration: longDuration);
			await snackbar.Show();
			using var cancellationTokenSource = new CancellationTokenSource();
			using var recorder = new SnackbarEventRecorder();

			// Act
			var secondShowTask = snackbar.Show(cancellationTokenSource.Token);
			await cancellationTokenSource.CancelAsync();

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondShowTask);
			await AlertsApple.WaitForNoAlertViewAsync();
			Assert.Null(GetPlatformSnackbar());
			Assert.False(Snackbar.IsShown);
			Assert.Equal(1, recorder.DismissedCount);
		});
	}

	[Fact]
	public async Task ShowWithoutAnchorLeavesTheAnchorViewNull()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("No anchor", duration: longDuration).Show();

			Assert.Null(AlertsApple.GetSingleAlertView().AnchorView);
		});
	}

	[Fact]
	public async Task ShowWithAnAnchorWithoutAPlatformViewLeavesTheAnchorViewNull()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Detached anchor", anchor: new Button(), duration: longDuration).Show();

			Assert.Null(AlertsApple.GetSingleAlertView().AnchorView);
		});
	}

	[Fact]
	public async Task ShowWithAnAnchorWhosePlatformViewIsNotAUIViewLeavesTheAnchorViewNull()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new StubView { Handler = new StubViewHandler(MauiContext) };
			Assert.NotNull(anchor.Handler.PlatformView);
			Assert.False(anchor.Handler.PlatformView is UIView);

			await Snackbar.Make("Odd anchor", anchor: anchor, duration: longDuration).Show();

			Assert.Null(AlertsApple.GetSingleAlertView().AnchorView);
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionForwardsTheVisualOptionsAndTheDurationToThePlatform()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			VisualElement? anchor = null;
			var options = new SnackbarOptions
			{
				BackgroundColor = Color.FromRgb(200, 10, 20),
				TextColor = Color.FromRgb(10, 20, 200),
				ActionButtonTextColor = Color.FromRgb(30, 200, 40)
			};

			// Act
			var before = NSDate.Now.SecondsSinceReferenceDate;
			await anchor.DisplaySnackbar("Styled by the extension", () => { }, "Act", TimeSpan.FromMilliseconds(12345), options);
			var after = NSDate.Now.SecondsSinceReferenceDate;

			// Assert
			var alertView = AlertsApple.GetSingleAlertView();
			AlertsApple.AssertColor(200 / 255d, 10 / 255d, 20 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(10 / 255d, 20 / 255d, 200 / 255d, 1, alertView.GetLabel().TextColor);
			AlertsApple.AssertColor(30 / 255d, 200 / 255d, 40 / 255d, 1, alertView.GetActionButton()!.GetDrawnTextColor());
			Assert.Equal("Act", alertView.GetActionButton()!.GetDrawnText());
			var platformSnackbar = Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false);
			Assert.Equal(TimeSpan.FromMilliseconds(12345), platformSnackbar.Duration);
			AlertsApple.AssertTimerFiresAfterTheDuration(platformSnackbar, TimeSpan.FromMilliseconds(12345), before, after, AlertAnimations.SecondsASnackbarTakesToAppear);
		});
	}

	[Fact]
	public async Task ShowAnchoredToAPageIgnoresTheAnchor()
	{
		SetupBuilder();
		var page = new ContentPage { Content = new Label { Text = "Page anchor" } };

		await AttachAndRun(page, async handler =>
		{
			Assert.NotNull(handler.PlatformView);

			await Snackbar.Make("Page anchor", anchor: page, duration: longDuration).Show();

			Assert.Null(AlertsApple.GetSingleAlertView().AnchorView);
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionUsesTheElementAsTheAnchorView()
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, Margin = new Thickness(0, 400, 0, 0), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start };
		var layout = new VerticalStackLayout { Children = { anchor } };

		await AttachAndRun(layout, async handler =>
		{
			var platformAnchor = (UIView)anchor.Handler!.PlatformView!;

			await anchor.DisplaySnackbar("From the extension", duration: longDuration);

			var alertView = AlertsApple.GetSingleAlertView();
			Assert.Same(platformAnchor, alertView.AnchorView);
			alertView.Dismiss();
		});
	}

	[Fact]
	public async Task DisposeStopsTheActionButtonFromInvokingTheAction()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionCount = 0;
			var snackbar = new Snackbar { Text = "Dispose", Action = () => actionCount++, Duration = longDuration };
			await snackbar.Show();

			snackbar.Dispose();
			Assert.True(await ClickVisibleActionAsync(), "No snackbar action button was found to click.");

			Assert.Equal(0, actionCount);
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingManagedStateKeepsTheActionButtonWorking()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionCount = 0;
			var snackbar = new DisposableSnackbar { Text = "Finalizer path", Action = () => actionCount++, Duration = longDuration };
			await snackbar.Show();

			snackbar.CallDispose(false);
			Assert.True(await ClickVisibleActionAsync(), "No snackbar action button was found to click.");

			Assert.Equal(1, actionCount);
		});
	}

	[Fact]
	public async Task SecondDisposeOfTheSameSnackbarDoesNotDisposeALaterPlatformSnackbar()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			first.Dispose();
			var actionCount = 0;
			await new Snackbar { Text = "Second", Action = () => actionCount++, Duration = longDuration }.Show();

			// Act
			first.Dispose();
			await AssertHelpers.AssertEventually(() => AlertsApple.GetAlertViews().Count is 1, timeout: 10000, message: "The first snackbar never left.");
			Assert.True(await ClickVisibleActionAsync(), "No snackbar action button was found to click.");

			// Assert
			Assert.Equal(1, actionCount);
		});
	}

	[Fact]
	public async Task DisposeKeepsTheActionOfTheSnackbarThatAnotherInstanceShows()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionCount = 0;
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			await new Snackbar { Text = "Second", Action = () => actionCount++, Duration = longDuration }.Show();

			// Act
			first.Dispose();
			await AssertHelpers.AssertEventually(() => AlertsApple.GetAlertViews().Count is 1, timeout: 10000, message: "The first snackbar never left.");
			Assert.True(await ClickVisibleActionAsync(), "No snackbar action button was found to click.");

			// Assert
			Assert.Equal(1, actionCount);
			await AlertsApple.WaitForNoAlertViewAsync();
		});
	}

	[Fact]
	public async Task SnackbarDoesNotLeakAfterItIsDismissed()
	{
		SetupBuilder();
		WeakReference snackbarReference = null!, platformReference = null!, alertViewReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new Snackbar { Text = "Leak", Action = () => { }, Duration = longDuration };
			await snackbar.Show();
			snackbarReference = new WeakReference(snackbar);
			platformReference = new WeakReference(GetPlatformSnackbar());
			alertViewReference = new WeakReference(AlertsApple.GetSingleAlertView());

			await snackbar.Dismiss().WaitAsync(dismissTimeout);
		});

		await AssertionExtensions.WaitForGC(snackbarReference, platformReference, alertViewReference);
	}

	[Fact]
	public async Task SnackbarDoesNotLeakAfterItDismissedItself()
	{
		SetupBuilder();
		WeakReference snackbarReference = null!, platformReference = null!, alertViewReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			using var recorder = new SnackbarEventRecorder();
			var snackbar = new Snackbar { Text = "Leak", Action = () => { }, Duration = TimeSpan.FromMilliseconds(300) };
			await snackbar.Show();
			snackbarReference = new WeakReference(snackbar);
			platformReference = new WeakReference(GetPlatformSnackbar());
			alertViewReference = new WeakReference(AlertsApple.GetSingleAlertView());

			await AssertEventually(() => recorder.DismissedCount == 1, timeout: 10000, message: "The snackbar never dismissed itself.");
		});

		await AssertionExtensions.WaitForGC(snackbarReference, platformReference, alertViewReference);
	}

	// Disposing a snackbar that is shown only unsubscribes its action button here: nothing has to be taken off screen first.
	static Task TakeTheSnackbarOffScreenBeforeItIsDisposedAsync() => Task.CompletedTask;

	// A Snackbar is the AlertView that has an action button; a Toast has none.
	static IEnumerable<AlertView> GetSnackbarAlertViews() => AlertsApple.GetAlertViews().Where(alertView => alertView.GetActionButton() is not null);

	static Task<IReadOnlyList<string>> GetVisibleMessagesAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. GetSnackbarAlertViews().Select(alertView => alertView.GetLabel().Text ?? string.Empty)]);

	static Task<IReadOnlyList<string>> GetVisibleActionTextsAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. GetSnackbarAlertViews().Select(alertView => alertView.GetActionButton()!.GetDrawnText())]);

	static Task<bool> ClickVisibleActionAsync()
	{
		var button = GetSnackbarAlertViews().FirstOrDefault()?.GetActionButton();
		button?.SendActionForControlEvents(UIControlEvent.TouchUpInside);
		return Task.FromResult(button is not null);
	}

	// A subclass can reach the protected Dispose(bool): a Snackbar has no finalizer, so the false overload is otherwise unreachable.
	sealed class DisposableSnackbar : Snackbar
	{
		public void CallDispose(bool isDisposing) => Dispose(isDisposing);
	}

	sealed class PlatformWindowHandler(UIWindow platformWindow) : IElementHandler
	{
		public object? PlatformView => platformWindow;

		public IElement? VirtualView { get; private set; }

		public IMauiContext? MauiContext => null;

		public void SetMauiContext(IMauiContext mauiContext)
		{
		}

		public void SetVirtualView(IElement view) => VirtualView = view;

		public void UpdateValue(string property)
		{
		}

		public void Invoke(string command, object? args = null)
		{
		}

		public void DisconnectHandler() => VirtualView = null;
	}
}