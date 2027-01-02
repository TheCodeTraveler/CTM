using System.Diagnostics;
using System.Globalization;
using Android.Content;
using Android.Views.InputMethods;
using CommunityToolkit.Maui.Core.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY: opens the soft keyboard thousands of times at the moment at which Android 16 loses it, and waits for it with the real helpers
[Category(TestCategory.KeyboardProbe)]
[Collection(TestCollections.DisableParallelization)]
public class KeyboardProbeTests : CommunityToolkitHandlerTestBase
{
	const string tag = "KBPROBE";
	const int cyclesPerBatch = 20;
	static readonly TimeSpan budget = TimeSpan.FromMinutes(60);
	static readonly Stopwatch sinceStart = Stopwatch.StartNew();
	static readonly Stopwatch sinceHide = new();
	static int totalShows;
	static int totalSlow;

	public static TheoryData<int> Batches => new(Enumerable.Range(1, 150));

	[Theory]
	[MemberData(nameof(Batches))]
	public async Task OpenAndCloseTheKeyboard(int batch)
	{
		var limit = (await Task.Run(() => AndroidRuntimePermissions.RunShellCommand("getprop debug.ctm.probe.batches"))).Trim();
		Skip.If(sinceStart.Elapsed > budget || (limit.Length > 0 && batch > int.Parse(limit, CultureInfo.InvariantCulture)), "Enough.");

		SetupBuilder();
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		await SoftKeyboardHelpers.EnsureHiddenAsync();

		if (batch % 2 is 0)
		{
			await InvokeOnMainThreadAsync(() => OpenAndCloseInADialogAsync(batch));
		}
		else
		{
			for (var cycle = 0; cycle < cyclesPerBatch; cycle++)
			{
				var entry = new Entry { WidthRequest = 200 };
				await AttachAndRun(entry, async handler =>
				{
					await entry.OnLoadedAsync();
					var view = (AView)handler.PlatformView!;
					await ShowAsync(view, cycle, async () => await entry.ShowKeyboardAsync(), $"batch={batch} cycle={cycle} page");
					Assert.True(entry.IsFocused, "The Entry lost the focus.");
					sinceHide.Restart();
					await entry.HideKeyboardAsync();
				});
			}
		}

		Log($"BATCH {batch} done: shows={totalShows} slow={totalSlow} elapsed={sinceStart.Elapsed.TotalSeconds:F0}s");
	}

	static async Task OpenAndCloseInADialogAsync(int batch)
	{
		var activity = SoftKeyboardHelpers.RunnerActivity;
		var inputMethodManager = (InputMethodManager)activity.GetSystemService(Context.InputMethodService)!;
		// A popup's window is full screen and resizes for the keyboard
		using var dialog = new Android.App.Dialog(activity, Android.Resource.Style.ThemeMaterialLightNoActionBar);
		using var field = new Android.Widget.EditText(activity);
		dialog.SetContentView(field);
		dialog.Window!.SetSoftInputMode(Android.Views.SoftInput.AdjustResize);
		dialog.Show();
		dialog.Window!.SetLayout(Android.Views.ViewGroup.LayoutParams.MatchParent, Android.Views.ViewGroup.LayoutParams.MatchParent);

		try
		{
			for (var cycle = 0; cycle < cyclesPerBatch; cycle++)
			{
				await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(field);
				field.RequestFocus();
				await ShowAsync(field, cycle, () => Task.FromResult(inputMethodManager.ShowSoftInput(field, 0)), $"batch={batch} cycle={cycle} dialog");
				Assert.True(field.IsFocused, "The field of the dialog lost the focus.");
				sinceHide.Restart();
				inputMethodManager.HideSoftInputFromWindow(field.WindowToken, HideSoftInputFlags.None);
				Assert.True(await SoftKeyboardHelpers.WaitUntilHiddenInAsync(field), "The keyboard of the dialog did not hide.");
			}
		}
		finally
		{
			dialog.Dismiss();
		}
	}

	static async Task ShowAsync(AView view, int cycle, Func<Task<bool>> requestKeyboardAsync, string description)
	{
		var frame = await VisibleFrame.RecordWithoutKeyboardAsync(view);
		var untilTheRiskyMoment = TimeSpan.FromMilliseconds(790 + (cycle % 5 * 25)) - sinceHide.Elapsed;
		if (untilTheRiskyMoment > TimeSpan.Zero)
		{
			await Task.Delay(untilTheRiskyMoment);
		}

		var stopwatch = Stopwatch.StartNew();
		totalShows++;
		Assert.True(await requestKeyboardAsync(), $"The request was refused: {description}.");
		var isShown = cycle % 2 is 0
			? await frame.WaitUntilTheKeyboardShowsAsync(SoftKeyboardHelpers.Timeout)
			: await frame.WaitUntilTheKeyboardShowsSteadilyAsync(SoftKeyboardHelpers.Timeout);

		if (stopwatch.ElapsedMilliseconds >= SoftKeyboardHelpers.Timeout)
		{
			totalSlow++;
			Log($"SLOW {description} show={totalShows} shown={isShown} after={stopwatch.ElapsedMilliseconds}ms");
		}

		Assert.True(isShown, $"The keyboard did not show: {description}, {frame}.");
	}

	static void Log(FormattableString message) => Android.Util.Log.Info(tag, FormattableString.Invariant(message));
}
