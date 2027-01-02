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
		await WaitUntilPresentedPopupIsLoaded(token);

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

	static bool IsBeingPresented(UIViewController? viewController) =>
		viewController is not null && (viewController.IsBeingPresented || IsBeingPresented(viewController.ParentViewController));

	// .NET MAUI gives a popup its handler before UIKit has presented it, so the wait for a modal page without one does not cover a popup
	async Task WaitUntilPresentedPopupIsLoaded(CancellationToken token)
	{
		// Only during a presentation: a page that a full screen view controller covers is not loaded either, and does not become loaded
		if (GetActiveModalPage() is not { IsLoaded: false, Handler: IPlatformViewHandler handler } modalPage || !IsBeingPresented(handler.ViewController))
		{
			return;
		}

		var loadedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		modalPage.Loaded += OnLoaded;

		try
		{
			await loadedSource.Task.WaitAsync(modalPageLoadedTimeout, token);
		}
		catch (TimeoutException)
		{
			// The presentation never completed: the snackbar is shown anyway
		}
		finally
		{
			modalPage.Loaded -= OnLoaded;
		}

		void OnLoaded(object? sender, EventArgs e) => loadedSource.TrySetResult();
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