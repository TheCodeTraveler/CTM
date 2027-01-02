namespace CommunityToolkit.Maui.Core.Views;

// The app's icon as Android's toast shows it: a circle of 24 points
sealed class AppIconView : UIImageView
{
	const double iconSize = 24;

	AppIconView(UIImage icon) : base(icon)
	{
		ContentMode = UIViewContentMode.ScaleAspectFill;
		ClipsToBounds = true;
		Layer.CornerRadius = (nfloat)(iconSize / 2);
#if MACCATALYST
		// A Mac icon stands in a margin, 824 of 1024 wide: without it, the icon fills the circle, as on iOS
		Layer.ContentsRect = new CGRect(100.0 / 1024, 100.0 / 1024, 824.0 / 1024, 824.0 / 1024);
#endif

		SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
		SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
	}

	// Not the size of the image, which a UIImageView reports: AlertView adds up these sizes to find the width of the toast
	public override CGSize IntrinsicContentSize => new(iconSize, iconSize);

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