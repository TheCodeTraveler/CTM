namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// <see cref="UILabel"/> with Left, Top, Right and Bottom Padding
/// </summary>
/// <remarks>
/// Initialize <see cref="PaddedLabel"/>
/// </remarks>
public class PaddedLabel(nfloat leftPadding, nfloat topPadding, nfloat rightPadding, nfloat bottomPadding) : UILabel
{
	/// <summary>
	/// Left Padding
	/// </summary>
	public nfloat LeftPadding { get; } = leftPadding;

	/// <summary>
	/// Top Padding
	/// </summary>
	public nfloat TopPadding { get; } = topPadding;

	/// <summary>
	/// Right Padding
	/// </summary>
	public nfloat RightPadding { get; } = rightPadding;

	/// <summary>
	/// Bottom Padding
	/// </summary>
	public nfloat BottomPadding { get; } = bottomPadding;

	/// <inheritdoc/>
	public override CGSize IntrinsicContentSize
	{
		get
		{
			var textSize = GetTextSize();
			var extraVerticalPadding = textSize.Height > 1.5 * Font.LineHeight ? 2 * ExtraVerticalPaddingForSeveralLines : 0;

			return new CGSize(textSize.Width + LeftPadding + RightPadding, textSize.Height + TopPadding + BottomPadding + extraVerticalPadding);
		}
	}

	// Android's snackbar pads a message of several lines more than one of a single line
	internal nfloat ExtraVerticalPaddingForSeveralLines
	{
		get;
		set
		{
			field = value;
			InvalidateIntrinsicContentSize();
		}
	}

	/// <inheritdoc/>
	public override void LayoutSubviews()
	{
		// UIKit does not always wrap again when the label is only a little narrower than its text
		if (Bounds.Width < IntrinsicContentSize.Width - 0.1 && PreferredMaxLayoutWidth != Bounds.Width)
		{
			PreferredMaxLayoutWidth = Bounds.Width;
		}

		base.LayoutSubviews();
	}

	/// <inheritdoc/>
	public override void DrawText(CGRect rect)
	{
		var insets = new UIEdgeInsets(TopPadding, LeftPadding, BottomPadding, RightPadding);
		base.DrawText(insets.InsetRect(rect));
	}

	/// <inheritdoc/>
	public override CGRect TextRectForBounds(CGRect bounds, nint numberOfLines)
	{
		var insets = new UIEdgeInsets(TopPadding, LeftPadding, BottomPadding, RightPadding);
		return base.TextRectForBounds(insets.InsetRect(bounds), numberOfLines);
	}

	// UILabel wraps at PreferredMaxLayoutWidth without taking the padding off, and would then cut text that does not fit beside it
	CGSize GetTextSize()
	{
		var widthForText = PreferredMaxLayoutWidth - LeftPadding - RightPadding;
		var unbounded = new CGRect(0, 0, nfloat.MaxValue, nfloat.MaxValue);
		if (Lines == 1 || PreferredMaxLayoutWidth <= 0 || base.TextRectForBounds(unbounded, 1).Width <= widthForText)
		{
			return base.IntrinsicContentSize;
		}

		var wrappedText = base.TextRectForBounds(new CGRect(0, 0, widthForText, nfloat.MaxValue), Lines);

		// As on Android, text that wraps takes the whole width, so the label does not narrow to its longest line and wrap again
		return new CGSize(widthForText, wrappedText.Height);
	}
}