using System.Diagnostics.CodeAnalysis;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Extensions;
using Google.Android.Material.Shape;
using Google.Android.Material.Snackbar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;
using Object = Java.Lang.Object;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

public partial class Snackbar
{
	TaskCompletionSource<bool>? dismissedTCS;

	// PlatformSnackbar is shared by every Snackbar, so another instance may have replaced the one that this instance showed
	Google.Android.Material.Snackbar.Snackbar? shownPlatformSnackbar;

	static Google.Android.Material.Snackbar.Snackbar? PlatformSnackbar { get; set; }

	/// <summary>
	/// Dispose Snackbar
	/// </summary>
	protected virtual void Dispose(bool isDisposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (isDisposing && shownPlatformSnackbar is not null)
		{
			// A later Show or Dismiss must not reach the disposed Java peer, and the snackbar that another instance showed must stay dismissable
			if (PlatformSnackbar == shownPlatformSnackbar)
			{
				PlatformSnackbar = null;
			}

			shownPlatformSnackbar.Dispose();
			shownPlatformSnackbar = null;
		}

		isDisposed = true;
	}

	// Material stays beside a bar or cutout at the side with the insets the snackbar receives. Before Android 11 the root view of .NET MAUI hides
	// them from it, so pass them on when it is attached, and after every layout pass because a rotation changes them
	static void PassWindowInsetsBeforeAndroid11(View snackbarView)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return;
		}

		snackbarView.ViewAttachedToWindow += static (_, e) => DispatchWindowInsets(e.AttachedView);

		// Android ignores a layout request that a view makes while its layout change is reported
		snackbarView.LayoutChange += static (sender, _) =>
		{
			if (sender is View view)
			{
				view.Post(() => DispatchWindowInsets(view));
			}
		};
	}

	static void DispatchWindowInsets(View snackbarView)
	{
		if (snackbarView.Parent is not View parentView
			|| parentView.RootView is not View rootView
			|| ViewCompat.GetRootWindowInsets(snackbarView) is not WindowInsetsCompat rootInsets)
		{
			return;
		}

		// Where the parent already ends above a system bar, for example in a window that fits the system windows, no inset is left. A window that
		// is panned for the keyboard moves the root view with the parent, and the pan is no free space: it goes away when the keyboard closes.
		var parentLocation = new int[2];
		parentView.GetLocationInWindow(parentLocation);
		var rootLocation = new int[2];
		rootView.GetLocationInWindow(rootLocation);
		var left = Math.Max(parentLocation[0] - rootLocation[0], 0);
		var top = Math.Max(parentLocation[1] - rootLocation[1], 0);
		var right = Math.Max(rootView.Width - left - parentView.Width, 0);
		var bottom = Math.Max(rootView.Height - top - parentView.Height, 0);

		ViewCompat.DispatchApplyWindowInsets(snackbarView, rootInsets.Inset(left, top, right, bottom));
	}

	private static partial bool IsOpening(Page modalPage) => modalPage.Handler is null;

	// Material reads 0, -1 and -2 as its LENGTH_LONG, LENGTH_SHORT and LENGTH_INDEFINITE constants and only a positive duration as a
	// number of milliseconds: a Duration below 1 ms is shown for 1 ms, so that the snackbar goes away at once, as on the other platforms
	static int GetMaterialDuration(TimeSpan duration) => (int)Math.Max(duration.TotalMilliseconds, 1);

	bool TryGetPageActiveModalPage([NotNullWhen(true)] out View? modalPage)
	{
		if (GetActiveModalPage()?.Handler?.PlatformView is View platformModalPage)
		{
			modalPage = platformModalPage;
			return true;
		}

		modalPage = null;
		return false;
	}

	View GetParentView()
	{
		if (TryGetPageActiveModalPage(out var modalPage))
		{
			return modalPage;
		}

		// The current activity can be the one of another window than the anchor's
		var anchorWindowContent = (Anchor?.Handler?.PlatformView as View)?.RootView?.FindViewById(Android.Resource.Id.Content);

		return anchorWindowContent ?? Platform.CurrentActivity?.Window?.DecorView.FindViewById(Android.Resource.Id.Content) ?? throw new NotSupportedException("Unable to retrieve Snackbar parent");
	}

	async Task DismissPlatform(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		if (PlatformSnackbar is null)
		{
			dismissedTCS = null;
			return;
		}

		if (!PlatformSnackbar.IsPeerDisposed())
		{
			PlatformSnackbar.Dismiss();
		}

		if (dismissedTCS is not null)
		{
			await dismissedTCS.Task.WaitAsync(token);
		}
	}

	/// <summary>
	/// Show Snackbar
	/// </summary>
	async Task ShowPlatform(CancellationToken token)
	{
		await WaitUntilActiveModalPageIsLoaded(token);
		await DismissPlatform(token);
		token.ThrowIfCancellationRequested();

		var parentView = GetParentView();
		PlatformSnackbar = shownPlatformSnackbar = Google.Android.Material.Snackbar.Snackbar.Make(parentView, Text, GetMaterialDuration(Duration));
		var snackbarView = PlatformSnackbar.View;
		var messageView = snackbarView.FindViewById<TextView>(Resource.Id.snackbar_text) ?? throw new InvalidOperationException("Unable to find Snackbar text view");

		var fontManager = Application.Current?.Handler?.MauiContext?.Services.GetRequiredService<IFontManager>() ?? throw new InvalidOperationException($"{nameof(IFontManager)} Required");
		PassWindowInsetsBeforeAndroid11(snackbarView);

		// Material lifts a snackbar that can be swiped away above the area of the system gestures. Only the snackbar of a modal page can be
		// swiped away, because its parent is a CoordinatorLayout, so it would sit higher than the snackbar of any other page
		PlatformSnackbar.SetGestureInsetBottomIgnored(true);

		SetContainerForView(snackbarView);
		SetMessageForView(messageView, fontManager);
		SetActionForSnackbar(PlatformSnackbar, fontManager);

		// .NET MAUI does not pass the keyboard's frames on to a snackbar of a modal page
		var doesAndroidReportEachFrame = OperatingSystem.IsAndroidVersionAtLeast(30) && !TryGetPageActiveModalPage(out _);
		SnackbarPositioner.KeepInPlace(snackbarView, new SnackbarMessageLineLimiter(snackbarView, messageView), GetAnchorView, doesAndroidReportEachFrame);

		PlatformSnackbar.Show();
	}

	void SetContainerForView(in View snackbarView)
	{
		var density = snackbarView.Context?.Resources?.DisplayMetrics?.Density ?? 1;
		var topLeft = (float)(VisualOptions.CornerRadius.TopLeft * density);
		var topRight = (float)(VisualOptions.CornerRadius.TopRight * density);
		var bottomRight = (float)(VisualOptions.CornerRadius.BottomRight * density);
		var bottomLeft = (float)(VisualOptions.CornerRadius.BottomLeft * density);

		switch (snackbarView.Background)
		{
			// The background that Material builds for a snackbar under a Material Components theme
			case GradientDrawable gradientDrawable:
				gradientDrawable.SetColor(VisualOptions.BackgroundColor.ToPlatform().ToArgb());

				// GradientDrawable takes an x and a y radius per corner, in the order top left, top right, bottom right, bottom left
				gradientDrawable.SetCornerRadii([topLeft, topLeft, topRight, topRight, bottomRight, bottomRight, bottomLeft, bottomLeft]);

				snackbarView.SetBackground(gradientDrawable);
				break;

			// The background that Material builds under a Material 3 theme. Its snackbar style colors it with a backgroundTint, which
			// replaces the fill color, so the color is applied as the tint (as Material's Snackbar.setBackgroundTint does)
			case MaterialShapeDrawable materialShapeDrawable:
				materialShapeDrawable.ShapeAppearanceModel = materialShapeDrawable.ShapeAppearanceModel.ToBuilder()
					.SetTopLeftCornerSize(topLeft)
					.SetTopRightCornerSize(topRight)
					.SetBottomRightCornerSize(bottomRight)
					.SetBottomLeftCornerSize(bottomLeft)
					.Build();

				snackbarView.BackgroundTintList = ColorStateList.ValueOf(VisualOptions.BackgroundColor.ToPlatform());
				break;
		}
	}

	View? GetAnchorView() => Anchor is Page ? null : Anchor?.Handler?.PlatformView as View;

	void SetMessageForView(in TextView snackTextView, IFontManager fontManager)
	{
		snackTextView.SetTextColor(VisualOptions.TextColor.ToPlatform());

		// Material's style makes the message translucent, which blends the text color with the background color
		snackTextView.Alpha = 1;

		if (VisualOptions.Font.Size > 0)
		{
			snackTextView.SetTextSize(ComplexUnitType.Dip, (float)VisualOptions.Font.Size);
		}

		snackTextView.SetTypeface(fontManager.GetTypeface(VisualOptions.Font), TypefaceStyle.Normal);

		snackTextView.LetterSpacing = (float)VisualOptions.CharacterSpacing;
	}

	[MemberNotNull(nameof(dismissedTCS))]
	void SetActionForSnackbar(in Google.Android.Material.Snackbar.Snackbar platformSnackbar, IFontManager fontManager)
	{
		var snackActionButtonView = platformSnackbar.View.FindViewById<TextView>(Resource.Id.snackbar_action) ?? throw new InvalidOperationException("Unable to find Snackbar action button");

		platformSnackbar.SetActionTextColor(VisualOptions.ActionButtonTextColor.ToPlatform());
		if (VisualOptions.ActionButtonFont.Size > 0)
		{
			snackActionButtonView.SetTextSize(ComplexUnitType.Dip, (float)VisualOptions.ActionButtonFont.Size);
		}

		snackActionButtonView.SetTypeface(fontManager.GetTypeface(VisualOptions.ActionButtonFont), TypefaceStyle.Normal);

		platformSnackbar.SetAction(ActionButtonText, actionView =>
		{
			// Material runs the action again for a second tap while the snackbar animates out
			actionView.Clickable = false;
			Action?.Invoke();
		});

		platformSnackbar.AddCallback(new SnackbarCallback(this, dismissedTCS = new()));
	}

	sealed class SnackbarCallback(in Snackbar snackbar, in TaskCompletionSource<bool> dismissedTcs) : BaseTransientBottomBar.BaseCallback
	{
		readonly Snackbar snackbar = snackbar;
		readonly TaskCompletionSource<bool> dismissedTCS = dismissedTcs;

		public override void OnShown(Object? transientBottomBar)
		{
			base.OnShown(transientBottomBar);
			snackbar.OnShown();
		}

		public override void OnDismissed(Object? transientBottomBar, int e)
		{
			base.OnDismissed(transientBottomBar, e);

			// Material reports a snackbar that is dismissed again while it animates out (for example by the next snackbar, as
			// DISMISS_EVENT_CONSECUTIVE after DISMISS_EVENT_MANUAL) once per dismissal: raise Dismissed only for the first one
			if (dismissedTCS.TrySetResult(true))
			{
				snackbar.OnDismissed();
			}
		}
	}
}