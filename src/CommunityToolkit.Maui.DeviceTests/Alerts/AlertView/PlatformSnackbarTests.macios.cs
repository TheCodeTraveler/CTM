using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.AlertView)]
[Collection(TestCollections.DisableParallelization)]
public class PlatformSnackbarTests : AlertsTestBase
{
	[Fact]
	public async Task ConstructorAddsTheMessageLabelAndTheActionButtonInThatOrder()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var snackbar = CreateSnackbar("Snackbar message", "Undo");

			Assert.Equal(2, snackbar.View.Children.Count);
			Assert.IsType<PaddedLabel>(snackbar.View.Children[0]);
			Assert.IsType<PaddedButton>(snackbar.View.Children[1]);
			Assert.Equal("Snackbar message", snackbar.Message);
			Assert.Equal("Snackbar message", snackbar.View.GetLabel().Text);
		});
	}

	[Fact]
	public async Task ConstructorAppliesTheActionButtonTextColorAndFont()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Act
			var snackbar = new TestPlatformSnackbar("message", UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, "Retry", UIColor.Green, UIFont.BoldSystemFontOfSize(22)!, 0);

			// Assert
			var button = snackbar.View.GetActionButton()!;
			Assert.Equal("Retry", snackbar.ActionButtonText);
			Assert.Equal("Retry", button.GetDrawnText());
			AlertsApple.AssertColor(0, 1, 0, 1, snackbar.ActionTextColor);
			AlertsApple.AssertColor(0, 1, 0, 1, button.GetDrawnTextColor());
			Assert.Equal(22, (double)snackbar.ActionButtonFont.PointSize);
			Assert.Equal(22, (double)button.GetDrawnFont().PointSize);
			Assert.Equal(UIFont.BoldSystemFontOfSize(22)!.Name, button.TitleLabel.Font.Name);
		});
	}

	[Fact]
	public async Task ActionTextHasNoLetterSpacingAfterItsLastLetter()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			const string actionText = "undo";

			// Act
			var snackbar = CreateSnackbar("message", actionText);

			// Assert
			var button = snackbar.View.GetActionButton()!;
			Assert.True(button.GetLetterSpacing(0) > 0 && button.GetLetterSpacing(2) > 0, "The letters are not spaced.");
			Assert.Equal(0, button.GetLetterSpacing(3));
		});
	}

	[Fact]
	public async Task NullActionButtonTextReadsBackAsAnEmptyString()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var snackbar = CreateSnackbar("message", null!);

			Assert.Equal(string.Empty, snackbar.ActionButtonText);
		});
	}

	[Fact]
	public async Task PaddingIsAddedToTheMessageAndActionPaddingsAndTheActionShrinksLast()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			const int padding = 6;

			// Act
			var snackbar = CreateSnackbar("message", "Undo", padding: padding);

			// Assert
			var button = snackbar.View.GetActionButton()!;
			var label = snackbar.View.GetLabel();
			Assert.Equal(new UIEdgeInsets(16, 14, 16, 14), button.GetContentEdgeInsets());
			Assert.Equal(14, (double)button.LeftPadding);
			Assert.Equal(14, (double)label.LeftPadding);
			Assert.Equal(21.5, (double)label.TopPadding);
			Assert.Equal(999f, button.ContentCompressionResistancePriority(UILayoutConstraintAxis.Horizontal));
			Assert.Equal(1000f, button.ContentHuggingPriority(UILayoutConstraintAxis.Horizontal));
		});
	}

	[Fact]
	public async Task TappingTheActionButtonInvokesTheActionOnceAndRemovesTheViewAfterItsFade()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var actionCount = 0;
			var snackbar = CreateSnackbar("message", "Undo", () => actionCount++);
			snackbar.Duration = TimeSpan.FromSeconds(30);
			snackbar.Show();
			Assert.Same(snackbar.View, AlertsApple.GetSingleAlertView());

			// Act
			snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside);

			// Assert
			Assert.Equal(1, actionCount);
			await AlertsApple.WaitForNoAlertViewAsync();
		});
	}

	[Fact]
	public async Task TappingTheActionButtonWithoutAnActionStillRemovesTheView()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var snackbar = CreateSnackbar("message", "Undo");
			snackbar.Duration = TimeSpan.FromSeconds(30);
			snackbar.Show();

			// Act
			var exception = Record.Exception(() => snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside));

			// Assert
			Assert.Null(exception);
			await AlertsApple.WaitForNoAlertViewAsync();
		});
	}

	// The action may dismiss the alert itself: Snackbar.Dismiss, or the Show of the next snackbar, does.
	[Fact]
	public async Task TappingTheActionButtonOfAnAlertThatTheActionDismissedInvokesOnDismissedOnce()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var dismissedCount = 0;
			TestPlatformSnackbar? snackbar = null;
			snackbar = CreateSnackbar("message", "Undo", () => snackbar?.Dismiss());
			snackbar.OnDismissed = () => dismissedCount++;
			snackbar.Duration = TimeSpan.FromSeconds(30);
			snackbar.Show();

			// Act
			snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside);

			// Assert
			await AlertsApple.WaitForNoAlertViewAsync();
			Assert.Equal(1, dismissedCount);
		});
	}

	[Fact]
	public async Task DisposeStopsTheActionButtonFromInvokingTheAction()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var actionCount = 0;
			var snackbar = CreateSnackbar("message", "Undo", () => actionCount++);
			snackbar.Show();

			snackbar.Dispose();
			snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside);

			Assert.Equal(0, actionCount);
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingManagedStateKeepsTheActionButtonSubscribed()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var actionCount = 0;
			var snackbar = CreateSnackbar("message", "Undo", () => actionCount++);
			var label = snackbar.View.GetLabel();
			snackbar.Show();

			snackbar.CallDispose(false);
			snackbar.View.GetActionButton()!.SendActionForControlEvents(UIControlEvent.TouchUpInside);

			Assert.Equal(1, actionCount);

			// The false path reaches PlatformToast.Dispose(false) too.
			Assert.True(AlertsApple.IsDisposed(snackbar));
			Assert.False(AlertsApple.IsManagedPeerDisposed(label));
		});
	}

	[Fact]
	public async Task DisposeAlsoDisposesThePlatformToastPartAndItsMessageLabel()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var snackbar = CreateSnackbar("message", "Undo");
			var label = snackbar.View.GetLabel();
			Assert.False(AlertsApple.IsDisposed(snackbar));
			Assert.False(AlertsApple.IsManagedPeerDisposed(label));

			snackbar.Dispose();

			Assert.True(AlertsApple.IsDisposed(snackbar));
			Assert.True(AlertsApple.IsManagedPeerDisposed(label));
		});
	}

	[Fact]
	public async Task ShowAnAnchoredSnackbarAppliesTheAnchorAndTheDuration()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			// The anchor must be in the window: the alert view constrains itself to it when it is laid out.
			var anchor = new UIView { Frame = new CGRect(0, 400, 50, 20) };
			AlertsApple.KeyWindow.AddSubview(anchor);
			var snackbar = CreateSnackbar("message", "Undo");
			snackbar.Anchor = anchor;
			snackbar.Duration = TimeSpan.FromSeconds(30);

			snackbar.Show();
			try
			{
				Assert.Same(anchor, snackbar.View.AnchorView);
				Assert.Equal(TimeSpan.FromSeconds(30), snackbar.Duration);
			}
			finally
			{
				snackbar.Dismiss();
				anchor.RemoveFromSuperview();
			}
		});
	}

	[Fact]
	public async Task PlatformSnackbarDoesNotLeakAfterItIsDismissed()
	{
		SetupBuilder();
		WeakReference snackbarReference = null!, alertViewReference = null!, buttonReference = null!;

		await InvokeOnMainThreadAsync(async () =>
		{
			// Arrange
			var actionCount = 0;
			var snackbar = CreateSnackbar("leak", "Undo", () => actionCount++);
			snackbar.Duration = TimeSpan.FromSeconds(30);
			snackbarReference = new WeakReference(snackbar);
			alertViewReference = new WeakReference(snackbar.View);
			buttonReference = new WeakReference(snackbar.View.GetActionButton());

			snackbar.Show();

			// Act
			snackbar.Dismiss();

			// The snackbar leaves with an animation, which keeps it until its end
			await AlertsApple.WaitForNoAlertViewAsync();

			// The action button's TouchUpInside subscription points back at the snackbar: only Dispose breaks that cycle.
			snackbar.Dispose();
		});

		// Assert
		await AssertionExtensions.WaitForGC(snackbarReference, alertViewReference, buttonReference);
	}

	static TestPlatformSnackbar CreateSnackbar(string message, string actionButtonText, Action? action = null, nfloat? padding = null) =>
		new(message, UIColor.White, CGRect.Empty, UIColor.Black, UIFont.SystemFontOfSize(14)!, 0, actionButtonText, UIColor.Black, UIFont.SystemFontOfSize(14)!, padding ?? 0)
		{
			Action = action
		};
}