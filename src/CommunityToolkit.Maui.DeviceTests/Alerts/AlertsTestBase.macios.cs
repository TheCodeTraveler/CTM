using CommunityToolkit.Maui.Alerts;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public abstract partial class AlertsTestBase
{
	Application? applicationWithTestHandler;
	IElementHandler? previousApplicationHandler;

	// Apple platforms need no setup here: the headless runner's key window hosts the alert views (see AlertsApple).
	protected static Task PreparePlatformAsync() => Task.CompletedTask;

	// Not in PreparePlatformAsync: the Apple-only tests, which assert where an alert view is, don't call it
	protected override async ValueTask InitializeAsyncCore()
	{
		await base.InitializeAsyncCore();
		await InvokeOnMainThreadAsync(AlertsApple.EndEditingInEveryWindowAsync);
	}

	// The headless Apple runner's application has no handler, unlike a real app's: the toolkit resolves IFontManager through the handler's
	// MauiContext, which here has this test's services. CleanUpAlertsAsync puts the previous handler back.
	protected void InstallApplicationHandler()
	{
		applicationWithTestHandler = Application.Current ?? throw new InvalidOperationException("The runner has no Application.");
		previousApplicationHandler = applicationWithTestHandler.Handler;
		applicationWithTestHandler.Handler = new StubApplicationHandler(MauiContext);
	}

	async Task CleanUpAlertsAsync()
	{
		try
		{
			await Snackbar.Make(string.Empty).Dismiss(CancellationToken.None);
			await Toast.Make(string.Empty).Dismiss(CancellationToken.None);

			// Dismissed is raised when a fade ends: without this wait it would be raised in a later test
			await AssertHelpers.AssertEventually(() => GetPlatformSnackbar() is null && GetPlatformToast() is null, timeout: 10000, message: "A Snackbar or a Toast was never dismissed.");
		}
		finally
		{
			// One alert that is stuck must not fail the tests that follow
			foreach (var alertView in AlertsApple.GetAlertViews())
			{
				alertView.RemoveFromSuperview();
			}

			ResetToolkitAlertState();

			// A failure above must not leave the stub handler installed: later tests would resolve IFontManager from its disposed MauiContext.
			if (applicationWithTestHandler is not null)
			{
				applicationWithTestHandler.Handler = previousApplicationHandler;
				applicationWithTestHandler = null;
			}
		}
	}
}