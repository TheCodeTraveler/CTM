using CoreText;
using Microsoft.Maui.Platform;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// Toast for iOS + MacCatalyst
/// </summary>
public class PlatformToast : Alert, IDisposable
{
	internal const float DefaultPadding = 10;

	const float spacingBesideTheIcon = 10;
	const float spacingBeforeTheIcon = 16;

	readonly PaddedLabel messageLabel;

	bool isDisposed;

	/// <summary>
	/// Initialize <see cref="PlatformToast"/>
	/// </summary>
	/// <param name="message">Toast Message</param>
	/// <param name="backgroundColor">Toast Background Color</param>
	/// <param name="cornerRadius">Toast Border Corner Radius</param>
	/// <param name="textColor">Toast Text Color</param>
	/// <param name="font">Toast Font</param>
	/// <param name="characterSpacing">Toast Message Character Spacing, in the unit of <see cref="CharacterSpacing"/></param>
	/// <param name="padding">Toast Padding</param>
	/// <param name="shouldFillAndExpandHorizontally">
	/// Should stretch container horizontally to fit the screen. When false, the toast shows the app icon and at most two lines, and lets taps through.
	/// </param>
	public PlatformToast(
		string message,
		UIColor backgroundColor,
		CGRect cornerRadius,
		UIColor textColor,
		UIFont font,
		double characterSpacing,
		nfloat padding,
		bool shouldFillAndExpandHorizontally = false)
		: this(message, backgroundColor, cornerRadius, textColor, font, characterSpacing, GetEqualInsets(padding + DefaultPadding), shouldFillAndExpandHorizontally)
	{
	}

	internal PlatformToast(
		string message,
		UIColor backgroundColor,
		CGRect cornerRadius,
		UIColor textColor,
		UIFont font,
		double characterSpacing,
		UIEdgeInsets messagePadding,
		bool shouldFillAndExpandHorizontally = false,
		double extraVerticalPaddingForSeveralLines = 0) : base(shouldFillAndExpandHorizontally)
	{
		// As on Android, only the toast shows the icon of the app
		var appIconView = shouldFillAndExpandHorizontally ? null : AppIconView.Create();
		if (appIconView is not null)
		{
			messagePadding = GetPaddingNextToTheIcon(messagePadding);
		}

		messageLabel = new PaddedLabel(messagePadding.Left, messagePadding.Top, messagePadding.Right, messagePadding.Bottom)
		{
			Lines = new IntPtr(0),
			ExtraVerticalPaddingForSeveralLines = (nfloat)extraVerticalPaddingForSeveralLines
		};

		Message = message;
		TextColor = textColor;
		Font = font;
		CharacterSpacing = characterSpacing;

		// After the attributed text of the character spacing, which replaces the line break mode: without it a cut message ends without "…"
		messageLabel.LineBreakMode = UILineBreakMode.TailTruncation;

		// A Mac would else squeeze the letters of the cut line closer together than those of the line above it
		messageLabel.AllowsDefaultTighteningForTruncation = false;

		AlertView.VisualOptions.BackgroundColor = backgroundColor;
		AlertView.VisualOptions.CornerRadius = cornerRadius;
		AlertView.AnnouncedText = message;
		if (appIconView is not null)
		{
			AlertView.AddChild(appIconView);
		}

		AlertView.AddChild(messageLabel);

		if (shouldFillAndExpandHorizontally)
		{
			AlertView.Style = AlertViewStyle.CreateSnackbar();
			return;
		}

		// As Android's toast: two lines at most, and taps go to the page
		var toastStyle = AlertViewStyle.CreateToast();
		AlertView.Style = appIconView is null ? toastStyle : toastStyle with { LeadingContentInset = spacingBeforeTheIcon };
		AlertView.UserInteractionEnabled = false;
		messageLabel.Lines = 2;

		// Android's toast is a window of its own. UIKit adds a page that is presented later above this view
		AlertView.Layer.ZPosition = 1;
	}

	/// <summary>
	/// Finalizer for <see cref="PlatformToast"/>
	/// </summary>
	~PlatformToast() => Dispose(false);

	/// <summary>
	/// Toast Message
	/// </summary>
	public string Message
	{
		get => messageLabel.Text ??= string.Empty;
		private init => messageLabel.Text = value;
	}

	/// <summary>
	/// Toast Text Color
	/// </summary>
	public UIColor TextColor
	{
		get => messageLabel.TextColor ??= AlertDefaults.TextColor.ToPlatform();
		private init => messageLabel.TextColor = value;
	}

	/// <summary>
	/// Toast Font
	/// </summary>
	public UIFont Font
	{
		get => messageLabel.Font;
		private init => messageLabel.Font = value;
	}

	/// <summary>
	/// Toast message character spacing, applied as the kerning of the message, in points: 100 times the value divided by the point size of
	/// <see cref="Font"/> (no kerning when that point size is 0), so 1 with a 20-point font kerns by 5 points
	/// </summary>
	/// <remarks>
	/// This is not the unit of the CharacterSpacing of a .NET MAUI Label, which iOS and Mac Catalyst apply as a kerning of that many points.
	/// </remarks>
	public double CharacterSpacing
	{
		init
		{
			var em = Font.PointSize > 0 ? GetEmFromPx(Font.PointSize, value) : 0;
			messageLabel.AttributedText = new NSAttributedString(Message, new CTStringAttributes() { KerningAdjustment = (float)em });
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc />
	protected virtual void Dispose(bool isDisposing)
	{
		if (!isDisposed)
		{
			if (isDisposing)
			{
				messageLabel.Dispose();
			}

			isDisposed = true;
		}
	}

	static UIEdgeInsets GetPaddingNextToTheIcon(UIEdgeInsets padding) =>
		UIApplication.SharedApplication.UserInterfaceLayoutDirection is UIUserInterfaceLayoutDirection.RightToLeft
			? new(padding.Top, padding.Left, padding.Bottom, spacingBesideTheIcon)
			: new(padding.Top, spacingBesideTheIcon, padding.Bottom, padding.Right);

	static UIEdgeInsets GetEqualInsets(nfloat inset) => new(inset, inset, inset, inset);

	static nfloat GetEmFromPx(nfloat defaultFontSize, double currentValue) => 100 * (nfloat)currentValue / defaultFontSize;
}