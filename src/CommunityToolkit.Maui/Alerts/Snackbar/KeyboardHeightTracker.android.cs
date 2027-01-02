using Android.Animation;
using Android.Views.Animations;
using AndroidX.Core.View;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

// The height of the soft keyboard in the frame that is drawn, and the height at which it comes to rest
sealed class KeyboardHeightTracker(View snackbarView, bool doesAndroidReportEachFrame) : WindowInsetsAnimationCompat.Callback(DispatchModeStop)
{
	// Where Android does not report each frame of the keyboard, the snackbar moves the way the keyboard does: these are Android's durations
	const long openingMilliseconds = 200;
	const long closingMilliseconds = 150;
	const long animatedInsetsMilliseconds = 285;

	WindowInsetsAnimationCompat? keyboardAnimation;
	bool didKeyboardAnimationStart;
	bool didKeyboardAnimationReportAHeight;
	ValueAnimator? ownMovement;
	int ownMovementEnd;
	int heightAtStart;
	int heightAtEnd;
	int heightToKeep;
	bool isHeightKnown;

	public int SettledHeight { get; private set; }

	public int CurrentHeight { get; private set; }

	// A message must fit above the keyboard in every frame of the movement, without a layout pass in each of them
	public int HighestHeightOfMovement => (keyboardAnimation, ownMovement) switch
	{
		// Not the settled height: Android 17 reports a hidden keyboard as settled while its first animation runs
		(not null, _) => Math.Max(Math.Max(heightAtStart, heightAtEnd), CurrentHeight),
		(null, not null) => Math.Max(heightAtStart, SettledHeight),
		_ => SettledHeight
	};

	// Call it in every frame before the height is used
	public void Update(int settledHeight)
	{
		SettledHeight = settledHeight;

		if (!isHeightKnown)
		{
			isHeightKnown = true;
			CurrentHeight = settledHeight;
		}
		else if (keyboardAnimation is null)
		{
			FollowChangeWithoutAnimation(settledHeight);
		}
		else if (!didKeyboardAnimationStart && !OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			// Android 11 does not report the end of an animation that was canceled before it started
			snackbarView.Post(ForgetKeyboardAnimationThatNeverStarted);
		}
	}

	public override void OnPrepare(WindowInsetsAnimationCompat? animation)
	{
		base.OnPrepare(animation);
		if (animation is null || !IsKeyboardAnimation(animation))
		{
			return;
		}

		RememberKeyboardAnimation(animation);
		didKeyboardAnimationStart = false;
		didKeyboardAnimationReportAHeight = false;
	}

	public override WindowInsetsAnimationCompat.BoundsCompat? OnStart(WindowInsetsAnimationCompat? animation, WindowInsetsAnimationCompat.BoundsCompat? bounds)
	{
		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			didKeyboardAnimationStart = true;
			SettledHeight = ReadHeightFromTheRootInsets();

			heightAtEnd = SettledHeight;
			heightToKeep = 0;
		}

		return base.OnStart(animation, bounds);
	}

	public override WindowInsetsCompat? OnProgress(WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations)
	{
		if (insets is null || runningAnimations?.FirstOrDefault(IsKeyboardAnimation) is not WindowInsetsAnimationCompat runningKeyboardAnimation)
		{
			return insets;
		}

		var liveHeight = insets.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;

		// A snackbar that is shown while the keyboard moves was not there when the animation was prepared
		if (keyboardAnimation is null)
		{
			SettledHeight = ReadHeightFromTheRootInsets();
			CurrentHeight = liveHeight;
			RememberKeyboardAnimation(runningKeyboardAnimation);
			didKeyboardAnimationStart = true;
			didKeyboardAnimationReportAHeight = true;
			isHeightKnown = true;
		}

		// Android 16 starts a keyboard that opens again while it closes from hidden, and Android 17 one that only changes its height. The
		// snackbar then waits, where it is or where the keyboard ends, instead of going down and up again
		if (!didKeyboardAnimationReportAHeight)
		{
			didKeyboardAnimationReportAHeight = true;
			heightToKeep = liveHeight is 0 ? Math.Min(CurrentHeight, heightAtEnd) : 0;
		}

		if (liveHeight >= heightToKeep)
		{
			heightToKeep = 0;
		}

		CurrentHeight = Math.Max(liveHeight, heightToKeep);
		snackbarView.Invalidate();

		return insets;
	}

	public override void OnEnd(WindowInsetsAnimationCompat? animation)
	{
		base.OnEnd(animation);
		if (keyboardAnimation is not null && keyboardAnimation.Equals(animation))
		{
			ForgetKeyboardAnimation();
		}
	}

	public void Stop()
	{
		StopOwnMovement();
		keyboardAnimation = null;
	}

	static bool IsKeyboardAnimation(WindowInsetsAnimationCompat animation) => (animation.TypeMask & WindowInsetsCompat.Type.Ime()) is not 0;

	// The root insets have the height that the keyboard ends at while it still moves
	int ReadHeightFromTheRootInsets() => ViewCompat.GetRootWindowInsets(snackbarView)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;

	void FollowChangeWithoutAnimation(int settledHeight)
	{
		if (settledHeight == (ownMovement is null ? CurrentHeight : ownMovementEnd))
		{
			return;
		}

		// Where Android reports each frame, a keyboard that gets higher without an animation is already there
		if (doesAndroidReportEachFrame && settledHeight > CurrentHeight)
		{
			StopOwnMovement();
			CurrentHeight = settledHeight;
		}
		else
		{
			StartOwnMovement(settledHeight);
		}
	}

	void RememberKeyboardAnimation(WindowInsetsAnimationCompat animation)
	{
		StopOwnMovement();
		keyboardAnimation = animation;
		heightAtStart = CurrentHeight;
		heightAtEnd = SettledHeight;
	}

	void ForgetKeyboardAnimation()
	{
		keyboardAnimation = null;
		heightToKeep = 0;
		snackbarView.Invalidate();
	}

	void ForgetKeyboardAnimationThatNeverStarted()
	{
		if (keyboardAnimation is not null && !didKeyboardAnimationStart)
		{
			ForgetKeyboardAnimation();
		}
	}

	void StartOwnMovement(int endHeight)
	{
		StopOwnMovement();
		if (ValueAnimator.OfInt(CurrentHeight, endHeight) is not ValueAnimator animator)
		{
			CurrentHeight = endHeight;
			return;
		}

		var isOpening = endHeight > CurrentHeight;
		heightAtStart = CurrentHeight;
		ownMovementEnd = endHeight;

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			animator.SetDuration(animatedInsetsMilliseconds);
			animator.SetInterpolator(new PathInterpolator(0.2f, 0, 0, 1));
		}
		else
		{
			animator.SetDuration(isOpening ? openingMilliseconds : closingMilliseconds);
			animator.SetInterpolator(isOpening ? new DecelerateInterpolator(1.5f) : new AccelerateDecelerateInterpolator());
		}

		animator.Update += OnOwnMovementUpdate;
		animator.AnimationEnd += OnOwnMovementEnd;
		ownMovement = animator;
		animator.Start();
	}

	void StopOwnMovement()
	{
		var animator = ownMovement;
		ownMovement = null;
		animator?.Cancel();
	}

	void OnOwnMovementUpdate(object? sender, ValueAnimator.AnimatorUpdateEventArgs e)
	{
		if (e.Animation.AnimatedValue is Java.Lang.Integer height)
		{
			CurrentHeight = height.IntValue();
			snackbarView.Invalidate();
		}
	}

	void OnOwnMovementEnd(object? sender, EventArgs e)
	{
		ownMovement = null;
		snackbarView.Invalidate();
	}
}
