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
	const double dockedInputViewHeight = 260;
	const double spacingAboveTheKeyboard = 10;

	static readonly TimeSpan keyboardTimeout = TimeSpan.FromSeconds(10);

	static string? ActionCannotBeClickedReason => null;

	[Fact]
	public async Task ShowAddsOneAlertViewToTheKeyWindowWithTheLabelBeforeTheButton()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Structure", () => { }, "Undo", longDuration).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			Assert.Same(AlertsApple.KeyWindow, alertView.Superview);
			Assert.Equal(2, alertView.Children.Count);
			Assert.IsType<PaddedLabel>(alertView.Children[0]);
			Assert.IsType<PaddedButton>(alertView.Children[1]);
			Assert.Equal("Structure", alertView.GetLabel().Text);
			Assert.Equal("Undo", alertView.GetActionButton()!.Title(UIControlState.Normal));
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

			await Snackbar.Make("Styled", () => { }, "Act", longDuration, options).Show();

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
			AlertsApple.AssertColor(30 / 255d, 200 / 255d, 40 / 255d, 1, button.TitleColor(UIControlState.Normal));
			Assert.Equal("Georgia", button.TitleLabel.Font.FamilyName);
			Assert.Equal(18, (double)button.TitleLabel.Font.PointSize);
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
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Defaults", duration: longDuration).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			AlertsApple.AssertColor(211 / 255d, 211 / 255d, 211 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(0, 0, 0, 1, alertView.GetLabel().TextColor);
			Assert.Equal(14, (double)alertView.GetLabel().Font.PointSize);
			AlertsApple.AssertColor(0, 0, 0, 1, alertView.GetActionButton()!.TitleColor(UIControlState.Normal));
			Assert.Equal(14, (double)alertView.GetActionButton()!.TitleLabel.Font.PointSize);
			var attributes = alertView.GetLabel().AttributedText!.GetCoreTextAttributes(0, out _);
			Assert.Equal(0, attributes!.KerningAdjustment!.Value, 3);
		});
	}

	[Fact]
	public async Task PaddingIsTheLargestCornerRadiusPlusTheDefaultPadding()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(1, 2, 3, 40) };

			await Snackbar.Make("Padding", () => { }, "Undo", longDuration, options).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			Assert.Equal(50, (double)alertView.GetLabel().LeftPadding);
			Assert.Equal(50, (double)alertView.GetLabel().BottomPadding);
			Assert.Equal(50, (double)alertView.GetActionButton()!.RightPadding);
			Assert.Equal(new UIEdgeInsets(50, 50, 50, 50), alertView.GetActionButton()!.GetContentEdgeInsets());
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
	public async Task SnackbarFillsTheSafeAreaWidth()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Full width", () => { }, "Undo", longDuration).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;
			AlertsApple.AssertClose(safeArea.Left + 10, alertView.Frame.Left);
			AlertsApple.AssertClose(safeArea.Right - 10, alertView.Frame.Right);
			AlertsApple.AssertClose(safeArea.Bottom - 10, alertView.Frame.Bottom);
		});
	}

	[Fact]
	public async Task LongMessagesWrapOntoSeveralLines()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Short", () => { }, "Undo", longDuration).Show();
			var shortAlertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(shortAlertView);
			var shortHeight = shortAlertView.Frame.Height;

			await Snackbar.Make(string.Join(' ', Enumerable.Repeat("A very long snackbar message that has to wrap.", 40)), () => { }, "Undo", longDuration).Show();
			var longAlertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(longAlertView);

			Assert.Equal(0, (int)longAlertView.GetLabel().Lines);
			Assert.True(longAlertView.Frame.Height > shortHeight + 30, $"A long message should wrap onto several lines: {longAlertView.Frame.Height} is not taller than {shortHeight} plus two more lines.");
		});
	}

	// AlertView keeps its top at least 10 points below the top of the safe area instead of growing upwards off screen.
	[Fact]
	public async Task VeryLongSnackbarStaysWithinTheSafeArea()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make(string.Join(' ', Enumerable.Repeat("A very long snackbar message that has to wrap.", 400)), () => { }, "Undo", longDuration).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			await AlertsApple.WaitForLayoutAsync(alertView);
			var safeArea = AlertsApple.KeyWindow.SafeAreaLayoutGuide.LayoutFrame;

			Assert.True(alertView.Frame.Top >= safeArea.Top + 10 - 0.6, $"The alert view starts at {alertView.Frame.Top}, above the top of the safe area ({safeArea.Top}) plus 10.");
			AlertsApple.AssertClose(safeArea.Bottom - 10, alertView.Frame.Bottom);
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

	// Android hides the action for this input (SnackbarTests.EmptyActionButtonTextHidesTheActionButton): the platforms differ.
	[Fact]
	public async Task EmptyActionButtonTextKeepsAnEmptyActionButton()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("No action text", () => { }, string.Empty, longDuration).Show();

			var alertView = AlertsApple.GetSingleAlertView();
			var button = Assert.IsType<PaddedButton>(alertView.Children[1]);
			Assert.Equal(string.Empty, Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false).ActionButtonText);
			Assert.False(button.Hidden);
			Assert.Contains(button, alertView.GetContainer().ArrangedSubviews);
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
		SetupBuilder();
		using var recorder = new SnackbarEventRecorder();
		var snackbar = Snackbar.Make("Stays", duration: longDuration);
		await InvokeOnMainThreadAsync(() => snackbar.Show());

		await Assert.ThrowsAsync<UIKitThreadAccessException>(() => Task.Run(() => snackbar.Dismiss()));

		await InvokeOnMainThreadAsync(async () =>
		{
			Assert.Equal(new[] { "Stays" }, await GetVisibleMessagesAsync());
			Assert.True(Snackbar.IsShown);
			Assert.NotNull(GetPlatformSnackbar());
			Assert.Equal(new[] { nameof(Snackbar.Shown) }, recorder.Sequence);
		});
	}

	// ShowPlatform dismisses the snackbar that is shown before it checks the token again: a token cancelled while that happens (here by a
	// Dismissed handler, which the Apple dismissal raises synchronously) stops the new snackbar.
	[Fact]
	public async Task ShowWithATokenCancelledWhileTheShownSnackbarIsDismissedThrowsAndShowsNothing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("First", duration: longDuration).Show();
			using var cancellationTokenSource = new CancellationTokenSource();
			using var recorder = new SnackbarEventRecorder(afterDismissed: cancellationTokenSource.Cancel);

			await Assert.ThrowsAsync<OperationCanceledException>(() => Snackbar.Make("Second", duration: longDuration).Show(cancellationTokenSource.Token));

			Assert.Equal(new[] { nameof(Snackbar.Dismissed) }, recorder.Sequence);
			Assert.Null(GetPlatformSnackbar());
			Assert.False(Snackbar.IsShown);
			Assert.Empty(AlertsApple.GetAlertViews());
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

			var before = NSDate.Now.SecondsSinceReferenceDate;
			await anchor.DisplaySnackbar("Styled by the extension", () => { }, "Act", TimeSpan.FromMilliseconds(12345), options);
			var after = NSDate.Now.SecondsSinceReferenceDate;

			var alertView = AlertsApple.GetSingleAlertView();
			AlertsApple.AssertColor(200 / 255d, 10 / 255d, 20 / 255d, 1, alertView.GetBackground().BackgroundColor);
			AlertsApple.AssertColor(10 / 255d, 20 / 255d, 200 / 255d, 1, alertView.GetLabel().TextColor);
			AlertsApple.AssertColor(30 / 255d, 200 / 255d, 40 / 255d, 1, alertView.GetActionButton()!.TitleColor(UIControlState.Normal));
			Assert.Equal("Act", alertView.GetActionButton()!.Title(UIControlState.Normal));
			var platformSnackbar = Assert.IsType<PlatformSnackbar>(GetPlatformSnackbar(), exactMatch: false);
			Assert.Equal(TimeSpan.FromMilliseconds(12345), platformSnackbar.Duration);
			AlertsApple.AssertTimerFiresAfterTheDuration(platformSnackbar, TimeSpan.FromMilliseconds(12345), before, after);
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
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			first.Dispose();
			var actionCount = 0;
			await new Snackbar { Text = "Second", Action = () => actionCount++, Duration = longDuration }.Show();

			first.Dispose();
			Assert.True(await ClickVisibleActionAsync(), "No snackbar action button was found to click.");

			Assert.Equal(1, actionCount);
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

	// Disposing a snackbar that is shown only unsubscribes its action button here: nothing has to be taken off screen first.
	static Task TakeTheSnackbarOffScreenBeforeItIsDisposedAsync() => Task.CompletedTask;

	// A Snackbar is the AlertView that has an action button; a Toast has none.
	static IEnumerable<AlertView> GetSnackbarAlertViews() => AlertsApple.GetAlertViews().Where(alertView => alertView.GetActionButton() is not null);

	static Task<IReadOnlyList<string>> GetVisibleMessagesAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. GetSnackbarAlertViews().Select(alertView => alertView.GetLabel().Text ?? string.Empty)]);

	static Task<IReadOnlyList<string>> GetVisibleActionTextsAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. GetSnackbarAlertViews().Select(alertView => alertView.GetActionButton()!.Title(UIControlState.Normal) ?? string.Empty)]);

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