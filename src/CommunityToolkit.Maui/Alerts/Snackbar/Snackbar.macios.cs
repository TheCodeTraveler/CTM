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
			PlatformSnackbar?.Dispose();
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
		snackbarQueue.ShowWhenScreenIsFree(platformSnackbar);
	}

	// Dispose the platform snackbar, so that the subscription of its action button no longer keeps it, its AlertView and this Snackbar alive
	void OnPlatformSnackbarDismissed(PlatformSnackbar platformSnackbar)
	{
		platformSnackbar.Dispose();
		snackbarQueue.Remove(platformSnackbar);
		OnDismissed();
	}
}