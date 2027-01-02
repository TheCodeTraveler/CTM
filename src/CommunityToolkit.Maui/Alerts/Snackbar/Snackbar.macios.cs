using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Extensions;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Alerts;

public partial class Snackbar
{
	static readonly AlertQueue<PlatformSnackbar> snackbarQueue = new();

	// Completes when the snackbar that this instance showed last is gone
	Task dismissedTask = Task.CompletedTask;

	// PlatformSnackbar is shared by every Snackbar, so another instance may have replaced the one that this instance showed
	PlatformSnackbar? shownPlatformSnackbar;

	static PlatformSnackbar? PlatformSnackbar => snackbarQueue.Latest;

	/// <summary>
	/// Dispose Snackbar
	/// </summary>
	protected virtual void Dispose(bool isDisposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (isDisposing)
		{
			shownPlatformSnackbar?.Dispose();
		}

		isDisposed = true;
	}

	static CGRect GetCornerRadius(CornerRadius cornerRadius)
	{
		return new CGRect(cornerRadius.BottomLeft, cornerRadius.TopLeft, cornerRadius.TopRight, cornerRadius.BottomRight);
	}

	// .NET MAUI gives a popup its handler before UIKit has presented it. Only a page that is being presented becomes loaded: one that a full screen
	// view controller covers is not loaded either
	private static partial bool IsOpening(Page modalPage) =>
		modalPage.Handler is null || (!modalPage.IsLoaded && modalPage.Handler is IPlatformViewHandler handler && IsBeingPresented(handler.ViewController));

	static bool IsBeingPresented(UIViewController? viewController) =>
		viewController is not null && (viewController.IsBeingPresented || IsBeingPresented(viewController.ParentViewController));

	// As on Android, every Snackbar dismisses the one that is shown, and waits only for its own to be gone
	async Task DismissPlatform(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		PlatformSnackbar?.Dismiss();
		await dismissedTask.WaitAsync(token);
	}

	/// <summary>
	/// Show Snackbar
	/// </summary>
	async Task ShowPlatform(CancellationToken token)
	{
		await WaitUntilActiveModalPageIsLoaded(token);

		// A pushed page that appears for the first time gives its views their handlers right after OnAppearing
		if (Anchor is IView { Handler: null })
		{
			await Task.Yield();
		}

		await DismissPlatform(token);
		token.ThrowIfCancellationRequested();

		var anchorView = Anchor?.Handler?.PlatformView as UIView;
		var platformSnackbar = new PlatformSnackbar(Text,
											VisualOptions.BackgroundColor.ToPlatform(),
											GetCornerRadius(VisualOptions.CornerRadius),
											VisualOptions.TextColor.ToPlatform(),
											VisualOptions.Font.ToUIFont(),
											VisualOptions.CharacterSpacing,
											ActionButtonText,
											VisualOptions.ActionButtonTextColor.ToPlatform(),
											VisualOptions.ActionButtonFont.ToUIFont(),
											padding: 0)
		{
			Action = Action,
			Anchor = Anchor is Page ? null : anchorView,
			// A full-screen modal page takes the view of the page below it out of the window
			ParentWindow = anchorView?.Window ?? (Anchor as VisualElement)?.Window?.Handler?.PlatformView as UIWindow,
			Duration = Duration,
			OnShown = OnShown
		};
		platformSnackbar.OnDismissed = () => OnPlatformSnackbarDismissed(platformSnackbar);

		dismissedTask = platformSnackbar.DismissedTask;
		shownPlatformSnackbar = platformSnackbar;
		snackbarQueue.ShowWhenScreenIsFree(platformSnackbar);
	}

	// Dispose the platform snackbar, so that the subscription of its action button no longer keeps it, its AlertView and this Snackbar alive
	void OnPlatformSnackbarDismissed(PlatformSnackbar platformSnackbar)
	{
		platformSnackbar.Dispose();
		snackbarQueue.Remove(platformSnackbar);
		if (shownPlatformSnackbar == platformSnackbar)
		{
			shownPlatformSnackbar = null;
		}

		OnDismissed();
	}
}