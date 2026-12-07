using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Behaviors;
using WAutoSuggestBox = Microsoft.UI.Xaml.Controls.AutoSuggestBox;
using WAutoSuggestBoxTextChangedEventArgs = Microsoft.UI.Xaml.Controls.AutoSuggestBoxTextChangedEventArgs;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY (TheCodeTraveler/CTM, pr3516-wcx-*): crash experiments for CommunityToolkit/Maui#3516. Never push this file to the PR.
// The app dies in AutoSuggestBox::OnTextChangedEventTimerTick when an AutoSuggestBox is destroyed less than 150 ms after its
// TextChanged timer started. Each class releases AutoSuggestBoxes one way, 30 times, so a job either crashes or proves that way safe.
public static partial class TestCategory
{
	public const string WcxPullRequestRow = nameof(WcxPullRequestRow);

	public const string WcxWithoutBehavior = nameof(WcxWithoutBehavior);

	public const string WcxSettledBeforeRelease = nameof(WcxSettledBeforeRelease);

	public const string WcxPlainAutoSuggestBox = nameof(WcxPlainAutoSuggestBox);

	public const string WcxTextChangedBeforeRelease = nameof(WcxTextChangedBeforeRelease);
}

public abstract class WcxAutoSuggestBoxReleaseTestBase : CommunityToolkitHandlerTestBase
{
	const int rounds = 30;
	const string text = "hello world";

	// AutoSuggestBox_Partial.cpp:47 (microsoft/microsoft-ui-xaml): the template pushes Text into the TextBox, which starts this timer.
	static readonly TimeSpan textChangedTimerInterval = TimeSpan.FromMilliseconds(150);

	protected enum Release
	{
		AsThePullRequestRowDoes,
		AfterTheTextChangedTimerFired,
		AfterTheAutoSuggestBoxRaisedTextChanged
	}

	protected async Task ReleaseSearchBarsAsync(bool withBehavior, Release release)
	{
		SetupBuilder();

		var platformViewsCollected = 0;
		for (var round = 0; round < rounds; round++)
		{
			var (view, behavior, platformView) = await HostSearchBarAndReleaseItAsync(withBehavior, release);

			var references = new List<WeakReference> { view };
			if (behavior is not null)
			{
				references.Add(behavior);
			}

			await VisualBehaviorHelpers.WaitForGCAsync([.. references]);

			if (!platformView.IsAlive)
			{
				platformViewsCollected++;
			}
		}

		await ReportAsync(platformViewsCollected);
	}

	protected async Task ReleasePlainAutoSuggestBoxesAsync()
	{
		SetupBuilder();

		var platformViewsCollected = 0;
		for (var round = 0; round < rounds; round++)
		{
			var platformView = await HostPlainAutoSuggestBoxAndReleaseItAsync();
			await CollectOnNewThreadAsync();

			if (!platformView.IsAlive)
			{
				platformViewsCollected++;
			}
		}

		await ReportAsync(platformViewsCollected);
	}

	// A copy of SelectAllTextBehaviorTests.HostInputAndReleaseItAsync(InputKind.SearchBar, focus: false), with the two experiment switches.
	async Task<(WeakReference View, WeakReference? Behavior, WeakReference PlatformView)> HostSearchBarAndReleaseItAsync(bool withBehavior, Release release)
	{
		var behavior = withBehavior ? new SelectAllTextBehavior() : null;
		var searchBar = new SearchBar { Text = text, WidthRequest = 200 };
		var textChangedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		WeakReference? platformViewReference = null;

		if (behavior is not null)
		{
			searchBar.Behaviors.Add(behavior);
		}

		if (release is Release.AfterTheAutoSuggestBoxRaisedTextChanged)
		{
			searchBar.HandlerChanged += OnHandlerChanged;
		}

		await using var clearedFocusTarget = await FocusHelpers.AddClearedFocusTargetAsync();
		await AttachAndRun(searchBar, async handler =>
		{
			await searchBar.OnLoadedAsync();

			switch (release)
			{
				case Release.AfterTheTextChangedTimerFired:
					await Task.Delay(textChangedTimerInterval * 3);
					break;
				case Release.AfterTheAutoSuggestBoxRaisedTextChanged:
					await textChangedSource.Task.WaitAsync(TimeSpan.FromSeconds(3));
					break;
			}

			platformViewReference = new WeakReference(handler.PlatformView);
		});

		await searchBar.OnUnloadedAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			if (behavior is not null)
			{
				searchBar.Behaviors.Remove(behavior);
			}

			((IElementHandler?)searchBar.Handler)?.DisconnectHandler();
			searchBar.Handler = null;
		});

		Assert.NotNull(platformViewReference);
		return (new WeakReference(searchBar), behavior is null ? null : new WeakReference(behavior), platformViewReference);

		void OnHandlerChanged(object? sender, EventArgs e)
		{
			searchBar.HandlerChanged -= OnHandlerChanged;

			if (searchBar.Handler?.PlatformView is WAutoSuggestBox autoSuggestBox)
			{
				autoSuggestBox.TextChanged += OnTextChanged;
			}
		}

		void OnTextChanged(WAutoSuggestBox sender, WAutoSuggestBoxTextChangedEventArgs args)
		{
			sender.TextChanged -= OnTextChanged;
			textChangedSource.TrySetResult();
		}
	}

	// No MAUI handler and no toolkit code: a WinUI AutoSuggestBox hosted, removed and released as fast as AttachAndRun allows.
	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<WeakReference> HostPlainAutoSuggestBoxAndReleaseItAsync()
	{
		var autoSuggestBox = await InvokeOnMainThreadAsync(() => new WAutoSuggestBox { Text = text, Width = 200 });

		await InvokeOnMainThreadAsync(() => autoSuggestBox.AttachAndRun(() => { }, MauiContext));

		return new WeakReference(autoSuggestBox);
	}

	static Task CollectOnNewThreadAsync() => Task.Factory.StartNew(static () =>
	{
		for (var collection = 0; collection < 3; collection++)
		{
			GC.Collect(2, GCCollectionMode.Forced, true);
			GC.WaitForPendingFinalizers();
		}
	}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

	static async Task ReportAsync(int platformViewsCollected)
	{
		// A timer that outlived its AutoSuggestBox ticks within 150 ms: waiting here makes this test, not a later one, the one that crashes.
		await Task.Delay(500);

		throw new SkipException($"WCX report: {rounds} rounds ran without a crash; {platformViewsCollected} AutoSuggestBoxes were already collected at the end of their round.");
	}
}

[Category(TestCategory.WcxPullRequestRow)]
[Collection(TestCollections.DisableParallelization)]
public sealed class WcxPullRequestRowTests : WcxAutoSuggestBoxReleaseTestBase
{
	[Fact]
	public Task SearchBarWithTheBehaviorIsReleasedAsThePullRequestRowDoes() => ReleaseSearchBarsAsync(withBehavior: true, Release.AsThePullRequestRowDoes);
}

[Category(TestCategory.WcxWithoutBehavior)]
[Collection(TestCollections.DisableParallelization)]
public sealed class WcxWithoutBehaviorTests : WcxAutoSuggestBoxReleaseTestBase
{
	[Fact]
	public Task SearchBarWithoutTheBehaviorIsReleasedAsThePullRequestRowDoes() => ReleaseSearchBarsAsync(withBehavior: false, Release.AsThePullRequestRowDoes);
}

[Category(TestCategory.WcxSettledBeforeRelease)]
[Collection(TestCollections.DisableParallelization)]
public sealed class WcxSettledBeforeReleaseTests : WcxAutoSuggestBoxReleaseTestBase
{
	[Fact]
	public Task SearchBarWithTheBehaviorIsReleasedAfterTheTextChangedTimerFired() => ReleaseSearchBarsAsync(withBehavior: true, Release.AfterTheTextChangedTimerFired);
}

[Category(TestCategory.WcxPlainAutoSuggestBox)]
[Collection(TestCollections.DisableParallelization)]
public sealed class WcxPlainAutoSuggestBoxTests : WcxAutoSuggestBoxReleaseTestBase
{
	[Fact]
	public Task PlainAutoSuggestBoxIsReleasedRightAfterItLoads() => ReleasePlainAutoSuggestBoxesAsync();
}

[Category(TestCategory.WcxTextChangedBeforeRelease)]
[Collection(TestCollections.DisableParallelization)]
public sealed class WcxTextChangedBeforeReleaseTests : WcxAutoSuggestBoxReleaseTestBase
{
	[Fact]
	public Task SearchBarWithTheBehaviorIsReleasedAfterTheAutoSuggestBoxRaisedTextChanged() => ReleaseSearchBarsAsync(withBehavior: true, Release.AfterTheAutoSuggestBoxRaisedTextChanged);
}
