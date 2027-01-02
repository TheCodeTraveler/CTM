using CommunityToolkit.Maui.Core.Extensions;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// <see cref="UIView"/> for <see cref="Alert"/>
/// </summary>
/// <param name="shouldFillAndExpandHorizontally">Should stretch container horizontally to fit the screen</param>
public partial class AlertView(bool shouldFillAndExpandHorizontally) : UIView
{
	// Android ends the message 2 above the box of an action below it. Both insets of a message of several lines are 17
	const double spacingAboveActionBelowMessage = -15;

	// Between the hugging of the message, which must not narrow the view, and its compression resistance, so that long text widens it
	const float priorityOfMinimumWidthInWideWindow = 500;

	const float priorityOfWidthOfTextThatWraps = (float)UILayoutPriority.Required - 1;

	// UIKit sends no taps to a view whose alpha is 0.01 or less, and they would reach the page behind a leaving alert
	const double alphaOfViewThatStillTakesTaps = 0.011;

	readonly List<UIView> children = [];
	readonly bool shouldFillAndExpandHorizontally = shouldFillAndExpandHorizontally;

	bool isWideWindow;
	nfloat widthOfLastLayout;

	/// <summary>
	/// Parent UIView: the key window, or the window of the anchor once the <see cref="Alert"/> is shown
	/// </summary>
	public UIView ParentView { get; private set; } = Microsoft.Maui.Platform.UIApplicationExtensions.GetKeyWindow(UIApplication.SharedApplication) ?? throw new InvalidOperationException("KeyWindow is not found");

	/// <summary>
	/// PopupView Children
	/// </summary>
	public IReadOnlyList<UIView> Children => children;

	/// <summary>
	/// <see cref="AlertViewVisualOptions"/>
	/// </summary>
	public AlertViewVisualOptions VisualOptions { get; } = new();

	/// <summary>
	/// <see cref="UIView"/> above which <see cref="AlertView"/> appears. When null, <see cref="AlertView"/> appears at the bottom of the screen.
	/// </summary>
	/// <remarks>
	/// The view appears 8 points above the top edge of its anchor when the anchor is visible on the screen and the whole view fits above it. Otherwise it
	/// appears where it goes without an anchor: at the bottom of the screen, or above a docked software keyboard. It stays there when the page scrolls
	/// or changes its layout, when the anchor moves or is removed, and when another page is shown. It is placed again, by the same rule, only when the
	/// window is rotated or resized, or when the software keyboard opens, changes its height or closes. A message that is too long for the room above
	/// the anchor is shown at the bottom of the screen. The view does not stay above a floating or split keyboard on an iPad.
	/// </remarks>
	public UIView? AnchorView { get; set; }

	internal AlertViewStyle Style { get; set; } = AlertViewStyle.CreateSnackbar() with { MinimumWidthInWideWindow = null, MaximumWidthInWideWindow = null };

	// Below this width, the action goes under the message. 0: it is always beside it
	internal nfloat MinimumWidthForActionBesideMessage { get; set; }

	internal string? AnnouncedText { get; set; }

	internal Func<bool> IsScreenReaderRunning { get; set; } = static () => UIAccessibility.IsVoiceOverRunning;

	internal Func<bool> IsReduceMotionEnabled { get; set; } = static () => UIAccessibility.IsReduceMotionEnabled;

	internal bool IsShownWithoutAnimation => Style.SkipsAnimationWithScreenReader && IsScreenReaderRunning();

	/// <summary>
	/// Container of <see cref="AlertView"/>
	/// </summary>
	protected UIStackView Container { get; } = new()
	{
		Alignment = UIStackViewAlignment.Center,
		Distribution = UIStackViewDistribution.EqualSpacing,
		Axis = UILayoutConstraintAxis.Horizontal,
		TranslatesAutoresizingMaskIntoConstraints = false
	};

	/// <summary>
	/// Dismisses the Popup from the screen
	/// </summary>
	public void Dismiss() => RemoveFromSuperview();

	/// <summary>
	/// Adds a <see cref="UIView"/> to <see cref="Children"/>
	/// </summary>
	/// <param name="child"></param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="child"/> is null.</exception>
	public void AddChild(UIView child)
	{
		ArgumentNullException.ThrowIfNull(child);

		children.Add(child);
		Container.AddArrangedSubview(child);
	}

	/// <inheritdoc />
	public override void LayoutSubviews()
	{
		WrapMessageAgainIfTheWidthChanged();
		PlaceAction();
		base.LayoutSubviews();
		PlaceAgainIfTheSafeAreaChanged();
		UpdateShadowOffset();
	}

	// Android's light is above the screen: the lower a snackbar is, the further its shadow falls. Measured on Android 16
	internal void UpdateShadowOffset()
	{
		if (Style.ShadowByBottomEdge is not AlertShadowByBottomEdge shadow)
		{
			return;
		}

		// Not Frame, which is the drawn box while the view grows
		var bottom = Center.Y + (Bounds.Height / 2);
		Layer.ShadowOffset = new CGSize(0, Math.Min(shadow.MaximumOffset, (shadow.PerPointFromTheTop * bottom) + shadow.AtTheTop));
	}

	// Changes only alpha and transform, so it needs no layout: Show can run while UIKit lays out the page
	internal void Appear(Action handleAppeared)
	{
		if (IsShownWithoutAnimation)
		{
			handleAppeared();
			return;
		}

		Alpha = 0;
		if (Style.Appearing.TextFade is not null)
		{
			Container.Alpha = 0;
		}

		if (Style.Appearing.Scale is AlertScale scale && !IsReduceMotionEnabled())
		{
			Transform = CGAffineTransform.MakeScale(scale.Smallest, scale.Smallest);
		}

		Play(Style.Appearing, alpha: 1, CGAffineTransform.MakeIdentity(), handleAppeared);
	}

	internal void Disappear(Action handleDisappeared)
	{
		// Without a window there is nothing to see, and UIKit must not keep the caller waiting
		if (Window is null || IsShownWithoutAnimation)
		{
			Dismiss();
			handleDisappeared();
			return;
		}

		var smallest = Style.Disappearing.Scale?.Smallest ?? 1;
		Play(Style.Disappearing, (nfloat)alphaOfViewThatStillTakesTaps, CGAffineTransform.MakeScale(smallest, smallest), () =>
		{
			Dismiss();
			handleDisappeared();
		});
	}

	void Play(AlertAnimation animation, nfloat alpha, CGAffineTransform transform, Action handleEnded)
	{
		// Without AllowUserInteraction, UIKit ignores taps on a snackbar's action while it appears
		const UIViewAnimationOptions options = UIViewAnimationOptions.CurveLinear | UIViewAnimationOptions.BeginFromCurrentState | UIViewAnimationOptions.AllowUserInteraction;

		// Container and not the label: Toast.Dispose can dispose the label while the toast is shown
		if (animation.TextFade is AlertFade textFade)
		{
			UIView.Animate(textFade.Duration, textFade.Delay, options, () => Container.Alpha = alpha, static () => { });
		}

		UIView.Animate(animation.Fade.Duration, animation.Fade.Delay, options, () => Alpha = alpha, handleEnded);

		if (animation.Scale is not AlertScale scale || IsReduceMotionEnabled())
		{
			return;
		}

		var animator = new UIViewPropertyAnimator(scale.Duration, new UICubicTimingParameters(scale.FirstControlPoint, scale.SecondControlPoint));
		animator.AddAnimations(() => Transform = transform);
		animator.StartAnimation();
	}

	// UIKit can keep the width that it wrapped the message at when the view gets wider
	void WrapMessageAgainIfTheWidthChanged()
	{
		if (Bounds.Width == widthOfLastLayout)
		{
			return;
		}

		widthOfLastLayout = Bounds.Width;

		// Snackbar.Dispose disposes the message label, also while the snackbar is shown
		if (children.OfType<PaddedLabel>().FirstOrDefault() is PaddedLabel messageLabel && messageLabel.Handle != ObjCRuntime.NativeHandle.Zero)
		{
			messageLabel.PreferredMaxLayoutWidth = 0;
		}
	}

	// Only changes Container: Snackbar.Dispose disposes the message label, also while the snackbar is shown
	void PlaceAction()
	{
		// An alert that waits for another one is in the window without its content, and Setup would undo part of this.
		// Without a long action, a derived class keeps the axis that it gave the Container
		if (Container.Superview is null || MinimumWidthForActionBesideMessage <= 0)
		{
			return;
		}

		var axis = !isWideWindow && Bounds.Width < MinimumWidthForActionBesideMessage
			? UILayoutConstraintAxis.Vertical
			: UILayoutConstraintAxis.Horizontal;

		if (axis == Container.Axis)
		{
			return;
		}

		var isBelow = axis is UILayoutConstraintAxis.Vertical;
		Container.Axis = axis;
		Container.Alignment = isBelow ? UIStackViewAlignment.Trailing : UIStackViewAlignment.Center;
		Container.Distribution = isBelow ? UIStackViewDistribution.Fill : UIStackViewDistribution.EqualSpacing;
		Container.Spacing = isBelow ? (nfloat)spacingAboveActionBelowMessage : 0;
	}

	void SetHorizontalConstraints()
	{
		isWideWindow = ParentView.Bounds.Width >= 600 && ParentView.TraitCollection.VerticalSizeClass is not UIUserInterfaceSizeClass.Compact;
		var maximumWidth = isWideWindow ? Style.MaximumWidthInWideWindow ?? Style.MaximumWidth : Style.MaximumWidth;
		var fitsItsText = !shouldFillAndExpandHorizontally || (isWideWindow && Style.MaximumWidthInWideWindow is not null);

		// Material pads several lines more than one line only on a phone
		if (isWideWindow && children.OfType<PaddedLabel>().FirstOrDefault() is PaddedLabel messageLabel)
		{
			messageLabel.ExtraVerticalPaddingForSeveralLines = 0;
		}

		if (fitsItsText)
		{
			LeadingAnchor.ConstraintGreaterThanOrEqualTo(ParentView.SafeLeadingAnchor(), Style.SpacingBesideSafeArea).Active = true;
			TrailingAnchor.ConstraintLessThanOrEqualTo(ParentView.SafeTrailingAnchor(), -Style.SpacingBesideSafeArea).Active = true;
		}
		else
		{
			LeadingAnchor.ConstraintEqualTo(ParentView.SafeLeadingAnchor(), Style.SpacingBesideSafeArea).Active = true;
			TrailingAnchor.ConstraintEqualTo(ParentView.SafeTrailingAnchor(), -Style.SpacingBesideSafeArea).Active = true;
		}

		if (maximumWidth is nfloat maximum)
		{
			WidthAnchor.ConstraintLessThanOrEqualTo(maximum).Active = true;

			// As on Android, text that wraps takes the whole width. A UILabel would shrink to its longest line
			if (children.Sum(static child => child.IntrinsicContentSize.Width) + Style.LeadingContentInset + Style.ContentInset > maximum)
			{
				var widthConstraint = WidthAnchor.ConstraintEqualTo(maximum);
				widthConstraint.Priority = priorityOfWidthOfTextThatWraps;
				widthConstraint.Active = true;
			}
		}

		if (isWideWindow && Style.MinimumWidthInWideWindow is nfloat minimum)
		{
			var minimumWidthConstraint = WidthAnchor.ConstraintEqualTo(minimum);
			minimumWidthConstraint.Priority = priorityOfMinimumWidthInWideWindow;
			minimumWidthConstraint.Active = true;
		}

		CenterXAnchor.ConstraintEqualTo(ParentView.SafeCenterXAnchor()).Active = true;
	}

	// The height is on Container, because Container is what the placement measures
	void SetContainerConstraints()
	{
		Container.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Style.LeadingContentInset).Active = true;
		Container.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Style.ContentInset).Active = true;
		Container.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
		Container.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
		Container.HeightAnchor.ConstraintGreaterThanOrEqualTo(Style.MinimumHeight).Active = true;
	}

	void Initialize()
	{
		TranslatesAutoresizingMaskIntoConstraints = false;
		Container.Distribution = Style.Distribution;
		AddSubview(Container);

		// A message with short lines would otherwise sit at the trailing side above its action
		if (MinimumWidthForActionBesideMessage > 0)
		{
			Container.ArrangedSubviews[0].LeadingAnchor.ConstraintEqualTo(Container.LeadingAnchor).Active = true;
		}

		// No shadow path: Core Animation takes the shape from the drawn box, so it fits every corner radius and follows a rotation
		Layer.ShadowColor = UIColor.Black.CGColor;

		// Without a box, the shadow would take the shape of the letters
		Layer.ShadowOpacity = VisualOptions.BackgroundColor.CGColor.Alpha > 0 ? Style.Shadow.Opacity : 0;
		Layer.ShadowOffset = Style.Shadow.Offset;
		Layer.ShadowRadius = Style.Shadow.Radius;

		var subView = new RoundedView(
			VisualOptions.CornerRadius.X,
			VisualOptions.CornerRadius.Y,
			VisualOptions.CornerRadius.Width,
			VisualOptions.CornerRadius.Height)
		{
			BackgroundColor = VisualOptions.BackgroundColor,
			AutoresizingMask = UIViewAutoresizing.FlexibleHeight | UIViewAutoresizing.FlexibleWidth
		};
		InsertSubview(subView, atIndex: 0);
	}
}