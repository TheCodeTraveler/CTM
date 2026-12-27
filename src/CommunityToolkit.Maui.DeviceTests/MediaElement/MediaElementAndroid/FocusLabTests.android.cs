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
	const int timeout = 30000;

	[Fact]
	public async Task RunnerGetsItsFocusAndStatusBarBackAfterSystemUiEnds()
	{
		var random = new Random();
		var total = Stopwatch.StartNew();
		for (var round = 1; total.Elapsed < TimeSpan.FromMinutes(12); round++)
		{
			var delay = random.Next(0, 14000);
			Log.Info(tag, "KILL");
			var sinceKill = Stopwatch.StartNew();
			await Task.Delay(delay);
			await RunAsync(round, sinceKill, "NextVideo", () => new MauiMediaElementPictureInPictureAndroidTests().NextVideoOfAnotherShapeDuringPictureInPictureUpdatesTheAspectRatio());
			await RunAsync(round, sinceKill, "StateChanges", () => new MauiMediaElementPictureInPictureAndroidTests().StateChangesThatLeaveTheSettingsAsTheyAreSendThemOnlyOnce());
			for (var i = 0; i < 3; i++)
			{
				var fullScreenTime = random.Next(0, 2000);
				await RunAsync(round, sinceKill, $"Full{fullScreenTime}", () => MainThread.InvokeOnMainThreadAsync(() => ShowFullScreenAsync(fullScreenTime)));
			}
		}

		Log.Info(tag, "DONE");
	}

	static async Task ShowFullScreenAsync(int milliseconds)
	{
		var hostActivity = await PictureInPictureHostActivity.StartAsync((AppCompatActivity)MauiPlatform.CurrentActivity!, timeout);
		var window = hostActivity.Window!;
		WindowCompat.GetInsetsController(window, window.DecorView)!.Hide(WindowInsetsCompat.Type.SystemBars());
		await Task.Delay(milliseconds);
		await hostActivity.FinishAndWaitAsync(timeout);
	}

	static async Task RunAsync(int round, Stopwatch sinceKill, string name, Func<Task> run)
	{
		var startedAt = sinceKill.ElapsedMilliseconds;
		var outcome = "passed";
		try { await run(); }
		catch (Exception e) { outcome = "FAILED " + e.Message.Split('\n')[0]; }

		var closedAt = sinceKill.ElapsedMilliseconds;
		var recovery = Stopwatch.StartNew();
		var (hasFocus, statusBar) = (false, 0);
		var healthySince = TimeSpan.MaxValue;
		while (recovery.Elapsed < TimeSpan.FromSeconds(40))
		{
			(hasFocus, statusBar) = await MainThread.InvokeOnMainThreadAsync(ReadRunnerWindow);
			if (!hasFocus || statusBar is 0) { healthySince = TimeSpan.MaxValue; }
			else if (healthySince == TimeSpan.MaxValue) { healthySince = recovery.Elapsed; }
			else if (recovery.Elapsed - healthySince > TimeSpan.FromSeconds(2.5)) { break; }
			await Task.Delay(200);
		}

		Log.Info(tag, $"round {round} {name} started {startedAt} closed {closedAt} {outcome} => {(healthySince == TimeSpan.MaxValue ? "STUCK" : "ok")} focus={hasFocus} statusBar={statusBar} healthyAfter={healthySince.TotalMilliseconds:0}");
	}

	static (bool HasFocus, int StatusBar) ReadRunnerWindow()
	{
		var decorView = ((AppCompatActivity)MauiPlatform.CurrentActivity!).Window!.DecorView;
		var insets = ViewCompat.GetRootWindowInsets(decorView)?.GetInsets(WindowInsetsCompat.Type.StatusBars());
		return (decorView.HasWindowFocus, insets?.Top ?? 0);
	}
}
