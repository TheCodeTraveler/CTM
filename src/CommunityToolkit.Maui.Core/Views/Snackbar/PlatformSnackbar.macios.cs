namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// UIView for Snackbar on iOS
/// </summary>
public class PlatformSnackbar : PlatformToast
{
	// The paddings of Material's snackbar, in points
	const double messageSidePadding = 8;
	const double messageVerticalPadding = 15.5;
	const double extraVerticalPaddingForSeveralLines = 1.5;
	const double actionSidePadding = 8;
	const double actionVerticalPadding = 10;
	const double minimumActionSize = 48;
	const double actionLetterSpacingPerPointOfFont = 0.0893;
	const double maximumWidthOfActionBesideWrappedMessage = 128;

	// Below the compression resistance of the message, as the minimum height of the AlertView: out of room, the snackbar changes sides
	const float priorityOfMinimumHeight = 700;

	// Below required, so that an action wider than the screen is shortened and does not leave it
	const float priorityOfActionWidth = (float)UILayoutPriority.Required - 1;

	readonly PaddedButton? actionButton;
	readonly string actionButtonText;
	readonly UIColor actionTextColor;
	readonly UIFont actionButtonFont;

	/// <summary>
	/// Initialize <see cref="PlatformSnackbar"/>
	/// </summary>
	/// <param name="message">Snackbar Message Text</param>
	/// <param name="backgroundColor">Snackbar Background Color</param>
	/// <param name="cornerRadius">Snackbar Corner Radius</param>
	/// <param name="textColor">Snackbar Text Color</param>
	/// <param name="textFont">Snackbar Text Font</param>
	/// <param name="characterSpacing">Snackbar Character Spacing, in the unit of <see cref="PlatformToast.CharacterSpacing"/></param>
	/// <param name="actionButtonText">Snackbar Action Button Text</param>
	/// <param name="actionTextColor">Snackbar Action Button Text Color</param>
	/// <param name="actionButtonFont">Snackbar Action Button Font</param>
	/// <param name="padding">Snackbar Padding</param>
	public PlatformSnackbar(
		string message,
		UIColor backgroundColor,
		CGRect cornerRadius,
		UIColor textColor,
		UIFont textFont,
		double characterSpacing,
		string actionButtonText,
		UIColor actionTextColor,
		UIFont actionButtonFont,
		nfloat padding)
		: base(message, backgroundColor, cornerRadius, textColor, textFont, characterSpacing, GetMessagePadding(padding), true, extraVerticalPaddingForSeveralLines)
	{
		this.actionButtonText = actionButtonText ?? string.Empty;
		this.actionTextColor = actionTextColor;
		this.actionButtonFont = actionButtonFont;

		// As on Android, an empty text shows no button
		if (string.IsNullOrEmpty(actionButtonText))
		{
			return;
		}

		actionButton = new PaddedButton(
			(nfloat)actionSidePadding + padding,
			(nfloat)actionVerticalPadding + padding,
			(nfloat)actionSidePadding + padding,
			(nfloat)actionVerticalPadding + padding);
		actionButton.SetContentCompressionResistancePriority(priorityOfActionWidth, UILayoutConstraintAxis.Horizontal);
		actionButton.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
		actionButton.WidthAnchor.ConstraintGreaterThanOrEqualTo((nfloat)minimumActionSize).Active = true;
		var minimumHeightConstraint = actionButton.HeightAnchor.ConstraintGreaterThanOrEqualTo((nfloat)minimumActionSize);
		minimumHeightConstraint.Priority = priorityOfMinimumHeight;
		minimumHeightConstraint.Active = true;

		actionButton.TitleLabel.Font = actionButtonFont;
		actionButton.TitleLabel.LineBreakMode = UILineBreakMode.TailTruncation;
		actionButton.SetAttributedTitle(CreateActionTitle(actionButtonText, actionTextColor, actionButtonFont), UIControlState.Normal);

		actionButton.TouchUpInside += ActionButton_TouchUpInside;
		AlertView.AddChild(actionButton);
		PlaceLongActionBelowMessage(message, actionButton.IntrinsicContentSize.Width);
	}

	/// <summary>
	/// Action that executes when the user clicks the Snackbar Action Button 
	/// </summary>
	public Action? Action { get; init; }

	/// <summary>
	/// Text Displayed on Action Button
	/// </summary>
	public string ActionButtonText
	{
		get => actionButtonText;
	}

	/// <summary>
	/// Action Button Text Color
	/// </summary>
	public UIColor ActionTextColor
	{
		get => actionTextColor;
	}

	/// <summary>
	/// Action Button Font
	/// </summary>
	public UIFont ActionButtonFont
	{
		get => actionButtonFont;
	}

	/// <summary>
	/// Dispose <see cref="PlatformSnackbar"/>
	/// </summary>
	/// <param name="isDisposing"></param>
	protected override void Dispose(bool isDisposing)
	{
		if (isDisposing && actionButton is not null)
		{
			actionButton.TouchUpInside -= ActionButton_TouchUpInside;
		}

		base.Dispose(isDisposing);
	}

	static UIEdgeInsets GetMessagePadding(nfloat padding) => new(
		(nfloat)messageVerticalPadding + padding,
		(nfloat)messageSidePadding + padding,
		(nfloat)messageVerticalPadding + padding,
		(nfloat)messageSidePadding + padding);

	static NSAttributedString CreateActionTitle(string text, UIColor color, UIFont font)
	{
		var title = new NSMutableAttributedString(text, new UIStringAttributes
		{
			Font = font,
			ForegroundColor = color
		});

		// Not after the last letter, where it would move the text away from the edge of the button
		if (title.Length > 1)
		{
			var spacing = new UIStringAttributes { KerningAdjustment = (float)(actionLetterSpacingPerPointOfFont * font.PointSize) };
			title.AddAttributes(spacing, new NSRange(0, title.Length - 1));
		}

		return title;
	}

	// Material moves a wide action below a message that does not fit on one line beside it
	void PlaceLongActionBelowMessage(string message, nfloat actionWidth)
	{
		if (actionWidth > maximumWidthOfActionBesideWrappedMessage)
		{
			AlertView.MinimumWidthForActionBesideMessage = message.Contains('\n', StringComparison.Ordinal)
				? nfloat.MaxValue
				: AlertView.Children[0].IntrinsicContentSize.Width + actionWidth + (2 * AlertView.Style.ContentInset);
		}
	}

	void ActionButton_TouchUpInside(object? sender, EventArgs e)
	{
		// The second tap of a double tap then ends on the snackbar: neither the action nor the page gets it
		if (sender is UIButton button)
		{
			button.UserInteractionEnabled = false;
		}

		Action?.Invoke();

		// Does nothing when the Action has dismissed the alert already
		Dismiss();
	}
}
