using System.Diagnostics.CodeAnalysis;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// Popup for iOS + MacCatalyst
/// </summary>
public class Alert
{
	readonly TaskCompletionSource dismissedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	NSTimer? timer;
	bool isDismissing;
	bool isShownRaised;

	/// <summary>
	/// Initialize Alert
	/// </summary>
	/// <param name="shouldFillAndExpandHorizontally">Should stretch container horizontally to fit the screen</param>
	public Alert(bool shouldFillAndExpandHorizontally = false)
	{
		AlertView = new AlertView(shouldFillAndExpandHorizontally);

		AlertView.ParentView.AddSubview(AlertView);
		AlertView.ParentView.BringSubviewToFront(AlertView);
	}

	/// <summary>
	/// Duration of time before <see cref="Alert"/> disappears
	/// </summary>
	public TimeSpan Duration { get; set; }

	/// <summary>
	/// <see cref="UIView"/> on which Alert will appear, in the window of that view. When null, off the screen when the alert is shown, or without
	/// enough room next to it, <see cref="Alert"/> will appear at the bottom of the screen. An anchor that was off the screen is used once it comes
	/// onto the screen. The alert stays above a docked software keyboard, but not above a floating or split keyboard on an iPad.
	/// </summary>
	public UIView? Anchor { get; set; }

	/// <summary>
	/// Action to execute on popup dismissed
	/// </summary>
	public Action? OnDismissed { get; set; }

	/// <summary>
	/// Action to execute on popup shown
	/// </summary>
	public Action? OnShown { get; set; }

	/// <summary>
	/// <see cref="UIWindow"/> in which <see cref="Alert"/> will appear. When null, it is the window of <see cref="Anchor"/>, or the key window without one.
	/// </summary>
	internal UIWindow? ParentWindow { get; init; }

	/// <summary>
	/// <see cref="UIView"/> for <see cref="Alert"/>
	/// </summary>
	protected AlertView AlertView { get; }

	internal Task DismissedTask => dismissedSource.Task;

	internal Action<string> PostAnnouncement { get; set; } = static text => UIAccessibility.PostNotification(
		UIAccessibilityPostNotification.Announcement,
		// Queued and not interrupting, as Android's screen reader announces an alert
		new NSAttributedString(text, new NSDictionary(UIView.SpeechAttributeQueueAnnouncement, NSNumber.FromBoolean(true))));

	/// <summary>
	/// Dismiss the <see cref="Alert"/> from the screen. A shown alert disappears with an animation, and <see cref="OnDismissed"/> is invoked when it ends.
	/// </summary>
	public void Dismiss()
	{
		if (isDismissing)
		{
			return;
		}

		// Before anything changes: a call from another thread then leaves the alert shown, and it can still be dismissed
		UIApplication.EnsureUIThread();
		isDismissing = true;

		if (timer is null)
		{
			AlertView.Dismiss();
			CompleteDismissal();
			return;
		}

		timer.Invalidate();
		timer.Dispose();
		timer = null;

		AlertView.Disappear(() =>
		{
			// An alert that is dismissed while it appears has been shown too, as on Android
			RaiseShownOnce();
			CompleteDismissal();
		});
	}

	/// <summary>
	/// Show the <see cref="Alert"/> on the screen. <see cref="OnShown"/> is invoked when it has fully appeared.
	/// </summary>
	[MemberNotNull(nameof(timer))]
	public void Show()
	{
		AlertView.AnchorView = Anchor;

		if ((ParentWindow ?? Anchor?.Window) is UIWindow parentWindow)
		{
			AlertView.MoveToWindow(parentWindow);
		}

		AlertView.Setup();

		// The alert was added to the window when it was created, and may have waited for another alert since
		AlertView.ParentView.BringSubviewToFront(AlertView);

		// As on Android, the duration counts from the moment the alert is fully visible
		var secondsBeforeDurationStarts = AlertView.IsShownWithoutAnimation ? 0 : AlertView.Style.SecondsBeforeDurationStarts;
		timer = NSTimer.CreateTimer(Duration + TimeSpan.FromSeconds(secondsBeforeDurationStarts), t => Dismiss());

		// The common modes: a timer of the default mode does not fire while a finger scrolls
		NSRunLoop.Main.AddTimer(timer, NSRunLoopMode.Common);

		if (AlertView.AnnouncedText is string announcedText)
		{
			PostAnnouncement(announcedText);
		}

		AlertView.Appear(RaiseShownOnce);
	}

	void RaiseShownOnce()
	{
		if (isShownRaised)
		{
			return;
		}

		isShownRaised = true;
		OnShown?.Invoke();
	}

	void CompleteDismissal()
	{
		OnDismissed?.Invoke();
		dismissedSource.TrySetResult();
	}
}
