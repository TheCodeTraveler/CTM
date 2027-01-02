using CommunityToolkit.Maui.Core.Extensions;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// <see cref="UIView"/> for <see cref="Alert"/>
/// </summary>
/// <param name="shouldFillAndExpandHorizontally">Should stretch container horizontally to fit the screen</param>
public partial class AlertView(bool shouldFillAndExpandHorizontally) : UIView
{
	const int spacingBesideSafeArea = 10;

	readonly List<UIView> children = [];
	readonly bool shouldFillAndExpandHorizontally = shouldFillAndExpandHorizontally;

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
	/// <see cref="UIView"/> on which Alert will appear. When null, off the screen when the alert is shown, or without enough room next to it,
	/// <see cref="AlertView"/> will appear at the bottom of the screen. An anchor that was off the screen is used once it comes onto the screen.
	/// The view stays above a docked software keyboard, but not above a floating or split keyboard on an iPad.
	/// </summary>
	public UIView? AnchorView { get; set; }

	internal AlertViewStyle Style { get; set; } = AlertViewStyle.CreateSnackbar() with { MinimumWidthInWideWindow = null, MaximumWidthInWideWindow = null };

	/// <summary>
	/// Container of <see cref="AlertView"/>
	/// </summary>
	protected UIStackView Container { get; } = new()
	{
		Alignment = UIStackViewAlignment.Fill,
		Distribution = UIStackViewDistribution.EqualSpacing,
		Axis = UILayoutConstraintAxis.Horizontal,
		TranslatesAutoresizingMaskIntoConstraints = false
	};

	/// <summary>
	/// Dismisses the Popup from the screen
	/// </summary>
	public void Dismiss()
	{
		StopFollowingAnchor();
		RemoveFromSuperview();
	}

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
		base.LayoutSubviews();
		PlaceAgainIfTheSafeAreaChanged();
	}

	void SetHorizontalConstraints()
	{
		if (shouldFillAndExpandHorizontally)
		{
			LeadingAnchor.ConstraintEqualTo(ParentView.SafeLeadingAnchor(), spacingBesideSafeArea).Active = true;
			TrailingAnchor.ConstraintEqualTo(ParentView.SafeTrailingAnchor(), -spacingBesideSafeArea).Active = true;
		}
		else
		{
			LeadingAnchor.ConstraintGreaterThanOrEqualTo(ParentView.SafeLeadingAnchor(), spacingBesideSafeArea).Active = true;
			TrailingAnchor.ConstraintLessThanOrEqualTo(ParentView.SafeTrailingAnchor(), -spacingBesideSafeArea).Active = true;
		}

		CenterXAnchor.ConstraintEqualTo(ParentView.SafeCenterXAnchor()).Active = true;
	}

	// The height is on Container, because Container is what the placement measures
	void SetContainerConstraints()
	{
		Container.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Style.ContentInset).Active = true;
		Container.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Style.ContentInset).Active = true;
		Container.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
		Container.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
		Container.HeightAnchor.ConstraintGreaterThanOrEqualTo(Style.MinimumHeight).Active = true;
	}

	void Initialize()
	{
		TranslatesAutoresizingMaskIntoConstraints = false;
		AddSubview(Container);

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