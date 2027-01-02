using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CoreGraphics;
using UIKit;

namespace CommunityToolkit.Maui.Alerts;

public partial class Toast
{
	// Android 12 and later draw a text toast of an app in these colors, also in dark mode, with this corner radius and these paddings
	const int cornerRadiusOfToast = 28;

	static readonly AlertQueue<PlatformToast> toastQueue = new();

	static PlatformToast? PlatformToast => toastQueue.Latest;

	/// <summary>
	/// Dispose Toast
	/// </summary>
	protected virtual void Dispose(bool isDisposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (isDisposing)
		{
			PlatformToast?.Dispose();
		}

		isDisposed = true;
	}

	static void DismissPlatform(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		PlatformToast?.Dismiss();
	}

	/// <summary>
	/// Show Toast
	/// </summary>
	void ShowPlatform(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var font = UIFont.SystemFontOfSize((NFloat)TextSize)
			?? throw new InvalidOperationException("Unable to create the toast font.");

		var platformToast = new PlatformToast(Text,
											UIColor.FromRGB(238, 237, 244),
											new CGRect(cornerRadiusOfToast, cornerRadiusOfToast, cornerRadiusOfToast, cornerRadiusOfToast),
											UIColor.FromRGB(26, 27, 33),
											font,
											AlertDefaults.CharacterSpacing,
											new UIEdgeInsets(13, 16, 13, 16))
		{
			Duration = GetDuration(Duration)
		};
		platformToast.OnDismissed = () => toastQueue.Remove(platformToast);

		toastQueue.ShowWhenScreenIsFree(platformToast);
	}
}
