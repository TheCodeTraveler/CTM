using System.Diagnostics;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Platform;
using Google.Android.Material.Shape;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using Button = Microsoft.Maui.Controls.Button;
using Color = Microsoft.Maui.Graphics.Color;
using Font = Microsoft.Maui.Font;
using MaterialSnackbar = Google.Android.Material.Snackbar.Snackbar;
using ScrollView = Microsoft.Maui.Controls.ScrollView;
using View = Android.Views.View;
using Window = Microsoft.Maui.Controls.Window;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SnackbarTests
{
	public enum AnchorPosition
	{
		OnTheScreen,
		AboveTheScreen,
		BelowTheScreen
	}

	static string? ActionCannotBeClickedReason => null;

	[Fact]
	public async Task SnackbarViewIsAddedToTheActivityContent()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("In the content", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(Android.Resource.Id.Content, ((View)layout.Parent!).Id);
		});
	}

	[Fact]
	public async Task DurationIsPassedToTheMaterialSnackbarInMilliseconds()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Duration", duration: TimeSpan.FromMilliseconds(12345)).Show();

			Assert.Equal(12345, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	// The default duration (3 s) comes from the constructor for an initializer and from Make for Make.
	[Fact]
	public async Task DefaultDurationOfThreeSecondsReachesTheMaterialSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await new Snackbar { Text = "Constructor default" }.Show();
			Assert.Equal(3000, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);

			await Snackbar.Make("Make default").Show();
			Assert.Equal(3000, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	[Fact]
	public async Task DefaultVisualOptionsUseTheAlertDefaults()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Defaults", () => { }, "Act", longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Colors.Black.ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(Colors.Black.ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(14 * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.Equal(14 * AlertsAndroid.Density, action.TextSize, 0.5);
			Assert.Equal(0, message.LetterSpacing);
			AotSafeAssert.All(GetCornerRadii(), radius => Assert.Equal(4 * AlertsAndroid.Density, radius, 0.01));
			await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
			using var bitmap = AlertsAndroid.RenderBackground(layout);
			Assert.Equal(Colors.LightGray.ToPlatform().ToArgb(), bitmap.GetPixel(bitmap.Width / 2, 6));
		});
	}

	[Fact]
	public async Task VisualOptionsAreAppliedToTheSnackbarViews()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions
			{
				TextColor = Color.FromRgb(10, 20, 200),
				Font = Font.OfSize("sans-serif", 20, FontWeight.Bold),
				CharacterSpacing = 2,
				ActionButtonTextColor = Color.FromRgb(30, 200, 40),
				ActionButtonFont = Font.OfSize("serif", 18, FontWeight.Regular, FontSlant.Italic)
			};

			await Snackbar.Make("Styled", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Color.FromRgb(10, 20, 200).ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(20 * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.True(message.Typeface!.IsBold);

			// The amount of spacing is pinned by CharacterSpacingIsTheLetterSpacingOfTheMessageInEm.
			Assert.True(message.LetterSpacing > 0, $"The message is not spaced: LetterSpacing is {message.LetterSpacing}.");
			Assert.Equal(Color.FromRgb(30, 200, 40).ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(18 * AlertsAndroid.Density, action.TextSize, 0.5);
			Assert.True(action.Typeface!.IsItalic);
			Assert.False(action.Typeface.IsBold);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2286: a translucent text view blends the text color with the background color.
	[Fact]
	public async Task MessageAndActionTextAreOpaque()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions
			{
				BackgroundColor = Color.FromArgb("#D5092E"),
				TextColor = Colors.White,
				ActionButtonTextColor = Colors.White
			};

			// Act
			await Snackbar.Make("White text", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var message = AlertsAndroid.GetMessageView(layout);
			var action = AlertsAndroid.GetActionView(layout);
			Assert.Equal(Colors.White.ToPlatform().ToArgb(), message.CurrentTextColor);
			Assert.Equal(1f, message.Alpha);
			Assert.Equal(Colors.White.ToPlatform().ToArgb(), action.CurrentTextColor);
			Assert.Equal(1f, action.Alpha);
		});
	}

	// The expected values follow the unit documented on SnackbarOptions.CharacterSpacing; a MAUI Label with the same CharacterSpacing is
	// spaced by CharacterSpacing * 0.0624 em instead.
	[Theory]
	[InlineData(2.0, 20.0)]
	[InlineData(2.0, 10.0)]
	[InlineData(0.125, 14.0)]
	public async Task CharacterSpacingIsTheLetterSpacingOfTheMessageInEm(double characterSpacing, double fontSize)
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("Spaced", () => { }, "Act", longDuration, new SnackbarOptions { Font = Font.OfSize("sans-serif", fontSize), CharacterSpacing = characterSpacing }).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var message = AlertsAndroid.GetMessageView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			Assert.Equal(fontSize * AlertsAndroid.Density, message.TextSize, 0.5);
			Assert.Equal(characterSpacing, message.LetterSpacing, EmCoefficientPrecision);
		});
	}

	[Fact]
	public async Task TypefaceComesFromTheFontManagerOfTheApplicationHandler()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var font = Font.OfSize("serif", 16, FontWeight.Bold, FontSlant.Italic);
			var fontManager = MauiContext.Services.GetRequiredService<IFontManager>();

			await Snackbar.Make("Typeface", () => { }, "Act", longDuration, new SnackbarOptions { Font = font, ActionButtonFont = font }).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(fontManager.GetTypeface(font)!.Handle, AlertsAndroid.GetMessageView(layout).Typeface!.Handle);
			Assert.Equal(fontManager.GetTypeface(font)!.Handle, AlertsAndroid.GetActionView(layout).Typeface!.Handle);
		});
	}

	[Fact]
	public async Task FontSizeOfZeroKeepsTheDefaultTextSizes()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var nativeDefault = MaterialSnackbar.Make(AlertsAndroid.Content, "Native", MaterialSnackbar.LengthIndefinite)!.View;
			var defaultMessageSize = AlertsAndroid.GetMessageView(nativeDefault).TextSize;
			var defaultActionSize = AlertsAndroid.GetActionView(nativeDefault).TextSize;
			var options = new SnackbarOptions { Font = Font.OfSize("sans-serif", 0), ActionButtonFont = Font.OfSize("sans-serif", 0) };

			await Snackbar.Make("Default sizes", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(defaultMessageSize, AlertsAndroid.GetMessageView(layout).TextSize, 0.01);
			Assert.Equal(defaultActionSize, AlertsAndroid.GetActionView(layout).TextSize, 0.01);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2645
	[Fact]
	public async Task MessageThatFitsTheFreeHeightIsShownInFull()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			await Snackbar.Make(CreateMessage(12), duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var message = AlertsAndroid.GetMessageView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			Assert.Equal(12, message.LineCount);
			Assert.False(IsEllipsized(message), "A message that fits was cut off.");
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task MessageThatIsTooLongUsesTheFreeHeightAndEndsWithAnEllipsis(bool isActionTooWideToStayNextToTheMessage)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionButtonText = isActionTooWideToStayNextToTheMessage ? "Open the settings page" : "OK";

			// Act
			await Snackbar.Make(CreateMessage(200), () => { }, actionButtonText, longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertFillsTheFreeHeightAsync(snackbarView);
			var action = AlertsAndroid.GetActionView(snackbarView);
			Assert.True(action.Height > 0 && action.Layout is Android.Text.Layout actionLayout && actionLayout.Height <= action.Height, $"The action button is cut off: its height is {action.Height} px.");
			Assert.True(GetBottomOnScreen(action) <= GetBottomOnScreen(snackbarView), "The action button leaves the snackbar.");
		});
	}

	// .NET MAUI puts a modal page in a CoordinatorLayout.
	[Fact]
	public async Task MessageOnAModalPageThatIsTooLongUsesTheFreeHeightAndEndsWithAnEllipsis()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Modal" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				await AssertFillsTheFreeHeightAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// The insets of the window can change without a layout pass of the snackbar. In portrait, a display cutout can be as high as the status bar
	// and keep the top inset when the status bar is hidden: in landscape, it is at the side.
	[Fact]
	public async Task MessageThatIsTooLongMakesRoomForTheStatusBarThatAppears()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Before Android 11, a window that is laid out edge to edge keeps the inset of a hidden status bar, so the free height does not change.");
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = AlertsAndroid.Activity;
			var window = activity.Window!;
			var requestedOrientation = activity.RequestedOrientation;
			var wasPortrait = IsPortrait(window.DecorView);
			var insetsController = WindowCompat.GetInsetsController(window, window.DecorView)!;
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			activity.RequestedOrientation = ScreenOrientation.Landscape;
			try
			{
				await AssertEventually(() => !IsPortrait(window.DecorView) && GetTopInset(window.DecorView) > 0, timeout: 10000, message: "The window did not turn to landscape with a status bar.");
				var topInsetWithStatusBar = GetTopInset(window.DecorView);
				insetsController.Hide(WindowInsetsCompat.Type.StatusBars());
				await AssertEventually(() => GetTopInset(window.DecorView) < topInsetWithStatusBar, timeout: 10000, message: "Hiding the status bar did not make the top inset smaller, so the free height did not change.");
				var topInsetWithoutStatusBar = GetTopInset(window.DecorView);
				await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertFillsTheFreeHeightAsync(snackbarView);

				// Act
				insetsController.Show(WindowInsetsCompat.Type.StatusBars());
				await AssertEventually(() => GetTopInset(window.DecorView) > topInsetWithoutStatusBar, timeout: 10000, message: "The status bar never appeared.");

				// Assert
				await AssertFillsTheFreeHeightAsync(snackbarView);
			}
			finally
			{
				insetsController.Show(WindowInsetsCompat.Type.StatusBars());
				RestoreTheWindow(window);

				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(window.DecorView) == wasPortrait, timeout: 10000);
			}
		});
	}

	[Fact]
	public async Task BackgroundColorIsRenderedByTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { BackgroundColor = Color.FromRgb(200, 10, 20) };

			await Snackbar.Make("Background", () => { }, "Act", longDuration, options).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
			using var bitmap = AlertsAndroid.RenderBackground(layout);
			Assert.Equal(new Android.Graphics.Color(200, 10, 20).ToArgb(), bitmap.GetPixel(bitmap.Width / 2, 6));
		});
	}

	[Fact]
	public async Task UniformCornerRadiusIsScaledByTheScreenDensityOnEveryCorner()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(8) };

			await Snackbar.Make("Corners", () => { }, "Act", longDuration, options).Show();

			var radii = GetCornerRadii();
			Assert.Equal(8, radii.Length);
			AotSafeAssert.All(radii, radius => Assert.Equal(8 * AlertsAndroid.Density, radius, 0.01));
		});
	}

	[Fact]
	public async Task CornerRadiiAreAppliedToTheMatchingCorners()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var options = new SnackbarOptions { CornerRadius = new CornerRadius(1, 2, 3, 4) };

			await Snackbar.Make("Corners", () => { }, "Act", longDuration, options).Show();

			var density = AlertsAndroid.Density;
			AotSafeAssert.SequenceEqual(
				new[] { 1, 1, 2, 2, 4, 4, 3, 3 }.Select(radius => radius * density).ToArray(),
				GetCornerRadii());
		});
	}

	[Fact]
	public async Task SnackbarWithoutAnAnchorIsShownAboveTheNavigationBar()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Act
			var snackbarView = await ShowSnackbarAsync("No anchor");

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetBottomAboveTheNavigationBar(snackbarView), "above the navigation bar");
		});
	}

	[Fact]
	public async Task SnackbarOfAnAnchorWithoutAPlatformViewIsShownAtTheBottom()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Detached anchor");

			// Act
			var snackbarView = await ShowSnackbarAsync("Detached anchor", new Button());

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarIsShownAboveItsAnchor()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(anchor, async handler =>
		{
			// Act
			var snackbarView = await ShowSnackbarAsync("Anchored", anchor);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)handler.PlatformView!) - GetMargin(snackbarView), "above its anchor");
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionShowsTheSnackbarAboveTheElement()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44 };

		await AttachAndRun(anchor, async handler =>
		{
			// Act
			await anchor.DisplaySnackbar("From the extension", duration: longDuration);
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)handler.PlatformView!) - GetMargin(snackbarView), "above its anchor");
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOfAnAnchorOffTheScreenIsShownAtTheBottomAndStaysThere(bool isAboveTheScreen)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44 };
		var (scrollView, _) = CreateScrollingContent(anchor, spaceAbove: isAboveTheScreen ? 100 : 1500);

		await RunOnPageAsync(scrollView, async decorView =>
		{
			var anchorView = (View)anchor.Handler!.PlatformView!;
			if (isAboveTheScreen)
			{
				await scrollView.ScrollToAsync(0, 600, false);
				await AssertEventually(() => GetTopOnScreen(anchorView) < 0, timeout: 10000, message: "The anchor did not scroll off the top.");
			}

			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Off the screen");

			// Act
			var snackbarView = await ShowSnackbarAsync("Off the screen", anchor);

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);

			// Act
			await scrollView.ScrollToAsync(0, isAboveTheScreen ? 0 : 1200, false);
			await AssertEventually(() => GetTopOnScreen(anchorView) > 0 && GetTopOnScreen(anchorView) < decorView.Height, timeout: 10000, message: "The anchor did not scroll onto the screen.");

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);
		});
	}

	[Theory]
	[InlineData(AnchorPosition.OnTheScreen)]
	[InlineData(AnchorPosition.AboveTheScreen)]
	[InlineData(AnchorPosition.BelowTheScreen)]
	public async Task AnchoredSnackbarDoesNotMoveWhenTheLayoutOfThePageChanges(AnchorPosition anchorPositionAfterwards)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44 };
		var (scrollView, spaceAboveTheAnchor) = CreateScrollingContent(anchor, spaceAbove: 300);

		await RunOnPageAsync(scrollView, async decorView =>
		{
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var snackbarView = await ShowSnackbarAsync("Stays here", anchor);
			var bottomWhenShown = GetTopOnScreen(anchorView) - GetMargin(snackbarView);
			await AssertEndsAtAsync(snackbarView, () => bottomWhenShown, "above its anchor");
			var anchorTopWhenShown = GetTopOnScreen(anchorView);

			// Act
			if (anchorPositionAfterwards is AnchorPosition.AboveTheScreen)
			{
				await scrollView.ScrollToAsync(0, 800, false);
			}

			spaceAboveTheAnchor.HeightRequest = anchorPositionAfterwards is AnchorPosition.BelowTheScreen ? 3000 : 250;

			// Assert
			await AssertEventually(() => anchorPositionAfterwards switch
			{
				AnchorPosition.AboveTheScreen => GetTopOnScreen(anchorView) < 0 && !anchorView.IsLayoutRequested,
				AnchorPosition.BelowTheScreen => GetTopOnScreen(anchorView) > decorView.Height,
				_ => GetTopOnScreen(anchorView) < anchorTopWhenShown
			}, timeout: 10000, message: "The anchor did not move.");
			await AssertStaysAtAsync(snackbarView, bottomWhenShown);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarDoesNotMoveWhenThePageScrolls()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44 };
		var (scrollView, _) = CreateScrollingContent(anchor, spaceAbove: 500);

		await RunOnPageAsync(scrollView, async _ =>
		{
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var snackbarView = await ShowSnackbarAsync("Stays here", anchor);
			var bottomWhenShown = GetBottomOnScreen(snackbarView);
			var anchorTopWhenShown = GetTopOnScreen(anchorView);

			// Act
			await scrollView.ScrollToAsync(0, 200, false);
			await AssertEventually(() => GetTopOnScreen(anchorView) < anchorTopWhenShown, timeout: 10000, message: "The page did not scroll.");

			// Assert
			await AssertStaysAtAsync(snackbarView, bottomWhenShown);
		});
	}

	[Fact]
	public async Task AnchoredSnackbarDoesNotMoveWhenAnotherPageIsShown()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };
		var content = new Grid { Children = { anchor } };

		await RunOnPageAsync(content, async _ =>
		{
			var pageView = (View)((ContentPage)content.Parent).Handler!.PlatformView!;
			var otherPage = new ContentPage { Content = new Label { Text = "Another page" } };
			var otherPageView = (View)otherPage.ToHandler(MauiContext).PlatformView!;
			var snackbarView = await ShowSnackbarAsync("Stays here", anchor);
			var bottomWhenShown = GetBottomOnScreen(snackbarView);
			try
			{
				// Act
				AlertsAndroid.Content.RemoveView(pageView);
				AlertsAndroid.Content.AddView(otherPageView, 0);
				await AssertEventually(() => otherPageView.Height > 0, timeout: 10000, message: "The other page was never laid out.");

				// Assert
				await AssertStaysAtAsync(snackbarView, bottomWhenShown);
			}
			finally
			{
				AlertsAndroid.Content.RemoveView(otherPageView);
				otherPage.Handler?.DisconnectHandler();
			}
		});
	}

	// A rotation puts an anchor in the lower half of a portrait window below a landscape window
	[Fact]
	public async Task AnchoredSnackbarIsPlacedAgainWhenTheWindowIsResized()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44 };
		var (scrollView, spaceAboveTheAnchor) = CreateScrollingContent(anchor, spaceAbove: 300);

		await RunOnPageAsync(scrollView, async decorView =>
		{
			var activity = AlertsAndroid.Activity;
			var requestedOrientation = activity.RequestedOrientation;
			activity.RequestedOrientation = ScreenOrientation.Portrait;
			try
			{
				await AssertEventually(() => IsPortrait(decorView), timeout: 10000, message: "The window is not in portrait.");
				spaceAboveTheAnchor.HeightRequest = (decorView.Width / AlertsAndroid.Density) + 50;
				var anchorView = (View)anchor.Handler!.PlatformView!;
				await AssertEventually(() => GetTopOnScreen(anchorView) > decorView.Width, timeout: 10000, message: "The anchor did not move down.");
				var snackbarView = await ShowSnackbarAsync("Placed again", anchor);
				await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor");

				// Act
				activity.RequestedOrientation = ScreenOrientation.Landscape;
				await AssertEventually(() => !IsPortrait(decorView), timeout: 10000, message: "The window did not turn to landscape.");

				// Assert
				await AssertEndsAtAsync(snackbarView, () => GetBottomAboveTheNavigationBar(snackbarView), "above the navigation bar in landscape");
				Assert.True(GetTopOnScreen(snackbarView) >= GetTopInset(decorView), "The snackbar covers the status bar.");
				Assert.False(IsEllipsized(AlertsAndroid.GetMessageView(snackbarView)), "The message was cut off.");

				// Act
				activity.RequestedOrientation = ScreenOrientation.Portrait;
				await AssertEventually(() => IsPortrait(decorView), timeout: 10000, message: "The window did not turn back to portrait.");

				// Assert
				await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor again");
			}
			finally
			{
				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(decorView), timeout: 10000);
			}
		});
	}

	// An anchor at the bottom of the page is near the bottom of every window, so only a new read of its place finds it there
	[Fact]
	public async Task AnchoredSnackbarFollowsItsAnchorWhenTheWindowIsResized()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 100) };

		await RunOnPageAsync(new Grid { Children = { anchor } }, async decorView =>
		{
			var activity = AlertsAndroid.Activity;
			var requestedOrientation = activity.RequestedOrientation;
			activity.RequestedOrientation = ScreenOrientation.Portrait;
			try
			{
				await AssertEventually(() => IsPortrait(decorView), timeout: 10000, message: "The window is not in portrait.");
				var anchorView = (View)anchor.Handler!.PlatformView!;
				var snackbarView = await ShowSnackbarAsync("Follows its anchor", anchor);
				await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor");

				// Act
				activity.RequestedOrientation = ScreenOrientation.Landscape;
				await AssertEventually(() => !IsPortrait(decorView), timeout: 10000, message: "The window did not turn to landscape.");

				// Assert
				await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor in landscape");
			}
			finally
			{
				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(decorView), timeout: 10000);
			}
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnchoredSnackbarIsShownAboveItsAnchorOnlyWhenItFitsThere(bool isRoomEnough)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new BoxView { HeightRequest = 44, VerticalOptions = LayoutOptions.Start };

		await RunOnPageAsync(new Grid { Children = { anchor } }, async decorView =>
		{
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Fits");
			var neededRoom = placeWithoutAnchor.Bottom - placeWithoutAnchor.Top + (2 * placeWithoutAnchor.Margin);
			var anchorTop = GetTopInset(decorView) + neededRoom - (isRoomEnough ? 0 : 1);

			// A translation places the anchor to the pixel, which a layout in .NET MAUI's units does not
			anchorView.TranslationY = anchorTop - GetTopOnScreen(anchorView);

			// Act
			var snackbarView = await ShowSnackbarAsync("Fits", anchor);

			// Assert
			await AssertStaysAtAsync(snackbarView, isRoomEnough ? anchorTop - placeWithoutAnchor.Margin : placeWithoutAnchor.Bottom);
		});
	}

	[Fact]
	public async Task MessageTooLongForTheRoomAboveItsAnchorIsShownInFullAtTheBottom()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 200, 0, 0) };

		await RunOnPageAsync(new Grid { Children = { anchor } }, async _ =>
		{
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync(CreateMessage(12));

			// Act
			var snackbarView = await ShowSnackbarAsync(CreateMessage(12), anchor);

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);
			var message = AlertsAndroid.GetMessageView(snackbarView);
			Assert.Equal(12, message.LineCount);
			Assert.False(IsEllipsized(message), "The message was cut off.");
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarOfAHiddenAnchorIsShownAtTheBottom(bool isHiddenAfterItWasShown)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, IsVisible = isHiddenAfterItWasShown, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };

		await RunOnPageAsync(new Grid { Children = { anchor } }, async _ =>
		{
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Hidden anchor");

			// Act
			anchor.IsVisible = false;
			var snackbarView = await ShowSnackbarAsync("Hidden anchor", anchor);

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);
		});
	}

	// A page that appears can show a snackbar before the handlers of its views exist
	[Fact]
	public async Task SnackbarGoesToItsAnchorOnceTheAnchorHasAPlatformView()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };
		var content = new Grid();

		await RunOnPageAsync(content, async _ =>
		{
			var snackbarView = await ShowSnackbarAsync("Not there yet", anchor);

			// Act
			content.Add(anchor);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView), "above its anchor");
		});
	}

	// An error label that becomes visible in the click that shows the snackbar is not laid out yet when the snackbar is shown
	[Fact]
	public async Task SnackbarGoesToItsAnchorOnceTheAnchorIsLaidOut()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, IsVisible = false, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };

		await RunOnPageAsync(new Grid { Children = { anchor } }, async _ =>
		{
			// Act
			var showTask = Snackbar.Make("Shown before its anchor", anchor: anchor, duration: longDuration).Show();
			anchor.IsVisible = true;
			await showTask;
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView), "above its anchor");
		});
	}

	// Android reports a swipe only to a snackbar in a CoordinatorLayout, as on a modal page, and finds it by its bounds
	[Fact]
	public async Task AnchoredSnackbarOnAModalPageCanBeSwipedAway()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };

		await RunOnModalPageAsync(new Grid { Children = { anchor } }, async _ =>
		{
			var snackbarView = await ShowSnackbarAsync("Swipe me away", anchor);
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView), "above its anchor");

			// Act
			SwipeAway(snackbarView);

			// Assert
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The swipe did not dismiss the snackbar.");
		});
	}

	[Fact]
	public async Task SnackbarOfARemovedPageDoesNotKeepThePageAlive()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		WeakReference pageReference = null!, anchorReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };
			var page = new ContentPage { Content = new Grid { Children = { anchor } } };
			var pageView = (View)page.ToHandler(MauiContext).PlatformView!;
			AlertsAndroid.Content.AddView(pageView, 0);
			await AssertEventually(() => pageView.Height > 0, timeout: 10000, message: "The page was never laid out.");
			await ShowSnackbarAsync("Leak", anchor);
			pageReference = new WeakReference(page);
			anchorReference = new WeakReference(anchor);

			// Act
			await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();
			AlertsAndroid.Content.RemoveView(pageView);
			page.Handler?.DisconnectHandler();

			// The last snackbar stays referenced by the static platform snackbar, so show another one.
			await ShowSnackbarAsync("Replacement");
		});

		// Assert
		await AssertionExtensions.WaitForGC(pageReference, anchorReference);
	}

	// An anchor that fills the page leaves no room above it
	[Fact]
	public async Task AnchorThatFillsThePageLeavesTheSnackbarWhereItGoesWithoutAnAnchor()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new BoxView { WidthRequest = 300, HeightRequest = 5000 };

		await AttachAndRun(anchor, async _ =>
		{
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			var (expectedTop, expectedBottom) = (GetTopOnScreen(baselineView), GetBottomOnScreen(baselineView));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			// Act
			await Snackbar.Make("Baseline", anchor: anchor, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The anchored snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal((expectedTop, expectedBottom), (GetTopOnScreen(snackbarView), GetBottomOnScreen(snackbarView)));
		});
	}

	// A form that shows an error at its first field while the keyboard is open: the message fits neither above the field nor behind the keyboard.
	// .NET MAUI pans the window for the keyboard by default, and then Android does not tell Material about the keyboard.
	[Theory]
	[InlineData(false, SoftInput.AdjustPan)]
	[InlineData(false, SoftInput.AdjustResize)]
	[InlineData(true, SoftInput.AdjustPan)]
	[InlineData(true, SoftInput.AdjustResize)]
	public async Task SnackbarIsShownInFullAboveTheKeyboard(bool isAnchoredToAFieldAtTheTop, SoftInput softInputMode)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(softInputMode, async (field, _, decorView) =>
		{
			await ShowKeyboardAsync(field, decorView);

			// Act
			await Snackbar.Make(CreateMessage(4), anchor: isAnchoredToAFieldAtTheTop ? field : null, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			var message = AlertsAndroid.GetMessageView(snackbarView);
			Assert.Equal(4, message.LineCount);
			Assert.False(IsEllipsized(message), "The message was cut off.");
			Assert.True(GetTopOnScreen(snackbarView) >= GetTopOnScreen(decorView) + GetTopInset(decorView), "The snackbar covers the status bar.");
		});
	}

	[Fact]
	public async Task SnackbarFollowsTheKeyboardThatOpensAndCloses()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (field, _, decorView) =>
		{
			await Snackbar.Make(CreateMessage(200), duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertFillsTheFreeHeightAsync(snackbarView);
			var bottomWithoutKeyboard = GetBottomOnScreen(snackbarView);

			// Act
			await ShowKeyboardAsync(field, decorView);

			// Assert
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			await AssertFillsTheFreeHeightAsync(snackbarView);

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEventually(() => GetBottomOnScreen(snackbarView) == bottomWithoutKeyboard, timeout: 10000, message: "The snackbar did not go back to the bottom of the window.");
			await AssertFillsTheFreeHeightAsync(snackbarView);
		});
	}

	// The window is panned for a field that the keyboard would cover, and back for a field at the top.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarStaysJustAboveTheKeyboardWhenTheFocusMovesToAnotherField(bool isFieldAtTheTopFocusedFirst)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			await ShowKeyboardAsync(isFieldAtTheTopFocusedFirst ? fieldAtTheTop : fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: !isFieldAtTheTopFocusedFirst);
			await Snackbar.Make("Stays above the keyboard", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);

			// Act
			EditTextHelpers.GetEditText(isFieldAtTheTopFocusedFirst ? fieldAtTheBottom : fieldAtTheTop).RequestFocus();
			await AssertPanEndsAsync(decorView, isPanned: isFieldAtTheTopFocusedFirst);

			// Assert
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
		});
	}

	// The error of a form at its first field while the user types in the last one: the window is panned up, and the first field with it.
	[Fact]
	public async Task ShortMessageOfAFieldThatIsPannedOffTheScreenIsShownAboveTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			await ShowKeyboardAsync(fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: true);
			Assert.True(GetTopOnScreen((View)fieldAtTheTop.Handler!.PlatformView!) < 0, "The field at the top is still on the screen.");

			// Act
			await Snackbar.Make("Enter a name.", anchor: fieldAtTheTop, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			await AssertEndsAboveTheKeyboardAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()), decorView);
		}, spaceAboveTheFieldAtTheTop: 160);
	}

	// https://github.com/CommunityToolkit/Maui/issues/3673: the message that a note is saved. When the user presses Done on the keyboard,
	// the Completed event of the field shows it right before the keyboard closes. When the user presses Back, it can already be on the screen.
	// .NET MAUI pans the window for the field at the bottom, and Android moves it back while the keyboard closes.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarStaysAboveTheNavigationBarWhenTheKeyboardOfAFieldAtTheBottomCloses(bool isOnTheScreenWhenTheKeyboardCloses)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (_, fieldAtTheBottom, decorView) =>
		{
			Skip.IfNot(GetSystemBarsBottomInset(decorView) > 0, "The device has no navigation bar at the bottom of the window.");

			// The root view of .NET MAUI consumes the window insets, so before Android 11 the snackbar gets them from the toolkit only
			var insetsConsumer = new FrameLayout(AlertsAndroid.Activity);
			ViewCompat.SetOnApplyWindowInsetsListener(insetsConsumer, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(insetsConsumer, 0);
			try
			{
				await ShowKeyboardAsync(fieldAtTheBottom, decorView);
				await AssertPanEndsAsync(decorView, isPanned: true);
				await Snackbar.Make("Your note is saved.", duration: longDuration).Show();
				await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, message: "The snackbar was never added to the window.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				if (isOnTheScreenWhenTheKeyboardCloses)
				{
					await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
				}

				// Act
				await RequestTheKeyboardToCloseAsync(fieldAtTheBottom);

				// Assert
				await AssertEventually(() => GetKeyboardHeight(decorView) == 0, timeout: 10000, message: "The keyboard did not close.");
				await AssertPanEndsAsync(decorView, isPanned: false);
				await AssertIsAboveTheSystemBarsAsync(snackbarView, decorView);
			}
			finally
			{
				AlertsAndroid.Content.RemoveView(insetsConsumer);
			}
		});
	}

	[Theory]
	[InlineData(SoftInput.AdjustPan)]
	[InlineData(SoftInput.AdjustResize)]
	public async Task SnackbarOfAnAnchorBehindTheKeyboardReturnsToItsAnchorWhenTheKeyboardCloses(SoftInput softInputMode)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(softInputMode, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			var anchorView = (View)fieldAtTheBottom.Handler!.PlatformView!;
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			await AssertEventually(() => GetKeyboardTop(decorView) <= GetTopOnScreen(anchorView), timeout: 10000, message: "The keyboard does not cover the field at the bottom.");

			// Act
			var snackbarView = await ShowSnackbarAsync("Behind the keyboard", fieldAtTheBottom);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetKeyboardTop(decorView) - GetMargin(snackbarView), "above the keyboard");

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor");
		});
	}

	// Android does not slide this page while a snackbar is shown, so with AdjustPan the field stays behind the keyboard too
	[Theory]
	[InlineData(SoftInput.AdjustPan, false)]
	[InlineData(SoftInput.AdjustPan, true)]
	[InlineData(SoftInput.AdjustResize, false)]
	[InlineData(SoftInput.AdjustResize, true)]
	public async Task SnackbarOfAFieldThatGetsTheFocusStaysVisible(SoftInput softInputMode, bool isFieldBelowTheScreen)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();
		var field = new Entry { Text = "Field", HeightRequest = 44 };
		var (scrollView, spaceAboveTheField) = CreateScrollingContent(field, spaceAbove: 1500);

		await RunOnPageAsync(scrollView, async decorView =>
		{
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(field);
			var fieldView = (View)field.Handler!.PlatformView!;
			if (!isFieldBelowTheScreen)
			{
				spaceAboveTheField.HeightRequest = (decorView.Height / AlertsAndroid.Density) - 150;
				await AssertEventually(() => GetTopOnScreen(fieldView) < decorView.Height, timeout: 10000, message: "The field did not move onto the screen.");
			}

			var snackbarView = await ShowSnackbarAsync("About the field", field);

			// Act
			await ShowKeyboardAsync(field, decorView);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => Math.Min(GetTopOnScreen(fieldView), GetKeyboardTop(decorView)) - GetMargin(snackbarView), "above the field or the keyboard");
			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEndsAtAsync(snackbarView, () => Math.Min(GetTopOnScreen(fieldView) - GetMargin(snackbarView), GetBottomAboveTheNavigationBar(snackbarView)), "above the field or the navigation bar");
		}, softInputMode);
	}

	[Fact]
	public async Task SnackbarGoesToTheBottomWhenTheKeyboardClosesAfterItsAnchorWasRemoved()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, _, decorView) =>
		{
			var anchor = new Label { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 150, 0, 0) };
			var grid = (Grid)fieldAtTheTop.Parent;
			grid.Add(anchor);
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			var snackbarView = await ShowSnackbarAsync("Its anchor goes away", anchor);
			var bottomWhenShown = GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView);
			await AssertEndsAtAsync(snackbarView, () => bottomWhenShown, "above its anchor");
			await WaitForTheWindowToSettleAsync(decorView);

			// Act
			grid.Remove(anchor);

			// Assert
			await AssertStaysAtAsync(snackbarView, bottomWhenShown);

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetBottomAboveTheNavigationBar(snackbarView), "above the navigation bar");
		});
	}

	// A page that is pushed can lay its views out once more after their first layout, for example when its navigation bar takes its place
	[Fact]
	public async Task SnackbarFollowsAnAnchorThatMovesRightAfterItsFirstLayout()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };
		var content = new Grid();

		await RunOnPageAsync(content, async _ =>
		{
			var snackbarView = await ShowSnackbarAsync("Not there yet", anchor);

			// Act
			content.Add(anchor);
			var anchorView = (View)anchor.Handler!.PlatformView!;
			var topAtTheFirstLayout = 0;
			anchorView.LayoutChange += (_, _) =>
			{
				if (topAtTheFirstLayout is 0)
				{
					topAtTheFirstLayout = GetTopOnScreen(anchorView);
					anchorView.Post(new Java.Lang.Runnable(() => anchorView.TranslationY = -100));
				}
			};

			// Assert
			await AssertEventually(() => topAtTheFirstLayout is not 0 && GetTopOnScreen(anchorView) < topAtTheFirstLayout, timeout: 10000, message: "The anchor did not move.");
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(anchorView) - GetMargin(snackbarView), "above its anchor");
		});
	}

	[Fact]
	public async Task SnackbarSlidesToTheKeyboardWhenTheWindowSlidesItsAnchorAway()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			var anchorView = (View)fieldAtTheTop.Handler!.PlatformView!;
			var snackbarView = await ShowSnackbarAsync("About the first field", fieldAtTheTop);
			var bottomAboveTheAnchor = GetTopOnScreen(anchorView) - GetMargin(snackbarView);
			await AssertEndsAtAsync(snackbarView, () => bottomAboveTheAnchor, "above its anchor");
			using var animations = SetAnimatorDurationScale(3);
			using var recorder = new DrawnFrameRecorder(snackbarView);

			// Act
			await ShowKeyboardAsync(fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: true);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetKeyboardTop(decorView) - GetMargin(snackbarView), "above the keyboard");
			AssertSlides(recorder, bottomAboveTheAnchor, GetBottomOnScreen(snackbarView));
			Assert.All(recorder.Frames, frame => Assert.True(frame.Top >= GetTopInset(decorView), $"A frame draws the snackbar from {frame.Top} px, over the status bar: {recorder}."));
		}, spaceAboveTheFieldAtTheTop: 160);
	}

	[Fact]
	public async Task SnackbarSlidesAwayFromARemovedAnchorWhenTheKeyboardCloses()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, _, decorView) =>
		{
			var anchor = new Label { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 150, 0, 0) };
			var grid = (Grid)fieldAtTheTop.Parent;
			grid.Add(anchor);
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			var snackbarView = await ShowSnackbarAsync("Its anchor goes away", anchor);
			var bottomAboveTheAnchor = GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView);
			var bottomAboveTheKeyboard = GetKeyboardTop(decorView) - GetMargin(snackbarView);
			await AssertEndsAtAsync(snackbarView, () => bottomAboveTheAnchor, "above its anchor");
			await WaitForTheWindowToSettleAsync(decorView);
			grid.Remove(anchor);
			using var animations = SetAnimatorDurationScale(3);
			using var recorder = new DrawnFrameRecorder(snackbarView);

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetBottomAboveTheNavigationBar(snackbarView), "above the navigation bar");
			AssertSlides(recorder, bottomAboveTheAnchor, bottomAboveTheKeyboard);
		});
	}

	// The error of a field that the keyboard would cover: Android slides the window up, and the snackbar goes with it
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(3)]
	public async Task SnackbarMovesWithItsFieldWhenTheWindowSlides(float animatorDurationScale)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (_, fieldAtTheBottom, decorView) =>
		{
			var fieldView = (View)fieldAtTheBottom.Handler!.PlatformView!;
			var snackbarView = await ShowSnackbarAsync("Enter a name.", fieldAtTheBottom);
			var margin = GetMargin(snackbarView);
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(fieldView) - margin, "above its field");
			using var animations = SetAnimatorDurationScale(animatorDurationScale);
			using var openingRecorder = new DrawnFrameRecorder(snackbarView, () => GetTopOnScreen(fieldView));

			// Act
			await ShowKeyboardAsync(fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: true);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(fieldView) - margin, "above its field");
			AssertStaysOffItsField(openingRecorder, margin);
			AssertMovesInOneDirection(openingRecorder, isUpwards: true);

			// Arrange
			openingRecorder.Dispose();
			using var closingRecorder = new DrawnFrameRecorder(snackbarView, () => GetTopOnScreen(fieldView));

			// Act
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");
			await AssertPanEndsAsync(decorView, isPanned: false);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen(fieldView) - margin, "above its field");
			AssertStaysOffItsField(closingRecorder, margin);
			AssertMovesInOneDirection(closingRecorder, isUpwards: false);
		});
	}

	// The window slides up faster than the keyboard: a snackbar that reads the slide one frame late would jump too high and come back
	[Fact]
	public async Task SnackbarWithoutAnAnchorDoesNotOvershootWhenTheWindowSlides()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (_, fieldAtTheBottom, decorView) =>
		{
			var snackbarView = await ShowSnackbarAsync("Saved");
			var margin = GetMargin(snackbarView);
			using var recorder = new DrawnFrameRecorder(snackbarView);

			// Act
			await ShowKeyboardAsync(fieldAtTheBottom, decorView);
			await AssertPanEndsAsync(decorView, isPanned: true);

			// Assert
			var finalBottom = GetKeyboardTop(decorView) - margin;
			await AssertEndsAtAsync(snackbarView, () => finalBottom, "above the keyboard");

			// A keyboard can open taller than it stays, before its suggestions replace its toolbar
			var highestBottom = Math.Min(finalBottom, recorder.Frames.Min(frame => frame.KeyboardTop) - margin);
			Assert.All(recorder.Frames, frame => Assert.True(frame.Bottom >= highestBottom - 1, $"A frame draws the snackbar higher than the keyboard ever was, at {highestBottom} px: {recorder}."));
		});
	}

	[Theory]
	[InlineData(SoftInput.AdjustPan)]
	[InlineData(SoftInput.AdjustResize)]
	public async Task SnackbarStaysAboveAKeyboardHeldHalfway(SoftInput softInputMode)
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Only Android 11 and later let an app hold the keyboard at a height.");
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(softInputMode, async (fieldAtTheTop, _, decorView) =>
		{
			// A long message also shows how much room the toolkit still keeps for the keyboard after it is let go
			var message = CreateMessage(200);
			var placeWithoutKeyboard = await MeasurePlaceWithoutAnAnchorAsync(message);
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			var snackbarView = await ShowSnackbarAsync(message);
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);

			// Skip.IfNot already reported an older version: the condition only tells the platform analyzer
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				// Act & Assert
				await AssertFollowsTheHeldKeyboardAsync(snackbarView, decorView, placeWithoutKeyboard.Bottom, placeWithoutKeyboard.Margin);
			}
		});
	}

	[Fact]
	public async Task SnackbarDoesNotGoDownWhenTheKeyboardOpensAgainWhileItCloses()
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Android 10 and earlier report a keyboard that opens again only once it is open.");
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, _, decorView) =>
		{
			var placeWithoutKeyboard = await MeasurePlaceWithoutAnAnchorAsync("Reopened keyboard");
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			var snackbarView = await ShowSnackbarAsync("Reopened keyboard");
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			var bottomAboveKeyboard = GetBottomOnScreen(snackbarView);
			var wayDown = placeWithoutKeyboard.Bottom - bottomAboveKeyboard;

			// A slower movement leaves the request to open the keyboard again time to arrive before the keyboard is gone
			using var slowAnimations = SetAnimatorDurationScale(5);
			using var recorder = new DrawnFrameRecorder(snackbarView);
			using var animationStarts = new KeyboardAnimationRecorder(decorView, recorder);

			// Act
			await RequestTheKeyboardToCloseAsync(fieldAtTheTop);
			await AssertEventually(() => GetBottomOnScreen(snackbarView) > bottomAboveKeyboard + (wayDown / 8), timeout: 10000, interval: 10, message: "The snackbar did not start to go down.");
			await ShowKeyboardAsync(fieldAtTheTop, decorView);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => bottomAboveKeyboard, "above the keyboard");
			await WaitForDrawnFramesAsync(snackbarView, 10);
			Assert.InRange(GetBottomOnScreen(snackbarView), bottomAboveKeyboard - 1, bottomAboveKeyboard + 1);

			// Android can close the keyboard all the way before the request arrives, and the snackbar follows it there. Once the keyboard is on its
			// way up again, the snackbar must not go down anymore: Android 16 reports that keyboard from hidden, whatever height it had
			Assert.True(animationStarts.FrameCounts.Count >= 2, "The keyboard did not open again with an animation.");
			var bottomsSinceTheReopening = recorder.Frames.Skip(animationStarts.FrameCounts[1] - 1).Select(frame => frame.Bottom).ToList();
			Assert.True(bottomsSinceTheReopening.Zip(bottomsSinceTheReopening.Skip(1)).All(pair => pair.Second <= pair.First + 1), $"The snackbar goes down while the keyboard opens again: {recorder}.");
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarSlidesInOneDirectionWithTheKeyboard(bool isFieldAtTheBottom)
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, fieldAtTheBottom, decorView) =>
		{
			var field = isFieldAtTheBottom ? fieldAtTheBottom : fieldAtTheTop;
			var snackbarView = await ShowSnackbarAsync("Slides");
			var bottomWithoutKeyboard = GetBottomOnScreen(snackbarView);
			using var animations = SetAnimatorDurationScale(3);

			// A busy emulator can draw no frame of a closing keyboard on its way, so the closing gets more than one chance to show that it slides
			const int maximumClosings = 3;
			for (var closing = 1; closing <= maximumClosings; closing++)
			{
				using var openingRecorder = new DrawnFrameRecorder(snackbarView);

				// Act
				await ShowKeyboardAsync(field, decorView);
				await AssertPanEndsAsync(decorView, isPanned: isFieldAtTheBottom);

				// Assert
				await AssertEndsAtAsync(snackbarView, () => GetKeyboardTop(decorView) - GetMargin(snackbarView), "above the keyboard");
				AssertMovesInOneDirection(openingRecorder, isUpwards: true);
				AssertSlides(openingRecorder, bottomWithoutKeyboard, GetBottomOnScreen(snackbarView));

				// Arrange
				var bottomAboveKeyboard = GetBottomOnScreen(snackbarView);
				openingRecorder.Dispose();
				using var closingRecorder = new DrawnFrameRecorder(snackbarView);

				// Act
				await RequestTheKeyboardToCloseAsync(field);

				// Assert
				await AssertEndsAtAsync(snackbarView, () => bottomWithoutKeyboard, "above the navigation bar");
				AssertMovesInOneDirection(closingRecorder, isUpwards: false);
				if (DrawsAPlaceOnTheWay(closingRecorder, bottomAboveKeyboard, bottomWithoutKeyboard))
				{
					return;
				}

				if (closing == maximumClosings)
				{
					AssertSlides(closingRecorder, bottomAboveKeyboard, bottomWithoutKeyboard);
				}
			}
		});
	}

	// .NET MAUI does not pass the keyboard's frames on to the snackbar of a modal page, which then makes a movement of its own
	[Fact]
	public async Task SnackbarOnAModalPageSlidesWithTheKeyboard()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();
		var field = new Entry { Text = "Field", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 100, 0, 0) };

		await RunOnModalPageAsync(new Grid { Children = { field } }, async decorView =>
		{
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(field);
			var snackbarView = await ShowSnackbarAsync("Slides");
			var bottomWithoutKeyboard = GetBottomOnScreen(snackbarView);
			using var animations = SetAnimatorDurationScale(3);
			using var recorder = new DrawnFrameRecorder(snackbarView);

			// Act
			await ShowKeyboardAsync(field, decorView);

			// Assert
			await AssertEndsAtAsync(snackbarView, () => GetKeyboardTop(decorView) - GetMargin(snackbarView), "above the keyboard");
			AssertMovesInOneDirection(recorder, isUpwards: true);
			AssertSlides(recorder, bottomWithoutKeyboard, GetBottomOnScreen(snackbarView));
		});
	}

	[Fact]
	public async Task LongMessageStaysBelowTheStatusBarWhileTheKeyboardMoves()
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, _, decorView) =>
		{
			var snackbarView = await ShowSnackbarAsync(CreateMessage(200));
			await AssertFillsTheFreeHeightAsync(snackbarView);
			var highestTop = GetTopInset(decorView) + GetMargin(snackbarView);
			using var animations = SetAnimatorDurationScale(3);
			using var recorder = new DrawnFrameRecorder(snackbarView);

			// Act
			await ShowKeyboardAsync(fieldAtTheTop, decorView);
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);
			await AssertFillsTheFreeHeightAsync(snackbarView);
			await RequestTheKeyboardToCloseAsync(fieldAtTheTop);
			await AssertEventually(() => GetKeyboardHeight(decorView) == 0, timeout: 10000, message: "The keyboard did not close.");
			await AssertFillsTheFreeHeightAsync(snackbarView);

			// Assert
			Assert.All(recorder.Frames, frame => Assert.True(frame.Top >= highestTop - 1, $"A frame draws the snackbar from {frame.Top} px, above {highestTop} px: {recorder}."));
		});
	}

	// Each change of the number of lines costs a layout pass and a canceled frame
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task LongMessageShownWhileTheKeyboardMovesIsLimitedOnce(bool isOpening)
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(30), "Android 10 and earlier report no animation of the keyboard.");
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		SetupBuilder();
		await PreparePlatformAsync();

		await RunWithFieldsAsync(SoftInput.AdjustPan, async (fieldAtTheTop, _, decorView) =>
		{
			const int maximumAttempts = 3;
			IReadOnlyList<int>? limits = null;

			// Act
			for (var attempt = 1; limits is null && attempt <= maximumAttempts; attempt++)
			{
				limits = await GetLineLimitsOfASnackbarShownWhileTheKeyboardMovesAsync(fieldAtTheTop, decorView, isOpening);
			}

			// Assert
			Assert.True(limits is not null, $"The keyboard had stopped before the message was limited, in each of {maximumAttempts} attempts.");
			Assert.True(limits.Distinct().Count() == 1, $"The number of lines changes while the keyboard moves: {string.Join(' ', limits)}.");
		});
	}

	[Fact]
	public async Task DisplaySnackbarExtensionForwardsTheVisualOptionsAndTheDurationToThePlatform()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			VisualElement? anchor = null;
			var options = new SnackbarOptions
			{
				TextColor = Color.FromRgb(10, 20, 200),
				ActionButtonTextColor = Color.FromRgb(30, 200, 40)
			};

			await anchor.DisplaySnackbar("Styled by the extension", () => { }, "Act", TimeSpan.FromMilliseconds(12345), options);
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(Color.FromRgb(10, 20, 200).ToPlatform().ToArgb(), AlertsAndroid.GetMessageView(layout).CurrentTextColor);
			Assert.Equal(Color.FromRgb(30, 200, 40).ToPlatform().ToArgb(), AlertsAndroid.GetActionView(layout).CurrentTextColor);
			Assert.Equal("Act", AlertsAndroid.GetActionView(layout).Text);
			Assert.Equal(12345, AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Duration);
		});
	}

	[Fact]
	public async Task PageAnchorIsIgnored()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();
		var page = new ContentPage { Content = new Label { Text = "Page anchor" } };

		await AttachAndRun(page, async handler =>
		{
			Assert.NotNull(handler.PlatformView);
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Page anchor");

			// Act
			var snackbarView = await ShowSnackbarAsync("Page anchor", page);

			// Assert
			await AssertStaysAtAsync(snackbarView, placeWithoutAnchor.Bottom);
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2994
	[Fact]
	public async Task SnackbarOnAModalPageHasTheBottomMarginOfASnackbarOnAPage()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			Skip.IfNot(GetNavigationBarHeight() > 0, "The device reports a navigation bar height of 0, so a margin that adds it cannot be told apart.");
			var mainPage = (Page)Application.Current!.Windows[0].Page!;

			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done", duration: TimeSpan.FromMilliseconds(100)).Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Content = new Label { Text = "Modal" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var host = new FrameLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(host);
			host.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the modal", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				Assert.Single(mainPage.Navigation.ModalStack);
				Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
			}
			finally
			{
				host.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(host);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/3009: before Android 11, a view that consumes the window insets hides them from the
	// views after it in the same parent, and the root view of .NET MAUI consumes them.
	[Fact]
	public async Task SnackbarStaysAboveTheNavigationBarWhenTheContentConsumesTheWindowInsets()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsAndroid.Activity.Window!;
			var content = new FrameLayout(AlertsAndroid.Activity);
			ViewCompat.SetOnApplyWindowInsetsListener(content, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(content, 0);
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			try
			{
				await AssertEventually(() => GetBottomOnScreen(AlertsAndroid.Content) == GetBottomOnScreen(window.DecorView), timeout: 10000, message: "The content was not laid out edge to edge.");
				Skip.IfNot(GetSystemBarsBottomInset(window.DecorView) > 0, "The device has no navigation bar at the bottom of the window.");

				// Act
				await Snackbar.Make("Above the navigation bar", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				await AssertIsAboveTheSystemBarsAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()), window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				AlertsAndroid.Content.RemoveView(content);
				RestoreTheWindow(window);
			}
		});
	}

	// In landscape, the navigation bar of a phone can be at its side.
	[Fact]
	public async Task SnackbarStaysBesideAndAboveTheNavigationBarWhenTheDeviceRotates()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = AlertsAndroid.Activity;
			var window = activity.Window!;
			var requestedOrientation = activity.RequestedOrientation;
			var wasPortrait = IsPortrait(window.DecorView);
			var content = new FrameLayout(activity);
			ViewCompat.SetOnApplyWindowInsetsListener(content, new ConsumingInsetsListener());
			AlertsAndroid.Content.AddView(content, 0);
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			activity.RequestedOrientation = ScreenOrientation.Portrait;
			try
			{
				await AssertEventually(() => IsPortrait(window.DecorView) && GetBottomOnScreen(AlertsAndroid.Content) == GetBottomOnScreen(window.DecorView), timeout: 10000, message: "The content was not laid out edge to edge in portrait.");
				await Snackbar.Make("Rotates", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertKeepsClearOfTheSystemBarsAsync(snackbarView, window.DecorView);

				// Act
				activity.RequestedOrientation = ScreenOrientation.Landscape;
				await AssertEventually(() => !IsPortrait(window.DecorView), timeout: 10000, message: "The window did not turn to landscape.");

				// Assert
				await AssertKeepsClearOfTheSystemBarsAsync(snackbarView, window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				AlertsAndroid.Content.RemoveView(content);
				RestoreTheWindow(window);

				// The tests after this one expect the window in the orientation it had
				activity.RequestedOrientation = requestedOrientation;
				await Wait(() => IsPortrait(window.DecorView) == wasPortrait, timeout: 10000);
			}
		});
	}

	// .NET MAUI shows a modal page in the window of a dialog, which it lays out edge to edge from Android 11 on only.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SnackbarOnAModalPageInADialogStaysAboveTheNavigationBar(bool decorFitsSystemWindows)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Modal in a dialog" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			ViewCompat.SetOnApplyWindowInsetsListener(modalView, new ConsumingInsetsListener());
			using var dialog = ShowFullScreenDialog(modalView, decorFitsSystemWindows);
			var decorView = dialog.Window!.DecorView;
			try
			{
				await AssertEventually(() => modalView.Height > 0, timeout: 10000, message: "The dialog was never laid out.");
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the dialog", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				await AssertIsAboveTheSystemBarsAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts(decorView)), decorView);
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// .NET MAUI raises Appearing before it opens the modal page. The runner has no .NET MAUI window, so the test opens the dialog itself
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarShownWhileAModalPageAppearsIsInTheWindowOfThatPage(bool isAnchored)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var window = Application.Current!.Windows[0];

			// .NET MAUI raises Loaded only for a view in a window that has a handler
			window.Handler = new StubApplicationHandler(MauiContext);
			var mainPage = (Page)window.Page!;
			var anchor = new Button { Text = "Anchor", HeightRequest = 44, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 300, 0, 0) };
			var modalPage = new ContentPage { Content = new Grid { Children = { anchor } } };
			var showTask = Task.CompletedTask;
			modalPage.Appearing += (_, _) => showTask = Snackbar.Make("Shown in OnAppearing", anchor: isAnchored ? anchor : null, duration: longDuration).Show();

			// Act
			await mainPage.Navigation.PushModalAsync(modalPage, false);
			var modalView = (View)modalPage.ToHandler(MauiContext).PlatformView!;
			using var dialog = ShowFullScreenDialog(modalView, decorFitsSystemWindows: false);
			try
			{
				await showTask;
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
				if (isAnchored)
				{
					await AssertEndsAtAsync(snackbarView, () => GetTopOnScreen((View)anchor.Handler!.PlatformView!) - GetMargin(snackbarView), "above its anchor");
				}
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task SnackbarLeavesWithItsModalPage()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Modal in a dialog" } };
			var modalView = (View)modalPage.ToHandler(MauiContext).PlatformView!;
			using var dialog = ShowFullScreenDialog(modalView, decorFitsSystemWindows: false);
			var dismissedCount = 0;
			Snackbar.Dismissed += CountDismissed;
			try
			{
				await AssertEventually(() => modalView.Height > 0, timeout: 10000, message: "The dialog was never laid out.");
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				await Snackbar.Make("Leaves with its page", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");
				Assert.Single(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));

				// Act
				dialog.Dismiss();

				// Assert
				await AssertEventually(() => dismissedCount > 0, timeout: 10000, message: "Dismissed was never raised.");
				await WaitForDrawnFramesAsync(AlertsAndroid.Content);
				Assert.Equal(1, dismissedCount);
				Assert.False(Snackbar.IsShown);
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
			}
			finally
			{
				Snackbar.Dismissed -= CountDismissed;
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				modalPage.Handler?.DisconnectHandler();
			}

			void CountDismissed(object? sender, EventArgs e) => dismissedCount++;
		});
	}

	// The modal page never opens here, so Show waits as long as it waits for one
	[Fact]
	public async Task ModalPageWithoutAPlatformViewIsTreatedLikeNoModalPage()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			await mainPage.Navigation.PushModalAsync(new ContentPage(), false);
			Assert.Single(mainPage.Navigation.ModalStack);
			Assert.Null(mainPage.Navigation.ModalStack[^1].Handler);

			await Snackbar.Make("Modal without a view", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
		});
	}

	[Fact]
	public async Task WindowWithoutAPageDisplaysTheSnackbarInTheActivityContent()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(null);

			await Snackbar.Make("No page", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(new[] { "No page" }, await GetVisibleMessagesAsync());
		});
	}

	[Fact]
	public async Task ShowWithoutAnApplicationThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			RememberApplicationToRestore();
			Application.Current = null;

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No application", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task ShowWithAnApplicationWithoutAHandlerThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(new ContentPage(), installHandler: false);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No handler", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
		});
	}

	[Fact]
	public async Task ShowWithoutAnyMauiWindowFallsBackToTheActivityContent()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(null, createWindow: false);

			await Snackbar.Make("No window", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(new[] { "No window" }, await GetVisibleMessagesAsync());
		});
	}

	[Fact]
	public async Task DisposeReleasesThePlatformSnackbarPeer()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new Snackbar { Text = "Dispose", Duration = longDuration };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var platformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());
			Assert.NotEqual(IntPtr.Zero, platformSnackbar.Handle);
			await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();

			snackbar.Dispose();

			Assert.Equal(IntPtr.Zero, platformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingManagedStateKeepsThePlatformSnackbarPeer()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new DisposableSnackbar { Text = "Finalizer path", Duration = longDuration };
			await snackbar.Show();
			var platformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());

			snackbar.CallDispose(false);

			Assert.NotEqual(IntPtr.Zero, platformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task SecondDisposeOfTheSameSnackbarDoesNotDisposeALaterPlatformSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The first snackbar was never shown.");
			await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();
			first.Dispose();
			await new Snackbar { Text = "Second", Duration = longDuration }.Show();
			var secondPlatformSnackbar = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar());

			first.Dispose();

			Assert.NotEqual(IntPtr.Zero, secondPlatformSnackbar.Handle);
		});
	}

	[Fact]
	public async Task DisposeKeepsTheActionOfTheSnackbarThatAnotherInstanceShows()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionCount = 0;
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The first snackbar was never shown.");
			await Snackbar.Make("Second", () => actionCount++, "Undo", longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown && AlertsAndroid.GetSnackbarLayouts() is [var layout] && AlertsAndroid.GetMessageView(layout).Text is "Second", timeout: 10000, message: "The second snackbar was never shown.");
			var actionView = AlertsAndroid.GetActionView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));

			// Act
			first.Dispose();
			Tap(actionView);

			// Assert
			await AssertEventually(() => actionCount == 1 && AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The action of the second snackbar did not run and dismiss it.");
		});
	}

	[Fact]
	public async Task DisposeKeepsDismissOfTheSnackbarThatAnotherInstanceShows()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var first = new Snackbar { Text = "First", Duration = longDuration };
			await first.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The first snackbar was never shown.");
			var second = new Snackbar { Text = "Second", Duration = longDuration, Action = () => { } };
			await second.Show();
			await AssertEventually(() => Snackbar.IsShown && AlertsAndroid.GetSnackbarLayouts() is [var layout] && AlertsAndroid.GetMessageView(layout).Text is "Second", timeout: 10000, message: "The second snackbar was never shown.");
			using var recorder = new SnackbarEventRecorder();

			// Act
			first.Dispose();
			await second.Dismiss().WaitAsync(dismissTimeout);

			// Assert
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && recorder.DismissedCount == 1 && !Snackbar.IsShown, timeout: 10000, message: "The second snackbar was not dismissed.");
		});
	}

	[Fact]
	public async Task SecondTapOnTheActionOfALeavingSnackbarDoesNotRunTheActionAgain()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var actionCount = 0;

			// A slow dismissal leaves the button on the screen for the second tap
			using var animations = SetAnimatorDurationScale(5);
			await Snackbar.Make("Tapped twice", () => actionCount++, "Undo", longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			var actionView = AlertsAndroid.GetActionView(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			Tap(actionView);
			await AssertEventually(() => actionCount == 1, timeout: 10000, interval: 10, message: "The first tap did not run the action.");

			// Act
			Tap(actionView);
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The snackbar did not go away.");

			// Assert
			Assert.Equal(1, actionCount);
		});
	}

	[Fact]
	public async Task DismissAfterTheShownSnackbarWasDisposedReturnsAtOnceAndItStillTimesOut()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var recorder = new SnackbarEventRecorder();
			var snackbar = new Snackbar { Text = "Disposed peer", Duration = TimeSpan.FromMilliseconds(800) };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			snackbar.Dispose();

			// Act
			var dismissTask = snackbar.Dismiss();

			// Assert
			Assert.True(dismissTask.IsCompleted, "A disposed Snackbar has nothing left to wait for.");
			await dismissTask;
			await AssertEventually(() => recorder.DismissedCount == 1 && !Snackbar.IsShown, timeout: 10000, message: "Dismissed was not raised once the snackbar timed out.");
		});
	}

	[Fact]
	public async Task SnackbarDoesNotLeakOnceAnotherSnackbarHasReplacedIt()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		WeakReference snackbarReference = null!, platformReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = new Snackbar { Text = "Leak", Action = () => { }, Duration = longDuration };
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			snackbarReference = new WeakReference(snackbar);
			platformReference = new WeakReference(GetPlatformSnackbar());
			await snackbar.Dismiss().WaitAsync(dismissTimeout);

			// The last snackbar stays referenced by the static platform snackbar, so show another one.
			await Snackbar.Make("Replacement", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The replacement was never shown.");
		});

		await AssertionExtensions.WaitForGC(snackbarReference, platformReference);
	}

	[Fact]
	public async Task ShowWithAHandlerWithoutAMauiContextThrowsBecauseTheFontManagerIsMissing()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			InstallTestApplication(new ContentPage(), installHandler: false).Handler = new StubApplicationHandler(null);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No context", duration: longDuration).Show());

			Assert.Equal("IFontManager Required", exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task ShowWithoutAFontManagerServiceThrowsFromTheServiceProvider()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var services = new ServiceCollection().BuildServiceProvider();
			InstallTestApplication(new ContentPage(), installHandler: false).Handler = new StubApplicationHandler(new DeviceTestMauiContext(services));

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Snackbar.Make("No service", duration: longDuration).Show());

			Assert.NotEqual("IFontManager Required", exception.Message);
			Assert.Contains(nameof(IFontManager), exception.Message);
			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
		});
	}

	[Fact]
	public async Task SnackbarOfAnAnchorWhosePlatformViewIsNotAViewIsShownAtTheBottom()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new StubView { Handler = new StubViewHandler(MauiContext) };
			Assert.NotNull(anchor.Handler.PlatformView);
			Assert.False(anchor.Handler.PlatformView is View);
			var placeWithoutAnchor = await MeasurePlaceWithoutAnAnchorAsync("Odd anchor");

			// Act
			await Snackbar.Make("Odd anchor", anchor: anchor, duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			// Assert
			await AssertStaysAtAsync(Assert.Single(AlertsAndroid.GetSnackbarLayouts()), placeWithoutAnchor.Bottom);
		});
	}

	[Fact]
	public async Task ModalPageWhosePlatformViewIsNotAViewIsTreatedLikeNoModalPage()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var baselineMargin = GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Handler = new StubViewHandler(MauiContext) };
			await mainPage.Navigation.PushModalAsync(modalPage, false);
			Assert.Single(mainPage.Navigation.ModalStack);
			Assert.False(mainPage.Navigation.ModalStack[^1].Handler!.PlatformView is View);

			await Snackbar.Make("Modal with a foreign handler", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			Assert.Equal(baselineMargin, GetBottomMargin(Assert.Single(AlertsAndroid.GetSnackbarLayouts())));
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2994. .NET MAUI puts a modal page in a CoordinatorLayout, where a snackbar can be swiped
	// away, and Material lifts such a snackbar above the area of the system gestures, which is higher than a gesture navigation bar.
	[Fact]
	public async Task SnackbarOnAModalPageInACoordinatorLayoutEndsWhereASnackbarOnAPageEnds()
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			await Snackbar.Make("Baseline", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The baseline snackbar was never shown.");
			var expectedBottom = GetBottomOnScreen(Assert.Single(AlertsAndroid.GetSnackbarLayouts()));
			await Snackbar.Make("Done").Dismiss();
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0, timeout: 10000, message: "The baseline snackbar did not go away.");

			var modalPage = new ContentPage { Content = new Label { Text = "Modal in a coordinator" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(AlertsAndroid.Activity);
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("Over the modal", duration: longDuration).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The modal snackbar was never shown.");

				// Assert
				var snackbarView = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				Assert.IsType<CoordinatorLayout.LayoutParams>(snackbarView.LayoutParameters);
				Assert.True(AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).IsGestureInsetBottomIgnored);
				Assert.Equal(expectedBottom, GetBottomOnScreen(snackbarView));
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// https://github.com/CommunityToolkit/Maui/issues/2638. A dialog stands in for the activity of another .NET MAUI window: its views have
	// another root view than those of the current activity.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SnackbarIsShownInTheWindowOfItsAnchor(bool isAnchoredToThePage)
	{
		// Arrange
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var button = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
			var page = new ContentPage { Content = new Grid { Children = { button } } };
			page.ToHandler(MauiContext);
			var pageView = (View)page.Handler!.PlatformView!;
			using var dialog = ShowFullScreenDialog(pageView, decorFitsSystemWindows: true);
			try
			{
				await AssertEventually(() => pageView.Height > 0, timeout: 10000, message: "The dialog was never laid out.");

				// Act
				await Snackbar.Make("In the window of the anchor", duration: longDuration, anchor: isAnchoredToThePage ? page : button).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				Assert.Single(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				page.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task ModalPageOfAnotherWindowDoesNotGetTheSnackbarOfAnAnchor()
	{
		// Arrange
		SetupBuilder();
		RememberApplicationToRestore();

		await InvokeOnMainThreadAsync(async () =>
		{
			var anchor = new Button { Text = "Anchor", WidthRequest = 120, HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
			var firstPage = new ContentPage();
			var secondPage = new ContentPage { Content = new Grid { Children = { anchor } } };
			var application = new MultiWindowApplication(firstPage, secondPage);
			((IApplication)application).CreateWindow(null);
			((IApplication)application).CreateWindow(null);
			application.Handler = new StubApplicationHandler(MauiContext);
			secondPage.ToHandler(MauiContext);
			var secondPageView = (View)secondPage.Handler!.PlatformView!;
			AlertsAndroid.Content.AddView(secondPageView);
			var modalPage = new ContentPage { Content = new Label { Text = "Modal of the first window" } };
			modalPage.ToHandler(MauiContext);
			using var dialog = ShowFullScreenDialog((View)modalPage.Handler!.PlatformView!, decorFitsSystemWindows: true);
			try
			{
				await firstPage.Navigation.PushModalAsync(modalPage, false);

				// Act
				await Snackbar.Make("In the second window", duration: longDuration, anchor: anchor).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				// Assert
				Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				Assert.Empty(AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView));
			}
			finally
			{
				await DismissTheSnackbarAndTheDialogAsync(dialog);
				AlertsAndroid.Content.RemoveView(secondPageView);
				modalPage.Handler?.DisconnectHandler();
				secondPage.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task ShowWithoutACurrentActivityThrowsBecauseThereIsNoParentView()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using (AlertsAndroid.WithoutCurrentActivity())
			{
				var exception = await Assert.ThrowsAsync<NotSupportedException>(() => Snackbar.Make("No activity", duration: longDuration).Show());

				Assert.Equal("Unable to retrieve Snackbar parent", exception.Message);
			}

			Assert.Empty(AlertsAndroid.GetSnackbarLayouts());
			Assert.False(Snackbar.IsShown);
		});
	}

	[Fact]
	public async Task CancellingTheTokenWhileDismissWaitsForTheAnimationThrowsOperationCanceled()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = Snackbar.Make("Waiting", duration: longDuration);
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			using var cancellationTokenSource = new CancellationTokenSource();

			var dismissTask = snackbar.Dismiss(cancellationTokenSource.Token);
			Assert.False(dismissTask.IsCompleted, "Dismiss completed before Material reported the dismissal.");

			// Cancel, not CancelAsync: CancelAsync runs the token's callbacks on the thread pool, and while it awaits them the UI thread can
			// finish Material's dismissal first (a loaded emulator did), so that Dismiss completes before it sees the cancellation.
			cancellationTokenSource.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dismissTask);
		});
	}

	[Fact]
	public async Task DismissFromAnotherInstanceReturnsAtOnceAndDismissesTheShownSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var recorder = new SnackbarEventRecorder();
			await Snackbar.Make("Shown", duration: longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var dismissTask = Snackbar.Make("Other instance").Dismiss();

			Assert.True(dismissTask.IsCompleted, "An instance that did not show the platform snackbar has nothing to wait for.");
			await dismissTask;
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && recorder.DismissedCount == 1 && !Snackbar.IsShown, timeout: 10000, message: "The shown snackbar was not dismissed.");
		});
	}

	[Fact]
	public async Task DisposeAfterTheSnackbarWasDismissedDoesNotThrow()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var snackbar = Snackbar.Make("Dismissed, then disposed", duration: longDuration);
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
			await snackbar.Dismiss().WaitAsync(dismissTimeout);
			await AssertEventually(() => !Snackbar.IsShown, timeout: 10000, message: "The snackbar was never dismissed.");

			var exception = Record.Exception(snackbar.Dispose);

			Assert.Null(exception);
		});
	}

	// An app whose theme is Material 3 (Theme.Material3.*) gets snackbars whose background Material builds as a MaterialShapeDrawable,
	// not as the GradientDrawable of the Material Components themes. Here the snackbar's parent is a CoordinatorLayout themed with
	// Theme.Material3.DayNight that hosts a modal page; under a Material 3 activity theme every snackbar's parent is themed so.
	[Fact]
	public async Task BackgroundColorIsRenderedUnderAMaterial3Theme()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Material 3" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(new ContextThemeWrapper(AlertsAndroid.Activity, Resource.Style.Theme_Material3_DayNight));
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				var options = new SnackbarOptions { BackgroundColor = Color.FromRgb(200, 10, 20), CornerRadius = new CornerRadius(8) };

				await Snackbar.Make("Material 3 parent", () => { }, "Act", longDuration, options).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				await AssertEventually(() => layout.Width > 0 && layout.Height > 0, timeout: 10000, message: "The snackbar was never laid out.");
				using var bitmap = AlertsAndroid.RenderBackground(layout);
				var expected = new Android.Graphics.Color(200, 10, 20).ToArgb();
				var actual = bitmap.GetPixel(bitmap.Width / 2, 6);
				Assert.True(expected == actual, $"The snackbar is drawn in #{actual:X8} instead of #{expected:X8}; its background is a {layout.Background?.Class.Name}.");
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// The setup is the one of BackgroundColorIsRenderedUnderAMaterial3Theme.
	[Fact]
	public async Task CornerRadiiAreAppliedToTheMatchingCornersUnderAMaterial3Theme()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = new Label { Text = "Material 3" } };
			modalPage.ToHandler(MauiContext);
			var modalView = (View)modalPage.Handler!.PlatformView!;
			var coordinator = new CoordinatorLayout(new ContextThemeWrapper(AlertsAndroid.Activity, Resource.Style.Theme_Material3_DayNight));
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				var options = new SnackbarOptions { CornerRadius = new CornerRadius(1, 2, 3, 4) };

				await Snackbar.Make("Material 3 corners", () => { }, "Act", longDuration, options).Show();
				await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

				var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
				var shapeAppearance = Assert.IsType<MaterialShapeDrawable>(layout.Background, exactMatch: false).ShapeAppearanceModel;

				// The sizes are absolute: the bounds that GetCornerSize takes do not change them.
				using var bounds = new Android.Graphics.RectF(0, 0, 1000, 1000);
				var density = AlertsAndroid.Density;
				AotSafeAssert.SequenceEqual(
					new[] { 1, 2, 4, 3 }.Select(radius => radius * density).ToArray(),
					new[] { shapeAppearance.TopLeftCornerSize, shapeAppearance.TopRightCornerSize, shapeAppearance.BottomRightCornerSize, shapeAppearance.BottomLeftCornerSize }.Select(cornerSize => cornerSize.GetCornerSize(bounds)).ToArray());
			}
			finally
			{
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
			}
		});
	}

	// Unlike Toast (and unlike iOS and Mac Catalyst), Snackbar can be shown from a background thread on Android: Material inflates and
	// styles views that are not attached yet, and its SnackbarManager attaches them on the main thread.
	[Fact]
	public async Task ShowOffTheUiThreadDisplaysTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await Task.Run(() => Snackbar.Make("Off the UI thread", duration: longDuration).Show());

		await InvokeOnMainThreadAsync(async () =>
		{
			await AssertEventually(() => Snackbar.IsShown && AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, message: "The snackbar shown from a background thread was never displayed.");
			Assert.Equal(new[] { "Off the UI thread" }, await GetVisibleMessagesAsync());
		});
	}

	// Material's SnackbarManager posts the dismissal to the main thread, and Dismiss waits for the callback that reports it.
	[Fact]
	public async Task DismissOffTheUiThreadDismissesTheSnackbar()
	{
		SetupBuilder();
		await PreparePlatformAsync();
		using var recorder = new SnackbarEventRecorder();
		var snackbar = Snackbar.Make("Dismissed off the UI thread", duration: longDuration);
		await InvokeOnMainThreadAsync(async () =>
		{
			await snackbar.Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");
		});

		await Task.Run(() => snackbar.Dismiss()).WaitAsync(dismissTimeout);

		await InvokeOnMainThreadAsync(async () =>
		{
			await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The snackbar dismissed from a background thread stayed on screen.");
			Assert.Equal(new[] { nameof(Snackbar.Shown), nameof(Snackbar.Dismissed) }, recorder.Sequence);
		});
	}

	[Fact]
	public async Task EmptyActionButtonTextHidesTheActionButton()
	{
		SetupBuilder();
		await PreparePlatformAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			await Snackbar.Make("No action text", () => { }, string.Empty, longDuration).Show();
			await AssertEventually(() => Snackbar.IsShown, timeout: 10000, message: "The snackbar was never shown.");

			var layout = Assert.Single(AlertsAndroid.GetSnackbarLayouts());
			Assert.Equal(ViewStates.Gone, AlertsAndroid.GetActionView(layout).Visibility);
			Assert.Equal("No action text", AlertsAndroid.GetMessageView(layout).Text);
		});
	}

	static Task<IReadOnlyList<string>> GetVisibleMessagesAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. AlertsAndroid.GetSnackbarLayouts().Select(layout => AlertsAndroid.GetMessageView(layout).Text ?? string.Empty)]);

	static Task<IReadOnlyList<string>> GetVisibleActionTextsAsync() =>
		Task.FromResult<IReadOnlyList<string>>([.. AlertsAndroid.GetSnackbarLayouts().Select(layout => AlertsAndroid.GetActionView(layout).Text ?? string.Empty)]);

	static Task<bool> ClickVisibleActionAsync()
	{
		var layout = AlertsAndroid.GetSnackbarLayouts().LastOrDefault();
		var clicked = layout is not null && AlertsAndroid.GetActionView(layout).PerformClick();
		return Task.FromResult(clicked);
	}

	// Disposing the Java peer of a snackbar that is still shown would leave it on screen for good, and in Material's SnackbarManager, which
	// would dismiss it into the next test (see AlertsAndroid.RemoveSnackbarsThatCannotBeDismissedAsync). The dismissed Material snackbar
	// stays the toolkit's platform snackbar, which Dispose then disposes. The tests that compare places call it between two snackbars.
	static async Task TakeTheSnackbarOffScreenBeforeItIsDisposedAsync()
	{
		AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).Dismiss();
		await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 0 && !Snackbar.IsShown, timeout: 10000, message: "The snackbar did not go away before it was disposed.");
	}

	// Material builds the snackbar's background as a GradientDrawable under a Material Components theme and as a MaterialShapeDrawable
	// under a Material 3 theme, which the Material 3 device-test leg gives every test.
	static float[] GetCornerRadii()
	{
		var background = AlertsAndroid.GetNativeSnackbar(GetPlatformSnackbar()).View.Background;

		return background switch
		{
			GradientDrawable gradientDrawable => gradientDrawable.GetCornerRadii() ?? throw new InvalidOperationException("The snackbar background has no corner radii."),
			MaterialShapeDrawable materialShapeDrawable => GetCornerRadii(materialShapeDrawable.ShapeAppearanceModel),
			_ => throw new InvalidOperationException($"The snackbar background is a {background?.Class.Name}, which has no corner radii.")
		};
	}

	// In the order of GradientDrawable.GetCornerRadii: an x and a y radius for the top left, top right, bottom right and bottom left corners.
	static float[] GetCornerRadii(ShapeAppearanceModel shapeAppearance)
	{
		// The sizes are absolute: the bounds that GetCornerSize takes do not change them.
		using var bounds = new Android.Graphics.RectF(0, 0, 1000, 1000);
		var topLeft = shapeAppearance.TopLeftCornerSize.GetCornerSize(bounds);
		var topRight = shapeAppearance.TopRightCornerSize.GetCornerSize(bounds);
		var bottomRight = shapeAppearance.BottomRightCornerSize.GetCornerSize(bounds);
		var bottomLeft = shapeAppearance.BottomLeftCornerSize.GetCornerSize(bounds);

		return [topLeft, topLeft, topRight, topRight, bottomRight, bottomRight, bottomLeft, bottomLeft];
	}

	static int GetBottomMargin(View snackbarView) => Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).BottomMargin;

	static int GetTopOnScreen(View view)
	{
		var location = new int[2];
		view.GetLocationOnScreen(location);
		return location[1];
	}

	static int GetBottomOnScreen(View view) => GetTopOnScreen(view) + view.Height;

	static int GetSystemBarsBottomInset(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars())?.Bottom ?? 0;

	// The toolkit changes no margin of the snackbar, and Material gives it the same margin on every side before it adds the window insets.
	static async Task AssertIsAboveTheSystemBarsAsync(View snackbarView, View decorView)
	{
		var materialMargin = Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;
		var expectedGap = GetSystemBarsBottomInset(decorView) + materialMargin;

		var isAboveTheSystemBars = await Wait(() => GetBottomOnScreen(decorView) - GetBottomOnScreen(snackbarView) == expectedGap, timeout: 5000);

		Assert.True(isAboveTheSystemBars, $"The snackbar ends {GetBottomOnScreen(decorView) - GetBottomOnScreen(snackbarView)} px above the bottom of the window instead of {expectedGap} px (system bars {GetSystemBarsBottomInset(decorView)} px, margin {materialMargin} px).");
	}

	static Android.App.Dialog ShowFullScreenDialog(View view, bool decorFitsSystemWindows)
	{
		var dialog = new Android.App.Dialog(AlertsAndroid.Activity, Resource.Style.Maui_MainTheme_NoActionBar);
		dialog.SetContentView(view);
		dialog.Show();
		dialog.Window!.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
		WindowCompat.SetDecorFitsSystemWindows(dialog.Window, decorFitsSystemWindows);

		return dialog;
	}

	// The clean-up of the base class only looks for snackbars in the window of the activity.
	static async Task DismissTheSnackbarAndTheDialogAsync(Android.App.Dialog dialog)
	{
		(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
		await Wait(() => AlertsAndroid.GetSnackbarLayouts(dialog.Window!.DecorView).Count == 0, timeout: 10000);
		dialog.Dismiss();
	}

	static string CreateMessage(int lineCount) => string.Join('\n', Enumerable.Range(1, lineCount).Select(line => $"Line {line}"));

	static bool IsEllipsized(TextView textView) => textView.Layout is Android.Text.Layout layout && layout.GetEllipsisCount(layout.LineCount - 1) > 0;

	// The free height ends below the system bars and the display cutout at the top of the screen, with Material's margin in between. Less than
	// one line of it stays free, because the message has whole lines only.
	static async Task AssertFillsTheFreeHeightAsync(View snackbarView)
	{
		var message = AlertsAndroid.GetMessageView(snackbarView);
		var decorView = AlertsAndroid.Activity.Window!.DecorView;
		var highestTop = GetTopOnScreen(decorView) + GetTopInset(decorView) + Assert.IsType<ViewGroup.MarginLayoutParams>(snackbarView.LayoutParameters, exactMatch: false).TopMargin;

		var fillsTheFreeHeight = await Wait(() => IsEllipsized(message) && GetTopOnScreen(snackbarView) >= highestTop && GetTopOnScreen(snackbarView) < highestTop + (1.5 * message.LineHeight), timeout: 10000);

		Assert.True(fillsTheFreeHeight, $"The snackbar starts at {GetTopOnScreen(snackbarView)} px, where {highestTop} px is the highest place, its message has {message.LineCount} lines of {message.LineHeight} px and is {(IsEllipsized(message) ? string.Empty : "not ")}ellipsized.");
		Assert.True(message.Layout is Android.Text.Layout layout && layout.Height <= message.Height - message.CompoundPaddingTop - message.CompoundPaddingBottom, "The last line of the message is cut off.");
	}

	static int GetTopInset(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())?.Top ?? 0;

	// Android 11 and 12 can lose the request for a keyboard that comes right after another test hid it, and Android 16 can accept one that it then
	// never draws. Android cancels a new request while the first one is pending, so the keyboard is hidden before it is asked for again
	static async Task ShowKeyboardAsync(Entry field, View decorView)
	{
		const int maximumRequests = 5;

		await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(decorView);

		for (var request = 1; request <= maximumRequests; request++)
		{
			if (request > 1)
			{
				await SoftKeyboardHelpers.HideAsync();
			}

			Assert.True(await SoftKeyboardHelpers.TryShowAsync(field), "The keyboard could not be shown.");

			// A keyboard that starts for the first time can report the height of the navigation bar only, before it has its keys. A busy device
			// gets longer with each request, so that the next one does not hide a keyboard that is only slow
			if (await Wait(() => GetKeyboardHeight(decorView) > GetSystemBarsBottomInset(decorView), timeout: 2000 * request))
			{
				return;
			}
		}

		Assert.Fail($"The keyboard did not open after {maximumRequests} requests: {SoftKeyboardHelpers.Describe()}.");
	}

	// Android refuses the request while an input method that starts for the first time still connects to the field
	static async Task RequestTheKeyboardToCloseAsync(Entry field)
	{
		const int timeoutInMilliseconds = 5000;
		const int pollIntervalInMilliseconds = 100;
		var stopwatch = Stopwatch.StartNew();

		while (!await field.HideKeyboardAsync())
		{
			Assert.True(stopwatch.ElapsedMilliseconds < timeoutInMilliseconds, $"The keyboard was not asked to close: {SoftKeyboardHelpers.Describe()}.");
			await Task.Delay(pollIntervalInMilliseconds);
		}
	}

	// Null when the keyboard stopped before the message was limited, as on a busy emulator: that says nothing about the snackbar
	static async Task<IReadOnlyList<int>?> GetLineLimitsOfASnackbarShownWhileTheKeyboardMovesAsync(Entry field, View decorView, bool isOpening)
	{
		// Android 17 reports no end height during the first animation of a keyboard, so the watched one is not the first
		await ShowKeyboardAsync(field, decorView);
		if (isOpening)
		{
			Assert.True(await SoftKeyboardHelpers.HideAsync(), "The keyboard did not close.");
		}

		// The end of the animation that just ran must not count for the one that follows
		await WaitForTheWindowToSettleAsync(decorView);
		using var animations = SetAnimatorDurationScale(5);
		using var keyboardAnimation = new KeyboardAnimationRecorder(decorView);
		if (isOpening)
		{
			await ShowKeyboardAsync(field, decorView);
		}
		else
		{
			await RequestTheKeyboardToCloseAsync(field);
		}

		await AssertEventually(() => keyboardAnimation.StartCount > 0, timeout: 10000, interval: 10, message: "The keyboard did not start to move.");
		using var lineLimits = new MessageLineLimitRecorder(decorView, () => keyboardAnimation.EndCount is 0);

		var snackbar = Snackbar.Make(CreateMessage(200), duration: longDuration);
		await snackbar.Show();
		await AssertEventually(() => AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, interval: 10, message: "The snackbar did not join the window.");
		await AssertEventually(() => keyboardAnimation.EndCount > 0, timeout: 20000, message: "The keyboard did not stop.");

		List<int> limits = [.. lineLimits.Limits.SkipWhile(static limit => limit == int.MaxValue)];
		if (limits.Count is 0)
		{
			await snackbar.Dismiss();
			return null;
		}

		return limits;
	}

	// Android pans the window frame by frame. The location of the window's root view includes the pan.
	static async Task AssertPanEndsAsync(View decorView, bool isPanned)
	{
		const int steadyPollsBeforeThePanHasEnded = 5;
		var steadyPolls = 0;
		var previousPan = GetPan();

		var hasEnded = await Wait(() =>
		{
			var pan = GetPan();
			steadyPolls = pan == previousPan && pan > 0 == isPanned ? steadyPolls + 1 : 0;
			previousPan = pan;

			return steadyPolls >= steadyPollsBeforeThePanHasEnded;
		}, timeout: 10000);

		Assert.True(hasEnded, $"The window is panned by {GetPan()} px, but it should {(isPanned ? string.Empty : "not ")}be panned: {SoftKeyboardHelpers.Describe()}.");

		int GetPan()
		{
			var location = new int[2];
			decorView.GetLocationInWindow(location);

			return -location[1];
		}
	}

	static int GetKeyboardHeight(View decorView) => ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;

	// The visible display frame comes from the window manager, not from the window insets that the toolkit reads.
	static async Task AssertEndsAboveTheKeyboardAsync(View snackbarView, View decorView)
	{
		var endsAboveTheKeyboard = await Wait(() => GetGap() is >= 0 and var gap && gap < 2 * GetMaterialMargin(), timeout: 10000);

		Assert.True(endsAboveTheKeyboard, $"The snackbar ends {GetGap()} px above the keyboard: {SoftKeyboardHelpers.Describe()}.");

		int GetGap()
		{
			using var visibleFrame = new Android.Graphics.Rect();
			decorView.GetWindowVisibleDisplayFrame(visibleFrame);

			return visibleFrame.Bottom - GetBottomOnScreen(snackbarView);
		}

		int GetMaterialMargin() => Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;
	}

	static bool IsPortrait(View decorView) => decorView.Height > decorView.Width;

	// Material gives the snackbar the same margin on every side before it adds the window insets, a display cutout at the side included.
	static async Task AssertKeepsClearOfTheSystemBarsAsync(View snackbarView, View decorView)
	{
		var materialMargin = Assert.IsType<FrameLayout.LayoutParams>(snackbarView.LayoutParameters).TopMargin;

		var keepsClear = await Wait(() => GetGaps() == GetExpectedGaps(), timeout: 10000);

		Assert.True(keepsClear, $"The gaps between the snackbar and the window (left, right, bottom) are {GetGaps()} px instead of {GetExpectedGaps()} px.");

		(int Left, int Right, int Bottom) GetGaps()
		{
			var location = new int[2];
			snackbarView.GetLocationInWindow(location);

			return (location[0], decorView.Width - location[0] - snackbarView.Width, decorView.Height - location[1] - snackbarView.Height);
		}

		(int Left, int Right, int Bottom) GetExpectedGaps()
		{
			var insets = ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout());

			return ((insets?.Left ?? 0) + materialMargin, (insets?.Right ?? 0) + materialMargin, (insets?.Bottom ?? 0) + materialMargin);
		}
	}

	static int GetNavigationBarHeight()
	{
		var resources = AlertsAndroid.Activity.Resources!;
		var identifier = resources.GetIdentifier("navigation_bar_height", "dimen", "android");
		return identifier > 0 ? resources.GetDimensionPixelSize(identifier) : 0;
	}

	// Material gives the snackbar the same margin on every side before it adds the window insets
	static int GetMargin(View snackbarView) => Assert.IsType<ViewGroup.MarginLayoutParams>(snackbarView.LayoutParameters, exactMatch: false).TopMargin;

	// Where the keyboard starts on the screen, also while the window is panned for it
	static int GetKeyboardTop(View decorView) => decorView.Height - GetKeyboardHeight(decorView);

	static int GetBottomAboveTheNavigationBar(View snackbarView)
	{
		var decorView = snackbarView.RootView!;

		return decorView.Height - GetSystemBarsBottomInset(decorView) - GetMargin(snackbarView);
	}

	static async Task<View> ShowSnackbarAsync(string message, VisualElement? anchor = null)
	{
		await Snackbar.Make(message, duration: longDuration, anchor: anchor).Show();
		await AssertEventually(() => Snackbar.IsShown && AlertsAndroid.GetSnackbarLayouts().Count == 1, timeout: 10000, message: "The snackbar was never shown.");

		var snackbarView = AlertsAndroid.GetSnackbarLayouts()[0];
		await WaitForDrawnFramesAsync(snackbarView);

		return snackbarView;
	}

	static async Task<(int Top, int Bottom, int Margin)> MeasurePlaceWithoutAnAnchorAsync(string message)
	{
		var snackbarView = await ShowSnackbarAsync(message);
		var place = (GetTopOnScreen(snackbarView), GetBottomOnScreen(snackbarView), GetMargin(snackbarView));
		await TakeTheSnackbarOffScreenBeforeItIsDisposedAsync();

		return place;
	}

	static async Task WaitForDrawnFramesAsync(View view, int frameCount = 2)
	{
		for (var frame = 0; frame < frameCount; frame++)
		{
			var frameSource = new TaskCompletionSource();
			view.Invalidate();
			view.PostOnAnimation(new Java.Lang.Runnable(() => frameSource.TrySetResult()));
			await frameSource.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}
	}

	// The toolkit reads the anchor again for half a second after the keyboard or the slide of the window changes
	static async Task WaitForTheWindowToSettleAsync(View decorView)
	{
		var location = new int[2];
		var unchanged = System.Diagnostics.Stopwatch.StartNew();
		var previous = (KeyboardTop: 0, Top: 0);

		await AssertEventually(() =>
		{
			decorView.GetLocationInWindow(location);
			var current = (KeyboardTop: GetKeyboardTop(decorView), Top: location[1]);
			if (current != previous)
			{
				previous = current;
				unchanged.Restart();
			}

			return unchanged.ElapsedMilliseconds > 1000;
		}, timeout: 10000, message: "The window never settled.");
	}

	static async Task AssertEndsAtAsync(View snackbarView, Func<int> getExpectedBottom, string placeName)
	{
		var isThere = await Wait(() => Math.Abs(GetBottomOnScreen(snackbarView) - getExpectedBottom()) <= 1, timeout: 10000);

		Assert.True(isThere, $"The snackbar ends at {GetBottomOnScreen(snackbarView)} px instead of {getExpectedBottom()} px, {placeName}.");
	}

	// After frames that were drawn since the change that must not move the snackbar
	static async Task AssertStaysAtAsync(View snackbarView, int expectedBottom)
	{
		await WaitForDrawnFramesAsync(snackbarView);

		Assert.InRange(GetBottomOnScreen(snackbarView), expectedBottom - 1, expectedBottom + 1);
	}

	static void AssertStaysOffItsField(DrawnFrameRecorder recorder, int margin) =>
		Assert.All(recorder.Frames, frame => Assert.True(frame.Bottom <= frame.AnchorTop - margin + 1, $"A frame draws the snackbar down to {frame.Bottom} px, over its field at {frame.AnchorTop} px: {recorder}."));

	static void AssertMovesInOneDirection(DrawnFrameRecorder recorder, bool isUpwards)
	{
		// On its way up the snackbar comes back down as far as a keyboard does that opens taller than it stays, and as far as the window does:
		// Android can slide it back down before it has heard of the keyboard
		var stepBack = isUpwards && recorder.Frames.Count > 0 ? recorder.Frames[^1].KeyboardTop - recorder.Frames.Min(frame => frame.KeyboardTop) : 0;
		var furthest = int.MinValue;
		var largestSlide = 0;

		foreach (var frame in recorder.Frames)
		{
			var bottom = isUpwards ? -frame.Bottom : frame.Bottom;
			largestSlide = Math.Max(largestSlide, frame.WindowSlide);
			var slideBack = isUpwards ? largestSlide - frame.WindowSlide : 0;

			Assert.True(furthest == int.MinValue || bottom >= furthest - stepBack - slideBack - 1, $"The snackbar turns around on its way {(isUpwards ? "up" : "down")}: {recorder}.");
			furthest = Math.Max(furthest, bottom);
		}
	}

	// A jump draws no frame on the way. A busy emulator drops some of the frames of a slide
	static void AssertSlides(DrawnFrameRecorder recorder, int startBottom, int endBottom) =>
		Assert.True(DrawsAPlaceOnTheWay(recorder, startBottom, endBottom), $"The snackbar jumps from {startBottom} to {endBottom} px: {recorder}.");

	static bool DrawsAPlaceOnTheWay(DrawnFrameRecorder recorder, int startBottom, int endBottom) =>
		recorder.Frames.Any(frame => frame.Bottom > Math.Min(startBottom, endBottom) + 1 && frame.Bottom < Math.Max(startBottom, endBottom) - 1);

	static DisposeAction SetAnimatorDurationScale(float scale)
	{
		var previousScale = AnimatorDurationScale.Get();
		var error = AnimatorDurationScale.TrySet(scale);
		Skip.If(error is not null, error ?? string.Empty);

		return new DisposeAction(() => AnimatorDurationScale.TrySet(previousScale));
	}

	// Also lets the keyboard go in both directions, as a back gesture does that is cancelled or completed
	[System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
	static async Task AssertFollowsTheHeldKeyboardAsync(View snackbarView, View decorView, int bottomWithoutKeyboard, int margin)
	{
		var controller = await TakeControlOfTheKeyboardAsync(decorView);
		try
		{
			foreach (var fraction in (float[])[0.75f, 0.5f, 0.25f])
			{
				await AssertFollowsTheKeyboardHeldAtAsync(controller, fraction);
			}

			controller.Finish(true);
			await AssertEndsAboveTheKeyboardAsync(snackbarView, decorView);

			controller = await TakeControlOfTheKeyboardAsync(decorView);
			await AssertFollowsTheKeyboardHeldAtAsync(controller, 0.5f);
			controller.Finish(false);
			await AssertEndsAtAsync(snackbarView, () => bottomWithoutKeyboard, "above the navigation bar");
			await AssertFillsTheFreeHeightAsync(snackbarView);
		}
		finally
		{
			if (!controller.IsFinished && !controller.IsCancelled)
			{
				controller.Finish(true);
			}
		}

		async Task AssertFollowsTheKeyboardHeldAtAsync(Android.Views.IWindowInsetsAnimationController heldKeyboard, float fraction)
		{
			var keyboardHeight = (int)(heldKeyboard.ShownStateInsets.Bottom * fraction);
			heldKeyboard.SetInsetsAndAlpha(Android.Graphics.Insets.Of(0, 0, 0, keyboardHeight), 1, fraction);
			var expectedBottom = Math.Min(bottomWithoutKeyboard, decorView.Height - keyboardHeight - margin);

			var isThere = await Wait(() => Math.Abs(GetBottomOnScreen(snackbarView) - expectedBottom) <= 3, timeout: 10000);
			Assert.True(isThere, $"With the keyboard held at {keyboardHeight} px, the snackbar ends at {GetBottomOnScreen(snackbarView)} px instead of {expectedBottom} px.");
		}
	}

	[System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
	static async Task<Android.Views.IWindowInsetsAnimationController> TakeControlOfTheKeyboardAsync(View decorView)
	{
		var holder = new KeyboardHolder();
		decorView.WindowInsetsController!.ControlWindowInsetsAnimation(Android.Views.WindowInsets.Type.Ime(), -1, null, null, holder);

		return await holder.ReadySource.Task.WaitAsync(TimeSpan.FromSeconds(10));
	}

	// The status bar tests need the runner's window as it was. From Android 11 on it stays edge to edge: a keyboard that moves in a window that
	// fits the system windows can stop Android's reports of the keyboard's frames for every later test
	static void RestoreTheWindow(Android.Views.Window window) => WindowCompat.SetDecorFitsSystemWindows(window, !OperatingSystem.IsAndroidVersionAtLeast(30));

	// PerformClick also runs the listener of a view that is not clickable, so the tap goes through the window as a finger's does
	static void Tap(View view)
	{
		var location = new int[2];
		view.GetLocationInWindow(location);
		var downTime = Android.OS.SystemClock.UptimeMillis();

		foreach (var action in (MotionEventActions[])[MotionEventActions.Down, MotionEventActions.Up])
		{
			using var motionEvent = MotionEvent.Obtain(downTime, downTime, action, location[0] + (view.Width / 2f), location[1] + (view.Height / 2f), 0)!;
			view.RootView!.DispatchTouchEvent(motionEvent);
		}
	}

	// The default swipe direction of a snackbar is from the start of the layout to its end
	static void SwipeAway(View snackbarView)
	{
		const int moveCount = 10;
		const int millisecondsBetweenEvents = 16;

		var rootView = snackbarView.RootView!;
		var location = new int[2];
		snackbarView.GetLocationInWindow(location);
		var y = location[1] + (snackbarView.Height / 2f);
		var startX = location[0] + (snackbarView.Width * 0.1f);
		var distance = snackbarView.Width * 0.8f;
		var downTime = Android.OS.SystemClock.UptimeMillis();

		Dispatch(MotionEventActions.Down, 0);
		for (var move = 1; move <= moveCount; move++)
		{
			Dispatch(MotionEventActions.Move, move);
		}

		Dispatch(MotionEventActions.Up, moveCount);

		void Dispatch(MotionEventActions action, int move)
		{
			using var motionEvent = MotionEvent.Obtain(downTime, downTime + (move * millisecondsBetweenEvents), action, startX + (distance * move / moveCount), y, 0)!;
			rootView.DispatchTouchEvent(motionEvent);
		}
	}

	static (ScrollView ScrollView, BoxView SpaceAbove) CreateScrollingContent(Microsoft.Maui.Controls.View view, double spaceAbove)
	{
		var space = new BoxView { HeightRequest = spaceAbove };

		return (new ScrollView { Content = new VerticalStackLayout { Children = { space, view, new BoxView { HeightRequest = 2000 } } } }, space);
	}

	// A page at the size of the window, laid out edge to edge as .NET MAUI does
	async Task RunOnPageAsync(Microsoft.Maui.Controls.View content, Func<View, Task> runTest, SoftInput softInputMode = SoftInput.AdjustPan)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsAndroid.Activity.Window!;
			var previousSoftInputMode = window.Attributes!.SoftInputMode;
			var page = new ContentPage { Content = content };
			var pageView = (View)page.ToHandler(MauiContext).PlatformView!;
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			window.SetSoftInputMode(softInputMode);
			AlertsAndroid.Content.AddView(pageView, 0);
			try
			{
				await AssertEventually(() => pageView.Height > 0, timeout: 10000, message: "The page was never laid out.");
				await runTest(window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				await SoftKeyboardHelpers.HideAsync();
				AlertsAndroid.Content.RemoveView(pageView);
				page.Handler?.DisconnectHandler();
				window.SetSoftInputMode(previousSoftInputMode);
				RestoreTheWindow(window);
			}
		});
	}

	// .NET MAUI puts a modal page in a CoordinatorLayout
	async Task RunOnModalPageAsync(Microsoft.Maui.Controls.View content, Func<View, Task> runTest)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var window = AlertsAndroid.Activity.Window!;
			var previousSoftInputMode = window.Attributes!.SoftInputMode;
			var mainPage = (Page)Application.Current!.Windows[0].Page!;
			var modalPage = new ContentPage { Content = content };
			var modalView = (View)modalPage.ToHandler(MauiContext).PlatformView!;
			var coordinator = new CoordinatorLayout(AlertsAndroid.Activity);
			WindowCompat.SetDecorFitsSystemWindows(window, false);
			window.SetSoftInputMode(SoftInput.AdjustPan);
			AlertsAndroid.Content.AddView(coordinator);
			coordinator.AddView(modalView);
			try
			{
				await mainPage.Navigation.PushModalAsync(modalPage, false);
				await AssertEventually(() => modalView.Height > 0, timeout: 10000, message: "The modal page was never laid out.");
				await runTest(window.DecorView);
			}
			finally
			{
				(GetPlatformSnackbar() as MaterialSnackbar)?.Dismiss();
				await SoftKeyboardHelpers.HideAsync();
				coordinator.RemoveAllViews();
				AlertsAndroid.Content.RemoveView(coordinator);
				modalPage.Handler?.DisconnectHandler();
				window.SetSoftInputMode(previousSoftInputMode);
				RestoreTheWindow(window);
			}
		});
	}

	// A page with a field near its top and one at its bottom
	Task RunWithFieldsAsync(SoftInput softInputMode, Func<Entry, Entry, View, Task> runTest, double spaceAboveTheFieldAtTheTop = 60)
	{
		var fieldAtTheTop = new Entry { Text = "Top", HeightRequest = 44, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Start };
		var fieldAtTheBottom = new Entry { Text = "Bottom", HeightRequest = 44, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.End };
		var content = new Grid { Padding = new Thickness(0, spaceAboveTheFieldAtTheTop, 0, 60), Children = { fieldAtTheTop, fieldAtTheBottom } };

		return RunOnPageAsync(content, decorView =>
		{
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(fieldAtTheTop);
			SoftKeyboardHelpers.KeepFocusFromShowingTheKeyboard(fieldAtTheBottom);

			return runTest(fieldAtTheTop, fieldAtTheBottom, decorView);
		}, softInputMode);
	}

	// Where the frames of the window draw the snackbar. Create it once the snackbar is shown: it then reads after the toolkit moved it
	sealed class DrawnFrameRecorder : Java.Lang.Object, ViewTreeObserver.IOnDrawListener
	{
		readonly View snackbarView;
		readonly Func<int>? getAnchorTop;
		readonly ViewTreeObserver viewTreeObserver;
		readonly List<(int Top, int Bottom, int AnchorTop, int KeyboardTop, int WindowSlide)> frames = [];

		bool isDisposed;

		public DrawnFrameRecorder(View snackbarView, Func<int>? getAnchorTop = null)
		{
			this.snackbarView = snackbarView;
			this.getAnchorTop = getAnchorTop;

			// A view that left the window returns another observer, and a disposed listener that stays with this one overflows the stack
			viewTreeObserver = snackbarView.ViewTreeObserver!;
			viewTreeObserver.AddOnDrawListener(this);
		}

		public IReadOnlyList<(int Top, int Bottom, int AnchorTop, int KeyboardTop, int WindowSlide)> Frames => frames;

		public void OnDraw()
		{
			var rootView = snackbarView.RootView!;
			var rootLocation = new int[2];
			rootView.GetLocationInWindow(rootLocation);

			frames.Add((GetTopOnScreen(snackbarView), GetBottomOnScreen(snackbarView), getAnchorTop?.Invoke() ?? 0, GetKeyboardTop(rootView), -rootLocation[1]));
		}

		public override string ToString() => getAnchorTop is null
			? $"the bottom and the slide of the window in each frame, in px: {string.Join(' ', frames.Select(frame => $"{frame.Bottom}/{frame.WindowSlide}"))}"
			: $"the bottom and the top of the field in each frame, in px: {string.Join(' ', frames.Select(frame => $"{frame.Bottom}/{frame.AnchorTop}"))}";

		protected override void Dispose(bool disposing)
		{
			if (disposing && !isDisposed)
			{
				isDisposed = true;
				if (viewTreeObserver.IsAlive)
				{
					viewTreeObserver.RemoveOnDrawListener(this);
				}
			}

			base.Dispose(disposing);
		}
	}

	// The maximum number of lines of the message in each frame, read before the toolkit changes it for the next one
	sealed class MessageLineLimitRecorder : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
	{
		readonly ViewTreeObserver viewTreeObserver;
		readonly Func<bool> shouldRecord;
		readonly List<int> limits = [];

		bool isDisposed;

		public MessageLineLimitRecorder(View decorView, Func<bool> shouldRecord)
		{
			this.shouldRecord = shouldRecord;
			viewTreeObserver = decorView.ViewTreeObserver!;
			viewTreeObserver.AddOnPreDrawListener(this);
		}

		public IReadOnlyList<int> Limits => limits;

		public bool OnPreDraw()
		{
			if (shouldRecord() && AlertsAndroid.GetSnackbarLayouts() is [var snackbarView] && snackbarView.Height > 0)
			{
				limits.Add(AlertsAndroid.GetMessageView(snackbarView).MaxLines);
			}

			return true;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && !isDisposed)
			{
				isDisposed = true;
				if (viewTreeObserver.IsAlive)
				{
					viewTreeObserver.RemoveOnPreDrawListener(this);
				}
			}

			base.Dispose(disposing);
		}
	}

	// The animations of the keyboard. A callback of the decor view, above the snackbar, which leaves the snackbar its own
	sealed class KeyboardAnimationRecorder : WindowInsetsAnimationCompat.Callback
	{
		readonly View decorView;
		readonly DrawnFrameRecorder? frameRecorder;
		readonly List<int> frameCounts = [];

		public KeyboardAnimationRecorder(View decorView, DrawnFrameRecorder? frameRecorder = null) : base(DispatchModeContinueOnSubtree)
		{
			this.decorView = decorView;
			this.frameRecorder = frameRecorder;
			ViewCompat.SetWindowInsetsAnimationCallback(decorView, this);
		}

		// The number of frames that the frame recorder had when each animation started
		public IReadOnlyList<int> FrameCounts => frameCounts;

		public int StartCount => frameCounts.Count;

		public int EndCount { get; private set; }

		public override WindowInsetsAnimationCompat.BoundsCompat? OnStart(WindowInsetsAnimationCompat? animation, WindowInsetsAnimationCompat.BoundsCompat? bounds)
		{
			if (IsKeyboardAnimation(animation))
			{
				frameCounts.Add(frameRecorder?.Frames.Count ?? 0);
			}

			return base.OnStart(animation, bounds);
		}

		public override WindowInsetsCompat? OnProgress(WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations) => insets;

		public override void OnEnd(WindowInsetsAnimationCompat? animation)
		{
			base.OnEnd(animation);
			if (IsKeyboardAnimation(animation))
			{
				EndCount++;
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				ViewCompat.SetWindowInsetsAnimationCallback(decorView, null);
			}

			base.Dispose(disposing);
		}

		static bool IsKeyboardAnimation(WindowInsetsAnimationCompat? animation) => animation is not null && (animation.TypeMask & WindowInsetsCompat.Type.Ime()) is not 0;
	}

	[System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
	sealed class KeyboardHolder : Java.Lang.Object, Android.Views.IWindowInsetsAnimationControlListener
	{
		public TaskCompletionSource<Android.Views.IWindowInsetsAnimationController> ReadySource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void OnReady(Android.Views.IWindowInsetsAnimationController controller, int types) => ReadySource.TrySetResult(controller);

		public void OnFinished(Android.Views.IWindowInsetsAnimationController controller)
		{
		}

		public void OnCancelled(Android.Views.IWindowInsetsAnimationController? controller) => ReadySource.TrySetCanceled();
	}

	sealed class MultiWindowApplication(params IReadOnlyList<Page> pages) : Application
	{
		protected override Window CreateWindow(IActivationState? activationState) => new(pages[Windows.Count]);
	}

	sealed class ConsumingInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
	{
		public WindowInsetsCompat? OnApplyWindowInsets(View? view, WindowInsetsCompat? insets) => WindowInsetsCompat.Consumed;
	}

	// A subclass can reach the protected Dispose(bool): a Snackbar has no finalizer, so the false overload is otherwise unreachable.
	sealed class DisposableSnackbar : Snackbar
	{
		public void CallDispose(bool isDisposing) => Dispose(isDisposing);
	}
}