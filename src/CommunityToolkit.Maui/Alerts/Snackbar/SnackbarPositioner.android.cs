using Android.Animation;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using Object = Java.Lang.Object;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

// Places a snackbar above its anchor, or at the bottom of the free area of the window. Material does not get the anchor: it would place the
// snackbar again at every layout pass, also next to an anchor that is off the screen or behind the keyboard.
sealed class SnackbarPositioner : Object, View.IOnAttachStateChangeListener, ViewTreeObserver.IOnPreDrawListener, ViewTreeObserver.IOnDrawListener
{
	// .NET MAUI lays out a page that makes room for the keyboard during the keyboard's animation, which takes about 0.3 s, and once after it
	const long pageSettlingMilliseconds = 500;

	// Android's own pan takes as long
	const long changeOfPlaceMilliseconds = 250;

	readonly View snackbarView;
	readonly SnackbarMessageLineLimiter messageLineLimiter;
	readonly Func<View?> getAnchorView;
	readonly KeyboardHeightTracker keyboard;
	readonly bool doesAndroidReportEachFrame;
	readonly int topMargin;
	readonly int bottomMargin;
	readonly int[] location = new int[2];

	ViewTreeObserver? viewTreeObserver;
	WindowLayout? window;
	WindowLayout? lastWindow;
	long readAnchorUntil;
	bool isSameWindowSize;
	bool isWaitingForAnchor;
	int? anchorTop;
	bool hadRoomAboveAnchor;
	int lastEdgeOnScreen;
	int remainingDistance;
	ValueAnimator? changeOfPlace;

	SnackbarPositioner(View snackbarView, SnackbarMessageLineLimiter messageLineLimiter, Func<View?> getAnchorView, bool doesAndroidReportEachFrame, ViewGroup.MarginLayoutParams margins)
	{
		this.snackbarView = snackbarView;
		this.messageLineLimiter = messageLineLimiter;
		this.getAnchorView = getAnchorView;
		keyboard = new KeyboardHeightTracker(snackbarView, doesAndroidReportEachFrame);
		this.doesAndroidReportEachFrame = doesAndroidReportEachFrame;
		isWaitingForAnchor = getAnchorView() is not View { IsLaidOut: true };
		topMargin = margins.TopMargin;
		bottomMargin = margins.BottomMargin;
	}

	// Call it before the snackbar is shown: Material adds the window insets to the margins after that
	public static void KeepInPlace(View snackbarView, SnackbarMessageLineLimiter messageLineLimiter, Func<View?> getAnchorView, bool doesAndroidReportEachFrame)
	{
		if (snackbarView.LayoutParameters is not ViewGroup.MarginLayoutParams margins)
		{
			return;
		}

		// Only an attached view has the observer of its window, and before Android 8 a draw listener that is added earlier can be lost
		snackbarView.AddOnAttachStateChangeListener(new SnackbarPositioner(snackbarView, messageLineLimiter, getAnchorView, doesAndroidReportEachFrame, margins));
	}

	public void OnViewAttachedToWindow(View attachedView)
	{
		if (doesAndroidReportEachFrame)
		{
			ViewCompat.SetWindowInsetsAnimationCallback(snackbarView, keyboard);
		}

		viewTreeObserver = snackbarView.ViewTreeObserver;
		viewTreeObserver?.AddOnPreDrawListener(this);
		viewTreeObserver?.AddOnDrawListener(this);
	}

	public void OnViewDetachedFromWindow(View detachedView)
	{
		if (viewTreeObserver?.IsAlive is true)
		{
			viewTreeObserver.RemoveOnPreDrawListener(this);
			viewTreeObserver.RemoveOnDrawListener(this);
		}

		viewTreeObserver = null;

		if (doesAndroidReportEachFrame)
		{
			ViewCompat.SetWindowInsetsAnimationCallback(snackbarView, null);
		}

		keyboard.Stop();
		changeOfPlace?.Cancel();
		changeOfPlace = null;
	}

	public bool OnPreDraw()
	{
		if (snackbarView.Height is 0 || snackbarView.RootView is not View rootView)
		{
			return true;
		}

		var windowLayout = ReadWindowLayout(rootView);
		window = windowLayout;
		keyboard.Update(windowLayout.KeyboardHeight);

		var freeHeight = windowLayout.Height - windowLayout.TopInset - Math.Max(windowLayout.BottomInset, keyboard.HighestHeightOfMovement);
		var doesMessageFit = messageLineLimiter.TryLimitToHeight(freeHeight - topMargin - bottomMargin);
		Place();

		// A message that is still too tall is not drawn: the layout pass that gives it fewer lines comes first
		return doesMessageFit;
	}

	// Android slides the window for the focused field between PreDraw and Draw. Its documentation allows no change of a view here, but a move of
	// the bounds is still part of this frame; a layout request would not be
	public void OnDraw() => Place();

	static WindowLayout ReadWindowLayout(View rootView)
	{
		var rootInsets = ViewCompat.GetRootWindowInsets(rootView);
		var barInsets = rootInsets?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout());
		var keyboardHeight = rootInsets?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;

		return new WindowLayout(rootView.Width, rootView.Height, barInsets?.Top ?? 0, barInsets?.Bottom ?? 0, keyboardHeight, Pan: 0);
	}

	void Place()
	{
		if (window is not WindowLayout windowLayout || snackbarView.Height is 0 || snackbarView.Parent is not View parentView || parentView.RootView is not View rootView)
		{
			return;
		}

		// The location of the root view in the window includes the pan of the window
		var rootTop = GetTopInWindow(rootView);
		var currentWindow = windowLayout with { Pan = -rootTop };
		var now = SystemClock.UptimeMillis();
		if (lastWindow is WindowLayout previousWindow && previousWindow != currentWindow)
		{
			readAnchorUntil = now + pageSettlingMilliseconds;
			isSameWindowSize = previousWindow.Width == currentWindow.Width && previousWindow.Height == currentWindow.Height;
		}

		var isFirstFrame = lastWindow is null;
		lastWindow = currentWindow;

		if (isFirstFrame || isWaitingForAnchor || now < readAnchorUntil)
		{
			ReadAnchor(rootView, rootTop, now);
		}

		var top = currentWindow.TopInset + currentWindow.Pan;
		var bottom = Math.Min(currentWindow.Height - currentWindow.BottomInset, currentWindow.Height - keyboard.CurrentHeight + currentWindow.Pan);

		var edge = bottom;
		var hasRoomAboveAnchor = false;
		if (anchorTop is int usableTop && usableTop - top >= snackbarView.Height + topMargin + bottomMargin)
		{
			edge = Math.Min(usableTop, bottom);
			hasRoomAboveAnchor = true;
		}

		// The page can be popped, or the window can slide the anchor away, while the keyboard moves: the two places are then apart.
		// Where the keyboard only passes the anchor they meet, and a movement would leave the snackbar over the field
		if (hasRoomAboveAnchor != hadRoomAboveAnchor && isSameWindowSize && now < readAnchorUntil)
		{
			// The pan can have moved since the last frame, so the way to go is measured on the screen
			StartChangeOfPlace(distance: lastEdgeOnScreen + currentWindow.Pan - edge);
		}

		hadRoomAboveAnchor = hasRoomAboveAnchor;

		// Never behind the keys. On its way between two places it stays below the status bar: the window can slide the place it left above it
		edge = Math.Min(Math.Max(edge + remainingDistance, top + snackbarView.Height + topMargin + bottomMargin), bottom);
		lastEdgeOnScreen = edge - currentWindow.Pan;

		// Not the snackbar's own location: it includes the scale of Material's appear animation
		var currentBottom = GetTopInWindow(parentView) - rootTop + snackbarView.Bottom;
		snackbarView.OffsetTopAndBottom(edge - bottomMargin - currentBottom);
	}

	void ReadAnchor(View rootView, int rootTop, long now)
	{
		var anchorView = getAnchorView();

		// A page that appears shows its snackbar before its views are laid out, and can still move them after their first layout
		if (isWaitingForAnchor)
		{
			readAnchorUntil = now + pageSettlingMilliseconds;
			isWaitingForAnchor = anchorView is not View { IsLaidOut: true };
		}

		anchorTop = anchorView is View { IsLaidOut: true, IsShown: true } && rootView.Equals(anchorView.RootView)
			? GetTopInWindow(anchorView) - rootTop
			: null;
	}

	void StartChangeOfPlace(int distance)
	{
		changeOfPlace?.Cancel();
		changeOfPlace = ValueAnimator.OfInt(distance, 0);
		if (changeOfPlace is null)
		{
			remainingDistance = 0;
			return;
		}

		remainingDistance = distance;
		changeOfPlace.SetDuration(changeOfPlaceMilliseconds);
		changeOfPlace.Update += OnChangeOfPlaceUpdate;
		changeOfPlace.Start();
	}

	void OnChangeOfPlaceUpdate(object? sender, ValueAnimator.AnimatorUpdateEventArgs e)
	{
		if (e.Animation.AnimatedValue is Java.Lang.Integer distance)
		{
			remainingDistance = distance.IntValue();
			snackbarView.Invalidate();
		}
	}

	int GetTopInWindow(View view)
	{
		view.GetLocationInWindow(location);

		return location[1];
	}

	readonly record struct WindowLayout(int Width, int Height, int TopInset, int BottomInset, int KeyboardHeight, int Pan);
}
