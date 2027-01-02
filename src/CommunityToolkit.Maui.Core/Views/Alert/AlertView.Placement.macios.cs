using CommunityToolkit.Maui.Core.Extensions;
using CoreAnimation;
using CoreFoundation;
using ObjCRuntime;

namespace CommunityToolkit.Maui.Core.Views;

public partial class AlertView
{
	const int spacing = 8;

	// Below the message's own height (750): a place from before a rotation never cuts the message
	const float anchorPlacePriority = (float)UILayoutPriority.DefaultHigh - 1;
	const float bottomPlacePriority = (float)UILayoutPriority.DefaultHigh - 2;

	// Below required: during a rotation, the keyboard height of the old orientation can leave no room under the top limit
	const float keyboardLimitPriority = (float)UILayoutPriority.Required - 1;

	// .NET MAUI scrolls to the focused field 30 to 60 ms after UIKit announces the keyboard, and moves the page back only after UIKit announces that it closes
	const double anchorReadingDurationInSeconds = 0.5;

	// .NET MAUI's own value when UIKit reports a duration of 0
	const double defaultPageAnimationDurationInSeconds = 0.25;

	NSLayoutConstraint? anchorConstraint;
	NSLayoutConstraint? keyboardLimitConstraint;
	CGRect placedSafeArea;
	nfloat heightCoveredByKeyboard;
	bool isKeyboardHeightChanging;

	NSObject? keyboardChangeObserver;
	NSObject? openingKeyboardObserver;
	NSObject? keyboardChangeEndObserver;
	CADisplayLink? anchorReader;

	/// <summary>
	/// Initializes <see cref="AlertView"/>
	/// </summary>
	public void Setup()
	{
		Initialize();
		SetHorizontalConstraints();
		SetContainerConstraints();
		SetVerticalConstraints();

		if (AnchorView is not null)
		{
			AddViewWithTheSizeOfTheSafeArea();
		}

		// Mac Catalyst reports no keyboard, and the reload would only disturb the focused field
		if (!OperatingSystem.IsMacCatalyst())
		{
			FollowKeyboard();
		}
	}

	/// <inheritdoc />
	public override void WillMoveToWindow(UIWindow? window)
	{
		base.WillMoveToWindow(window);

		// Here and not in Dismiss: NSNotificationCenter and the run loop keep this view alive, and a caller can remove the view itself
		if (window is null)
		{
			StopFollowingKeyboard();
		}
	}

	/// <summary>
	/// Shows the view in another window than the key window. Call it before <see cref="Setup"/>, which adds the constraints to <see cref="ParentView"/>.
	/// </summary>
	internal void MoveToWindow(UIWindow window)
	{
		if (window == ParentView)
		{
			return;
		}

		ParentView = window;
		window.AddSubview(this);
	}

	static double GetPageAnimationDuration(UIKeyboardEventArgs keyboard) =>
		keyboard.AnimationDuration > 0 ? keyboard.AnimationDuration : defaultPageAnimationDurationInSeconds;

	// On iOS 27, the windows of the keyboard have a UIScreen of their own each, and UIKit converts no frame from one to the other
	static CGRect GetFrameOnScreen(UIView view, UIWindow window) => view.ConvertRectToCoordinateSpace(view.Bounds, window.Screen.CoordinateSpace);

	// UIKit animates a superview of the input view
	static bool IsSlidingIn(UIView inputView)
	{
		for (UIView? view = inputView; view is not null; view = view.Superview)
		{
			if (view.Layer.AnimationKeys?.Length > 0)
			{
				return true;
			}
		}

		return false;
	}

	static UIView? FindFocusedView(UIView view) =>
		view.IsFirstResponder ? view : view.Subviews.Select(FindFocusedView).FirstOrDefault(static focusedView => focusedView is not null);

	// The two places are equalities that yield to the limits: together that is the higher of "above the anchor" and "at the bottom of the free area"
	void SetVerticalConstraints()
	{
		keyboardLimitConstraint = BottomAnchor.ConstraintLessThanOrEqualTo(ParentView.BottomAnchor, -spacing);
		keyboardLimitConstraint.Priority = keyboardLimitPriority;

		var bottomPlaceConstraint = BottomAnchor.ConstraintEqualTo(ParentView.BottomAnchor);
		bottomPlaceConstraint.Priority = bottomPlacePriority;

		if (AnchorView is not null)
		{
			// Tied to the window and not to the anchor: a view that scrolls or moves must not move the alert
			anchorConstraint = BottomAnchor.ConstraintEqualTo(ParentView.TopAnchor);
			anchorConstraint.Priority = anchorPlacePriority;
		}

		NSLayoutConstraint.ActivateConstraints(
		[
			TopAnchor.ConstraintGreaterThanOrEqualTo(ParentView.SafeTopAnchor(), spacing),
			BottomAnchor.ConstraintLessThanOrEqualTo(ParentView.SafeBottomAnchor(), -Style.SpacingAboveSafeArea),
			keyboardLimitConstraint,
			bottomPlaceConstraint
		]);
	}

	// Called by LayoutSubviews, after base.LayoutSubviews
	void PlaceAgainIfTheSafeAreaChanged()
	{
		var safeArea = ParentView.SafeAreaLayoutGuide.LayoutFrame;
		if (anchorConstraint is null || AnchorView is null || Window is null || safeArea == placedSafeArea)
		{
			return;
		}

		var animationDuration = placedSafeArea.IsEmpty ? 0 : UIView.InheritedAnimationDuration;
		placedSafeArea = safeArea;
		UpdateAnchorConstraint();

		// UIKit can lay out this view before the page: the anchor then still has the frame it had before the rotation
		DispatchQueue.MainQueue.DispatchAsync(() =>
		{
			PlaceAboveAnchorOrAtBottom(animationDuration);

			// A page that appears again, after a full screen modal page closed, can put its views back into the window later than this
			if (Window is not null && AnchorView is not null && AnchorView.Window is null)
			{
				ReadAnchorForAWhile(animationDuration: 0);
			}
		});
	}

	// UIKit lays out a view again only when its size or a subview changes, and a resized window can leave the size of this view as it is
	void AddViewWithTheSizeOfTheSafeArea()
	{
		var safeArea = ParentView.SafeAreaLayoutGuide;
		var sizeView = new UIView { Hidden = true, UserInteractionEnabled = false, TranslatesAutoresizingMaskIntoConstraints = false };
		AddSubview(sizeView);

		NSLayoutConstraint.ActivateConstraints(
		[
			sizeView.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
			sizeView.TopAnchor.ConstraintEqualTo(TopAnchor),
			sizeView.WidthAnchor.ConstraintEqualTo(safeArea.WidthAnchor),
			sizeView.HeightAnchor.ConstraintEqualTo(safeArea.HeightAnchor)
		]);
	}

	void PlaceAboveAnchorOrAtBottom(double animationDuration, UIViewAnimationOptions curve = UIViewAnimationOptions.CurveEaseInOut)
	{
		// The alert can be dismissed before its turn on the main queue comes
		if (Window is null || keyboardLimitConstraint is null)
		{
			return;
		}

		// Before the constraints change: the animation must not move the page's pending layout, and a first layout would grow out of the corner
		UIView.PerformWithoutAnimation(ParentView.LayoutIfNeeded);

		keyboardLimitConstraint.Constant = -(heightCoveredByKeyboard + spacing);
		UpdateAnchorConstraint();

		// The keyboard's curve runs for half a second even with a duration of 0
		if (animationDuration is 0)
		{
			UIView.PerformWithoutAnimation(ParentView.LayoutIfNeeded);

			// UIKit does not lay out a view again that only moves
			UpdateShadowOffset();
			return;
		}

		// UIKit ignores taps on a view that it animates, and the action must work while the alert slides
		UIView.Animate(animationDuration, 0, curve | UIViewAnimationOptions.AllowUserInteraction, ParentView.LayoutIfNeeded, static () => { });
		UpdateShadowOffset();
	}

	void UpdateAnchorConstraint()
	{
		if (anchorConstraint is null)
		{
			return;
		}

		var isAboveAnchor = TryGetBottomAboveAnchor(out var bottom);
		anchorConstraint.Constant = bottom;
		anchorConstraint.Active = isAboveAnchor;
	}

	// .NET MAUI leaves a view with IsVisible = false in its parent
	bool IsAnchorShown()
	{
		for (var view = AnchorView; view is not null; view = view.Superview)
		{
			if (view.Equals(ParentView))
			{
				return true;
			}

			if (view.Hidden)
			{
				return false;
			}
		}

		return false;
	}

	// An anchor below the free area also counts: the limits then hold the view at the bottom, which is the same place
	bool TryGetBottomAboveAnchor(out nfloat bottom)
	{
		bottom = 0;

		// UIKit throws when it activates a constraint for a position in another window
		if (AnchorView is null || !IsAnchorShown())
		{
			return false;
		}

		var anchorTop = AnchorView.ConvertRectToView(AnchorView.Bounds, ParentView).Top;
		bottom = anchorTop - spacing;

		return anchorTop - ParentView.SafeAreaLayoutGuide.LayoutFrame.Top >= GetNeededHeight() + (2 * spacing);
	}

	// Not the height of a frame: a view that shrank to the room above its anchor would always fit there. Container already has its width,
	// because base.LayoutSubviews runs first: without it, long text measures as one line.
	nfloat GetNeededHeight()
	{
		var fittingSize = new CGSize(Container.Frame.Width, UILayoutFittingCompressedSize.Height);

		return Container.SystemLayoutSizeFittingSize(fittingSize, (float)UILayoutPriority.Required, (float)UILayoutPriority.FittingSizeLevel).Height;
	}

	void PlaceAgainIfAnchorMoved(double animationDuration)
	{
		// The first layout places the alert, and an animation before it would show the alert on its way there
		if (placedSafeArea.IsEmpty)
		{
			return;
		}

		// A removed or hidden anchor leaves the alert where it is, until the free area changes again
		if (anchorConstraint is null || AnchorView is null || !IsAnchorShown())
		{
			return;
		}

		var isAboveAnchor = TryGetBottomAboveAnchor(out var bottom);
		if (isAboveAnchor == anchorConstraint.Active && (!isAboveAnchor || bottom == anchorConstraint.Constant))
		{
			return;
		}

		// .NET MAUI moves the page with this curve
		PlaceAboveAnchorOrAtBottom(animationDuration, UIViewAnimationOptions.CurveEaseOut);
	}

	// The safe area of a window does not exclude the keyboard, which is in another window. Not its keyboard layout guide: on an iPad with iOS 18 it leaves out
	// the input accessory view, and .NET MAUI adds one with a Done button to its text fields
	void FollowKeyboard()
	{
		keyboardChangeObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((_, keyboard) =>
		{
			StopObservingOpeningKeyboard();
			StayAboveKeyboard(keyboard, keyboard.AnimationDuration);
		});

		// For a view shown while the keyboard is opening: UIKit already announced that change. Not for longer: on iOS 27, every reload below first
		// reports a frame without the input accessory view here, and each new alert would move the ones on the screen
		openingKeyboardObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, keyboard) => StayAboveKeyboard(keyboard, animationDuration: 0));

		// On iOS 18, .NET MAUI can scroll to the focused field once more after the keyboard is open, later than the reading of the anchor lasts.
		// Only after a change of height: every new alert makes UIKit report the unchanged keyboard again
		keyboardChangeEndObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, keyboard) =>
		{
			if (!isKeyboardHeightChanging)
			{
				return;
			}

			isKeyboardHeightChanging = false;
			ReadAnchorForAWhile(GetPageAnimationDuration(keyboard));
		});

		StayAboveOpenKeyboard();
	}

	// UIKit only reports a keyboard that changes
	void StayAboveOpenKeyboard()
	{
		var keyWindow = Microsoft.Maui.Platform.UIApplicationExtensions.GetKeyWindow(UIApplication.SharedApplication);

		// A reload while an input view of the app's own opens makes iOS 26.5 report that it closed, although it stays on the screen.
		// An open Picker never gets the reload, because its text field refuses that action
		if (keyWindow is not null && FindFocusedView(keyWindow) is UIView { InputView: UIView inputView } focusedView)
		{
			StayAboveInputView(inputView, focusedView);
			return;
		}

		// Makes UIKit report the keyboard, and keeps the focus, text and selection. An action without a target goes to the focused view
		UIApplication.SharedApplication.SendAction(new Selector("reloadInputViews"), null, this, null);
	}

	// UIKit gives an input view its final frame before it slides in. Until then it is in no window or below the screen, and UIKit has yet to report it
	void StayAboveInputView(UIView inputView, UIView focusedView)
	{
		if (inputView.Window is not UIWindow inputViewWindow || Window?.Screen is not UIScreen screen || keyboardLimitConstraint is null)
		{
			return;
		}

		var frameOnScreen = GetFrameOnScreen(inputView, inputViewWindow);
		if (focusedView.InputAccessoryView is UIView { Window: UIWindow accessoryViewWindow } accessoryView)
		{
			frameOnScreen = CGRect.Union(frameOnScreen, GetFrameOnScreen(accessoryView, accessoryViewWindow));
		}

		heightCoveredByKeyboard = GetHeightCoveredBy(frameOnScreen, screen);

		// No layout here: this view has yet to get its first one, and Show can run while UIKit lays out the page
		keyboardLimitConstraint.Constant = -(heightCoveredByKeyboard + spacing);

		// .NET MAUI still moves the page for an input view that slides in. Not for one that is open: the next report is then about another focused field,
		// and the page that scrolls to it must not move the alert
		isKeyboardHeightChanging = IsSlidingIn(inputView);
		ReadAnchorForAWhile(defaultPageAnimationDurationInSeconds);

		// On an iPad, UIKit puts its shortcuts bar above an input view that has no accessory view, and only its report includes that bar
		if (focusedView.InputAccessoryView is null && TraitCollection.UserInterfaceIdiom is UIUserInterfaceIdiom.Pad)
		{
			if (!isKeyboardHeightChanging && frameOnScreen.Top < screen.Bounds.Bottom)
			{
				focusedView.ReloadInputViews();
			}

			return;
		}

		// The place is known, and on iOS 27 UIKit can report the end of this change without the input accessory view
		if (heightCoveredByKeyboard > 0)
		{
			StopObservingOpeningKeyboard();
		}
	}

	void StopFollowingKeyboard()
	{
		StopReadingAnchor();
		StopObservingOpeningKeyboard();

		keyboardChangeObserver?.Dispose();
		keyboardChangeObserver = null;
		keyboardChangeEndObserver?.Dispose();
		keyboardChangeEndObserver = null;
	}

	void StopObservingOpeningKeyboard()
	{
		openingKeyboardObserver?.Dispose();
		openingKeyboardObserver = null;
	}

	void StayAboveKeyboard(UIKeyboardEventArgs keyboard, double animationDuration)
	{
		if (Window?.Screen is not UIScreen screen)
		{
			return;
		}

		var coveredHeight = GetHeightCoveredBy(keyboard.FrameEnd, screen);
		if (coveredHeight == heightCoveredByKeyboard)
		{
			return;
		}

		heightCoveredByKeyboard = coveredHeight;
		isKeyboardHeightChanging = true;

		// UIAnimationCurve values are the curve bits of UIViewAnimationOptions shifted by 16
		PlaceAboveAnchorOrAtBottom(animationDuration, (UIViewAnimationOptions)((ulong)keyboard.AnimationCurve << 16));
		ReadAnchorForAWhile(GetPageAnimationDuration(keyboard));
	}

	nfloat GetHeightCoveredBy(CGRect frameOnScreen, UIScreen screen)
	{
		var keyboardFrame = ParentView.ConvertRectFromCoordinateSpace(frameOnScreen, screen.CoordinateSpace);

		// A floating or split keyboard on an iPad does not reach the bottom, and the user can move it
		var isDocked = keyboardFrame.Bottom >= ParentView.Bounds.Bottom && keyboardFrame.Top < ParentView.Bounds.Bottom;

		return isDocked ? ParentView.Bounds.Bottom - keyboardFrame.Top : 0;
	}

	// For an anchor that gets its place later: .NET MAUI moves the page for the keyboard after UIKit announced it, and no event says where it ends up
	void ReadAnchorForAWhile(double animationDuration)
	{
		StopReadingAnchor();

		if (AnchorView is null)
		{
			return;
		}

		double? firstFrameTime = null;
		anchorReader = CADisplayLink.Create(() =>
		{
			if (anchorReader is not CADisplayLink reader)
			{
				return;
			}

			// Counted from the first frame: opening the keyboard can block the main thread for longer than this
			firstFrameTime ??= reader.Timestamp;
			PlaceAgainIfAnchorMoved(animationDuration);

			if (reader.Timestamp - firstFrameTime >= anchorReadingDurationInSeconds)
			{
				StopReadingAnchor();
			}
		});
		anchorReader.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
	}

	void StopReadingAnchor()
	{
		anchorReader?.Invalidate();
		anchorReader = null;
	}
}