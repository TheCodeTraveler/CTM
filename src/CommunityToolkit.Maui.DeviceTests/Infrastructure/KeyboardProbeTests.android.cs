using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Maui.Core.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY: opens and closes the soft keyboard thousands of times and logs Android's own state whenever it does not come up
[Category(TestCategory.KeyboardProbe)]
[Collection(TestCollections.DisableParallelization)]
public class KeyboardProbeTests : CommunityToolkitHandlerTestBase
{
	const string tag = "KBPROBE";
	const int cyclesPerBatch = 20;
	static readonly TimeSpan budget = TimeSpan.FromMinutes(70);
	static readonly Stopwatch sinceStart = Stopwatch.StartNew();
	static readonly Stopwatch sinceHide = Stopwatch.StartNew();
	static int totalShows;
	static int totalStuck;

	public static TheoryData<int> Batches => new(Enumerable.Range(1, 150));

	[Theory]
	[MemberData(nameof(Batches))]
	public async Task OpenAndCloseTheKeyboard(int batch)
	{
		var limit = (await ShellAsync("getprop debug.ctm.probe.batches")).Trim();
		Skip.If(sinceStart.Elapsed > budget || (limit.Length > 0 && batch > int.Parse(limit, CultureInfo.InvariantCulture)), "Enough.");

		SetupBuilder();
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		await SoftKeyboardHelpers.EnsureHiddenAsync();
		var longest = TimeSpan.Zero;

		for (var cycle = 0; cycle < cyclesPerBatch; cycle++)
		{
			var entry = new Entry { WidthRequest = 200 };
			await AttachAndRun(entry, async handler =>
			{
				await entry.OnLoadedAsync();
				var view = (Android.Views.View)handler.PlatformView!;
				var frame = await VisibleFrame.RecordWithoutKeyboardAsync(view);
				await Task.Delay(cycle % 10 * 100);

				if (cycle is 1)
				{
					await LogStateAsync("hidden", isComplete: false);
				}

				var afterHide = sinceHide.Elapsed;
				var stopwatch = Stopwatch.StartNew();
				var wasAccepted = await entry.ShowKeyboardAsync();
				totalShows++;

				if (await Wait(() => frame.ShowsKeyboard, 5000))
				{
					longest = stopwatch.Elapsed > longest ? stopwatch.Elapsed : longest;
					if (cycle is 1)
					{
						await LogStateAsync("shown", isComplete: false);
					}
				}
				else
				{
					totalStuck++;
					Log($"STUCK batch={batch} cycle={cycle} show={totalShows} accepted={wasAccepted} afterHide={afterHide.TotalMilliseconds:F0}ms {SoftKeyboardHelpers.Describe()}");
					await LogStateAsync("stuck", isComplete: true);

					var wasAcceptedAgain = await entry.ShowKeyboardAsync();
					var isShownBySecondRequest = await Wait(() => frame.ShowsKeyboard, 3000);
					Log($"STUCK second request: accepted={wasAcceptedAgain} shown={isShownBySecondRequest}");

					if (!isShownBySecondRequest)
					{
						await LogStateAsync("stuck after the second request", isComplete: false);
						var isHidden = await SoftKeyboardHelpers.HideAsync();
						await LogStateAsync("hidden after stuck", isComplete: false);
						var afterRecovery = Stopwatch.StartNew();
						var wasAcceptedAfterHide = await entry.ShowKeyboardAsync();
						var isShownAfterHide = await Wait(() => frame.ShowsKeyboard, 5000);
						Log($"STUCK hide and show: hidden={isHidden} accepted={wasAcceptedAfterHide} shown={isShownAfterHide} after={afterRecovery.ElapsedMilliseconds}ms");
					}
				}

				await entry.HideKeyboardAsync();
				sinceHide.Restart();
				await Wait(() => !frame.ShowsKeyboard, 5000);
			});
		}

		Log($"BATCH {batch} done: shows={totalShows} stuck={totalStuck} longest={longest.TotalMilliseconds:F0}ms elapsed={sinceStart.Elapsed.TotalSeconds:F0}s");
	}

	static async Task LogStateAsync(string moment, bool isComplete)
	{
		string[] words = ["mInputShown", "mWindowVisible", "mDecorViewVisible", "mDecorViewWasVisible", "mInShowWindow", "mImeWindowVis", "mImeSurfaceScheduledForRemoval", "mVisibilityStateComputer", "mShowRequested", "requestedVisible", "mHasSurface", "mDrawState", "isVisible", "isOnScreen", "mViewVisibility", "mPolicyVisibility", "mServerVisible", "mClientVisible", "drawn"];
		foreach (var command in new[] { "dumpsys input_method", "dumpsys window InputMethod" })
		{
			foreach (var line in (await ShellAsync(command)).Split('\n').Where(line => isComplete || words.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase))))
			{
				Log($"[{moment}] [{command}] {line.TrimEnd()}");
			}
		}

		if (isComplete)
		{
			foreach (var command in new[] { "logcat -b events -d -t 250", "dumpsys window displays" })
			{
				foreach (var line in (await ShellAsync(command)).Split('\n').Where(line => command.StartsWith("logcat", StringComparison.Ordinal) || line.Contains("ime", StringComparison.OrdinalIgnoreCase)))
				{
					Log($"[{moment}] [{command}] {line.TrimEnd()}");
				}
			}
		}
	}

	static Task<string> ShellAsync(string command) => Task.Run(() => AndroidRuntimePermissions.RunShellCommand(command));

	static void Log(FormattableString message) => Android.Util.Log.Info(tag, FormattableString.Invariant(message));
}
