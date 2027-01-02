namespace CommunityToolkit.Maui.Core.Views;

readonly record struct AlertShadow(float Opacity, CGSize Offset, nfloat Radius);

// The shadow falls PerPointFromTheTop * (bottom edge in the window) + AtTheTop points down, but at most MaximumOffset
readonly record struct AlertShadowByBottomEdge(double PerPointFromTheTop, double AtTheTop, double MaximumOffset);

readonly record struct AlertFade(double Delay, double Duration);

readonly record struct AlertScale(nfloat Smallest, double Duration, CGPoint FirstControlPoint, CGPoint SecondControlPoint);

// What AlertView does differently for a snackbar and a toast. The numbers are those of Android 16
sealed record AlertViewStyle
{
	public required nfloat SpacingAboveSafeArea { get; init; }
	public required nfloat SpacingBesideSafeArea { get; init; }
	public required nfloat ContentInset { get; init; }
	public required nfloat LeadingContentInset { get; init; }
	public required nfloat MinimumHeight { get; init; }
	public nfloat? MaximumWidth { get; init; }
	public nfloat? MinimumWidthInWideWindow { get; init; }
	public nfloat? MaximumWidthInWideWindow { get; init; }
	public required AlertShadow Shadow { get; init; }
	public AlertShadowByBottomEdge? ShadowByBottomEdge { get; init; }
	public required AlertAnimation Appearing { get; init; }
	public required AlertAnimation Disappearing { get; init; }
	public double SecondsBeforeDurationStarts { get; init; }

	// Android's snackbar skips its animations while a screen reader is on. Its system toast does not
	public bool SkipsAnimationWithScreenReader { get; init; }

	// A snackbar's action stays at the trailing edge, and a toast's text right beside its icon
	public UIStackViewDistribution Distribution { get; init; } = UIStackViewDistribution.EqualSpacing;

	public static AlertViewStyle CreateSnackbar() => new()
	{
		SpacingAboveSafeArea = 8,
		SpacingBesideSafeArea = 8,
		ContentInset = 8,
		LeadingContentInset = 8,
		MinimumHeight = 48,
		MinimumWidthInWideWindow = 320,
		MaximumWidthInWideWindow = 576,
		Shadow = new AlertShadow(0.23f, new CGSize(0, 8), 5.5f),
		ShadowByBottomEdge = new AlertShadowByBottomEdge(0.0123, -2.6, 8.4),
		Appearing = new AlertAnimation(
			new AlertFade(0, 0.35),
			Scale: new AlertScale(0.8f, 0.35, new CGPoint(0, 0), new CGPoint(0.2, 1))),
		Disappearing = new AlertAnimation(new AlertFade(0, 0.2)),
		SecondsBeforeDurationStarts = 0.35,
		SkipsAnimationWithScreenReader = true
	};

	public static AlertViewStyle CreateToast() => new()
	{
		SpacingAboveSafeArea = 48,
		SpacingBesideSafeArea = 16,

		// The toast's label has all of its padding
		ContentInset = 0,
		LeadingContentInset = 0,
		MinimumHeight = 44,
		MaximumWidth = 320,
		MaximumWidthInWideWindow = 580,
		Distribution = UIStackViewDistribution.Fill,
		Shadow = new AlertShadow(0.22f, new CGSize(0, 2.5), 1.75f),
		Appearing = new AlertAnimation(
			new AlertFade(0, 0.066),
			new AlertFade(0.05, 0.283),
			new AlertScale(0.9f, 0.333, new CGPoint(0, 0), new CGPoint(0, 1))),
		Disappearing = new AlertAnimation(
			new AlertFade(0.15, 0.1),
			new AlertFade(0, 0.166),
			new AlertScale(0.9f, 0.25, new CGPoint(0.3, 0), new CGPoint(1, 1)))
	};
}

sealed record AlertAnimation(AlertFade Fade, AlertFade? TextFade = null, AlertScale? Scale = null);