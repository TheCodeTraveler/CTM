using System.Diagnostics.CodeAnalysis;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// Popup for iOS + MacCatalyst
/// </summary>
public class Alert
{
	NSTimer? timer;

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
	/// <see cref="UIView"/> above which <see cref="Alert"/> appears, in the window of that view. When null, <see cref="Alert"/> appears at the
	/// bottom of the screen.
	/// </summary>
	/// <remarks>
	/// The alert appears 8 points above the top edge of its anchor when the anchor is on the screen and the whole alert fits above it. Otherwise it
	/// appears where it goes without an anchor: at the bottom of the screen, or above a docked software keyboard. It stays there when the page scrolls
	/// or changes its layout, when the anchor moves or is removed, and when another page is shown. It is placed again, by the same rule, only when the
	/// window is rotated or resized, or when the software keyboard opens, changes its height or closes. A message that is too long for the room above
	/// the anchor is shown at the bottom of the screen. The alert does not stay above a floating or split keyboard on an iPad.
	/// </remarks>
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

	/// <summary>
	/// Dismiss the <see cref="Alert"/> from the screen
	/// </summary>
	public void Dismiss()
	{
		if (timer is not null)
		{
			timer.Invalidate();
			timer.Dispose();
			timer = null;
		}

		AlertView.Dismiss();
		OnDismissed?.Invoke();
	}

	/// <summary>
	/// Show the <see cref="Alert"/> on the screen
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

		timer = NSTimer.CreateScheduledTimer(Duration, t =>
		{
			Dismiss();
		});

		OnShown?.Invoke();
	}
}