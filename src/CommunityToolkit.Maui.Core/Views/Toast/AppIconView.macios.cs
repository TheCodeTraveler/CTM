namespace CommunityToolkit.Maui.Core.Views;

// The app's icon where Android's toast shows it: a circle of 24 points, 16 from the leading edge
sealed class AppIconView : UIView
{
	const double leadingSpacing = 16;
	const double iconSize = 24;

	AppIconView(UIImage icon)
	{
		var imageView = new UIImageView(icon)
		{
			ContentMode = UIViewContentMode.ScaleAspectFill,
			ClipsToBounds = true,
			TranslatesAutoresizingMaskIntoConstraints = false
		};
		imageView.Layer.CornerRadius = (nfloat)(iconSize / 2);
#if MACCATALYST
		// A Mac icon stands in a margin, 824 of 1024 wide: without it, the icon fills the circle, as on iOS
		imageView.Layer.ContentsRect = new CGRect(100.0 / 1024, 100.0 / 1024, 824.0 / 1024, 824.0 / 1024);
#endif
		AddSubview(imageView);

		imageView.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, (nfloat)leadingSpacing).Active = true;
		imageView.CenterYAnchor.ConstraintEqualTo(CenterYAnchor).Active = true;
		imageView.WidthAnchor.ConstraintEqualTo((nfloat)iconSize).Active = true;
		imageView.HeightAnchor.ConstraintEqualTo((nfloat)iconSize).Active = true;

		SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
		SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
	}

	public override CGSize IntrinsicContentSize => new(leadingSpacing + iconSize, iconSize);

	public static AppIconView? Create() => GetPrimaryAppIcon() is UIImage icon ? new AppIconView(icon) : null;

	// Android's toast shows the icon of the application, also when a launcher alias shows another one: so no alternate icon here
	static UIImage? GetPrimaryAppIcon()
	{
		var info = NSBundle.MainBundle.InfoDictionary;

		// An iOS app lists the images of its icon
		if (info?["CFBundleIcons"] is NSDictionary icons
			&& icons["CFBundlePrimaryIcon"] is NSDictionary primaryIcon
			&& primaryIcon["CFBundleIconFiles"] is NSArray { Count: > 0 } iconFiles)
		{
			return UIImage.FromBundle($"{iconFiles.GetItem<NSString>(iconFiles.Count - 1)}");
		}

		// A Mac Catalyst app names one icon file, which UIKit finds only with its extension
		return info?["CFBundleIconFile"] is NSString iconFile
			? UIImage.FromBundle($"{Path.GetFileNameWithoutExtension((string)iconFile)}.icns")
			: null;
	}
}
