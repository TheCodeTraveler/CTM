// FORK ONLY (CTM#3519 proof): never push this file to CommunityToolkit/Maui or to a pull request.
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Windows.Media;
using Windows.Media.Control;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

// Each iteration repeats what SystemNextCommandRaisesNeitherPlayNorPauseRequest does on CI: a fixture exists, a plain MediaPlayer publishes a session,
// is found and is disposed with its controls on, then the fixture publishes and is looked up. Odd iterations use the new lookup, even ones the
// publication and lookup of 0597a826, so the old rate is the control, measured in the same process.
[Category(TestCategory.MediaMetadataWindows)]
[Collection(TestCollections.DisableParallelization)]
public class WinMediaSessionStressTests : WinMediaTestBase
{
	const int iterationsPerLookup = 150;
	static readonly TimeSpan timeLimit = TimeSpan.FromMinutes(4);

	[Fact]
	public async Task PublishingRightAfterATeardownIsFoundByTheNewLookup()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireMediaSessionAsync();

		int oldRuns = 0, oldMisses = 0, newRuns = 0, newMisses = 0, plainRuns = 0, plainMisses = 0;
		long oldSlowest = 0, newSlowest = 0;
		var total = Stopwatch.StartNew();
		for (var iteration = 0; iteration < iterationsPerLookup * 2 && total.Elapsed < timeLimit; iteration++)
		{
			var usesTheNewLookup = iteration % 2 is 1;
			var token = $"stress-{Guid.NewGuid():N}";
			var fixture = await CreateStressFixtureAsync(token);
			try
			{
				plainRuns++;
				if (!await PublishAndDisposeAPlainSessionAsync(usesTheNewLookup))
				{
					plainMisses++;
					Log(iteration, usesTheNewLookup, "the plain MediaPlayer's session was not found", await WinMediaMediaSessions.DescribeSessionsAsync());
				}

				var stopwatch = Stopwatch.StartNew();
				if (usesTheNewLookup)
				{
					newRuns++;
					try
					{
						await PublishSystemMediaSessionAsync(fixture, token);
						newSlowest = Math.Max(newSlowest, stopwatch.ElapsedMilliseconds);
					}
					catch (Xunit.Sdk.TrueException ex)
					{
						newMisses++;
						Log(iteration, true, $"MISS after {stopwatch.ElapsedMilliseconds} ms", ex.Message);
					}
				}
				else
				{
					oldRuns++;
					var (isFound, oldManager) = await PublishTheOldWayAsync(fixture, token);
					if (isFound)
					{
						oldSlowest = Math.Max(oldSlowest, stopwatch.ElapsedMilliseconds);
					}
					else
					{
						oldMisses++;
						var missedAfter = stopwatch.ElapsedMilliseconds;
						var sessions = await WinMediaMediaSessions.DescribeSessionsAsync();
						var whoFindsIt = await DescribeWhoFindsItAsync(fixture, token, oldManager);
						Log(iteration, false, $"MISS after {missedAfter} ms; {whoFindsIt}", sessions);
					}
				}
			}
			finally
			{
				await DisposeStressFixtureAsync(fixture);
			}
		}

		Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
			$"[WMX3519] SUMMARY old {oldMisses}/{oldRuns} new {newMisses}/{newRuns} plain {plainMisses}/{plainRuns} slowest-found-ms old {oldSlowest} new {newSlowest} elapsed-s {total.Elapsed.TotalSeconds:0}"));
		if (newMisses > 0)
		{
			Assert.Fail($"The new lookup missed {newMisses} of {newRuns} sessions (the old one {oldMisses} of {oldRuns}); see the [WMX3519] lines.");
		}
	}

	static void Log(int iteration, bool usesTheNewLookup, string what, string details) =>
		Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[WMX3519] iteration {iteration} {(usesTheNewLookup ? "new" : "old")}: {what}. {details}"));

	// As CreateManagerAsync, but disposed after each iteration: hundreds of fixtures alive until the test ends would each keep a session.
	Task<WinMediaManagerFixture> CreateStressFixtureAsync(string token) =>
		InvokeOnMainThreadAsync(() =>
		{
			var view = new MediaElement { MetadataTitle = token, MetadataArtist = token };
			_ = view.Dispatcher;
			var manager = new WinMediaManager(MauiContext, view, TestDispatcher.Current);
			var element = manager.CreatePlatformView();
			return new WinMediaManagerFixture(manager, view, element, element.MediaPlayer);
		});

	static Task DisposeStressFixtureAsync(WinMediaManagerFixture fixture) =>
		InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Dispose();
			fixture.View.Dispose();
			ReleasePlayer(fixture.Player, fixture.Element);
		});

	// The sequence of WinMediaProbe.ProbeMediaSessionAsync.
	static async Task<bool> PublishAndDisposeAPlainSessionAsync(bool usesTheNewLookup)
	{
		var token = $"stress-plain-{Guid.NewGuid():N}";
		MediaPlayer? player = null;
		try
		{
			await TestDispatcher.Current.DispatchAsync(() =>
			{
				player = new MediaPlayer();
				player.CommandManager.IsEnabled = false;
				var controls = player.SystemMediaTransportControls;
				controls.IsEnabled = true;
				controls.IsPlayEnabled = true;
				controls.IsPauseEnabled = true;
				controls.PlaybackStatus = MediaPlaybackStatus.Playing;
				controls.DisplayUpdater.Type = MediaPlaybackType.Music;
				controls.DisplayUpdater.MusicProperties.Title = token;
				controls.DisplayUpdater.MusicProperties.Artist = token;
				controls.DisplayUpdater.Update();
			});

			return usesTheNewLookup
				? await WinMediaMediaSessions.FindAsync(token) is not null
				: await FindWithOneManagerAsync(token, 15000) is not null;
		}
		finally
		{
			if (player is not null)
			{
				await TestDispatcher.Current.DispatchAsync(player.Dispose);
			}
		}
	}

	// Tells a stale manager (another object, listed by the new manager and not by the old one right after), a late delivery (listed by both) and a lost
	// publication (listed by neither until it is published again) apart.
	static async Task<string> DescribeWhoFindsItAsync(WinMediaManagerFixture fixture, string token, GlobalSystemMediaTransportControlsSessionManager? oldManager)
	{
		GlobalSystemMediaTransportControlsSessionManager? newManager = null;
		try
		{
			newManager = await WinMediaMediaSessions.Bounded(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 5000);
		}
		catch (Exception)
		{
		}

		var isListedByTheNewManager = newManager is not null && await FindWithManagerAsync(newManager, token, 2000) is not null;
		var isListedByTheOldManagerNow = oldManager is not null && await FindWithManagerAsync(oldManager, token, 0) is not null;
		var foundAfterPublishingAgain = isListedByTheNewManager ? "not tried" : (await PublishAgainTheOldWayAsync(fixture, token)).IsFound.ToString();
		var managers = (oldManager, newManager) switch
		{
			(null, _) => "the old manager was none",
			(_, null) => "no new manager",
			_ => ReferenceEquals(oldManager, newManager) ? "the old and the new manager are the same object" : "the old and the new manager are different objects",
		};

		return $"{managers}; listed by the new manager: {isListedByTheNewManager}; listed by the old manager now: {isListedByTheOldManagerNow}; found after publishing again: {foundAfterPublishingAgain}";
	}

	// PublishSystemMediaSessionAsync at 0597a826, before CTM#3519.
	static async Task<(bool IsFound, GlobalSystemMediaTransportControlsSessionManager? Manager)> PublishTheOldWayAsync(WinMediaManagerFixture fixture, string token, int timeoutMilliseconds = 15000)
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var player = fixture.Player!;
			player.CommandManager.IsEnabled = false;
			var controls = player.SystemMediaTransportControls;
			controls.IsEnabled = true;
			controls.IsPlayEnabled = true;
			controls.IsPauseEnabled = true;
			controls.IsNextEnabled = true;
			controls.PlaybackStatus = MediaPlaybackStatus.Playing;
			await (ValueTask)WinMediaReflection.Invoke(fixture.Manager, "UpdateMetadata")!;
		});

		var manager = await RequestManagerAsync(timeoutMilliseconds);
		return (manager is not null && await FindWithManagerAsync(manager, token, timeoutMilliseconds) is not null, manager);
	}

	static async Task<(bool IsFound, GlobalSystemMediaTransportControlsSessionManager? Manager)> PublishAgainTheOldWayAsync(WinMediaManagerFixture fixture, string token)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Player!.SystemMediaTransportControls.IsEnabled = false;
		});
		await Task.Delay(250);
		return await PublishTheOldWayAsync(fixture, token, timeoutMilliseconds: 2500);
	}

	// WinMediaMediaSessions.FindAsync at 0597a826, before CTM#3519: one session manager for the whole lookup.
	static async Task<GlobalSystemMediaTransportControlsSession?> FindWithOneManagerAsync(string title, int timeoutMilliseconds)
	{
		var manager = await RequestManagerAsync(timeoutMilliseconds);
		return manager is null ? null : await FindWithManagerAsync(manager, title, timeoutMilliseconds);
	}

	static async Task<GlobalSystemMediaTransportControlsSessionManager?> RequestManagerAsync(int timeoutMilliseconds)
	{
		try
		{
			return await WinMediaMediaSessions.Bounded(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), timeoutMilliseconds);
		}
		catch (Exception)
		{
			return null;
		}
	}

	// A timeout of 0 ms is exactly one pass over the sessions.
	static async Task<GlobalSystemMediaTransportControlsSession?> FindWithManagerAsync(GlobalSystemMediaTransportControlsSessionManager manager, string title, int timeoutMilliseconds)
	{
		var stopwatch = Stopwatch.StartNew();
		do
		{
			foreach (var session in manager.GetSessions())
			{
				try
				{
					var properties = await WinMediaMediaSessions.Bounded(session.TryGetMediaPropertiesAsync(), 5000);
					if (properties.Title == title)
					{
						return session;
					}
				}
				catch (Exception)
				{
				}
			}

			await Task.Delay(100);
		}
		while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds);

		return null;
	}
}
