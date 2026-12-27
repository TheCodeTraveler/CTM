using System.Diagnostics;
using Android.Util;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

// LAB ONLY, never merged: a helper outside the app ends System UI when it reads "KILL"
[Category("PipFocusLab")]
[Collection(TestCollections.DisableParallelization)]
public class FocusLabTests
{
	const string tag = "FocusLab";

	[Fact]
	public async Task RunnerGetsItsFocusAndStatusBarBackAfterSystemUiEnds()
	{
		var random = new Random();
		var total = Stopwatch.StartNew();
		for (var round = 1; total.Elapsed < TimeSpan.FromMinutes(12); round++)
		{
			var delay = random.Next(0, 12000);
			Log.Info(tag, "KILL");
			await Task.Delay(delay);
			foreach (var (name, run) in new (string, Func<MauiMediaElementPictureInPictureAndroidTests, Task>)[]
			{
				("EndOfPip", tests => tests.EndOfPictureInPictureWhileTheActivityIsStartedExpandsIt()),
				("NextVideo", tests => tests.NextVideoOfAnotherShapeDuringPictureInPictureUpdatesTheAspectRatio()),
				("StateChanges", tests => tests.StateChangesThatLeaveTheSettingsAsTheyAreSendThemOnlyOnce()),
			})
			{
				var outcome = "passed";
				try { await run(new MauiMediaElementPictureInPictureAndroidTests()); }
				catch (Exception e) { outcome = "FAILED " + e.Message.Split('\n')[0]; }

				if (name is not "StateChanges") { Log.Info(tag, $"round {round} delay {delay} {name} {outcome}"); continue; }

				var recovery = Stopwatch.StartNew();
				var (hasFocus, statusBar) = (false, 0);
				var healthySince = TimeSpan.MaxValue;
				while (recovery.Elapsed < TimeSpan.FromSeconds(8))
				{
					(hasFocus, statusBar) = await MainThread.InvokeOnMainThreadAsync(ReadRunnerWindow);
					if (!hasFocus || statusBar is 0) { healthySince = TimeSpan.MaxValue; }
					else if (healthySince == TimeSpan.MaxValue) { healthySince = recovery.Elapsed; }
					await Task.Delay(200);
				}

				Log.Info(tag, $"round {round} delay {delay} {name} {outcome} => {(healthySince == TimeSpan.MaxValue ? "STUCK" : "ok")} focus={hasFocus} statusBar={statusBar} healthyAfter={healthySince.TotalMilliseconds:0}");
			}
		}

		Log.Info(tag, "DONE");
	}

	static (bool HasFocus, int StatusBar) ReadRunnerWindow()
	{
		var decorView = ((AppCompatActivity)MauiPlatform.CurrentActivity!).Window!.DecorView;
		var insets = ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.StatusBars());
		return (decorView.HasWindowFocus, insets?.Top ?? 0);
	}
}
