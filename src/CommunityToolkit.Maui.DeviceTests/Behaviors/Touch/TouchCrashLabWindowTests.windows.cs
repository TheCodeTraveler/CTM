using CommunityToolkit.Maui.Behaviors;
using Image = Microsoft.Maui.Controls.Image;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY. Real .NET MAUI windows of the real app: the places outside CollectionView where Windows puts a view straight in a ContentControl.
public abstract class TouchCrashWindowLab : TouchCrashLab
{
	protected static Task RunWindowAsync(string scenario, Func<View> createView, Func<View, Page> createPage)
	{
		RecordUnhandledExceptions(scenario);

		return InvokeOnMainThreadAsync(async () =>
		{
			var view = createView();
			var window = OpenWindow(createPage(view));
			await Task.Delay(4000);
			Describe(scenario, "after attach", [view]);
			CloseWindow(window);
			await Task.Delay(1500);
			Log($"{scenario} SURVIVED handler={view.Handler?.GetType().Name ?? "none"}");
		});
	}

	protected static Window OpenWindow(Page page)
	{
		var window = new Window(page) { Width = 700, Height = 500 };
		GetRunningApplication().OpenWindow(window);
		return window;
	}

	protected static void CloseWindow(Window window) => GetRunningApplication().CloseWindow(window);

	protected static Image CreateTitleImage(params TouchBehavior[] behaviors)
	{
		var image = new Image { Source = "touch_red.png", WidthRequest = 32, HeightRequest = 32 };
		foreach (var behavior in behaviors)
		{
			image.Behaviors.Add(behavior);
		}

		return image;
	}

	protected static Page CreateShell(View titleView)
	{
		var page = new ContentPage { Title = "home", Content = new Label { Text = "content" } };
		Shell.SetTitleView(page, titleView);
		var shell = new Shell();
		shell.Items.Add(new ShellContent { Title = "home", Content = page });
		return shell;
	}

	protected static Page CreateNavigationPage(View titleView)
	{
		var page = new ContentPage { Title = "home", Content = new Label { Text = "content" } };
		NavigationPage.SetTitleView(page, titleView);
		return new NavigationPage(page);
	}

	protected static Page CreatePageWithSwipeView(View content) => new ContentPage
	{
		Content = new VerticalStackLayout
		{
			Children = { new SwipeView { HeightRequest = 60, RightItems = new SwipeItems { new SwipeItem { Text = "Delete" } }, Content = content } }
		}
	};

	static Application GetRunningApplication() =>
		IPlatformApplication.Current?.Application as Application ?? throw new InvalidOperationException("There is no running .NET MAUI application.");
}

[Category(TestCategory.TouchLabShellTitleImageWithoutBehavior)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabShellTitleImageWithoutBehavior : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("ShellTitleImageWithoutBehavior", () => CreateTitleImage(), CreateShell);
}

[Category(TestCategory.TouchLabShellTitleImage)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabShellTitleImage : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("ShellTitleImage", () => CreateTitleImage(new TouchBehavior()), CreateShell);
}

[Category(TestCategory.TouchLabNavigationTitleImage)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabNavigationTitleImage : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("NavigationTitleImage", () => CreateTitleImage(new TouchBehavior()), CreateNavigationPage);
}

[Category(TestCategory.TouchLabSwipeViewLabelWithoutBehavior)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabSwipeViewLabelWithoutBehavior : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("SwipeViewLabelWithoutBehavior", () => new Label { Text = "swipe" }, CreatePageWithSwipeView);
}

[Category(TestCategory.TouchLabSwipeViewLabel)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabSwipeViewLabel : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("SwipeViewLabel", () => new Label { Text = "swipe", Behaviors = { new TouchBehavior() } }, CreatePageWithSwipeView);
}

[Category(TestCategory.TouchLabPageImage)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabPageImage : TouchCrashWindowLab
{
	[Fact]
	public Task Run() => RunWindowAsync("PageImage", () => CreateTitleImage(new TouchBehavior()), image => new ContentPage { Content = new VerticalStackLayout { Children = { image } } });
}

[Category(TestCategory.TouchLabCommandClosesWindow)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabCommandClosesWindow : TouchCrashWindowLab
{
	const int closes = 20;

	[Fact]
	public Task Run()
	{
		RecordUnhandledExceptions("CommandClosesWindow");

		return InvokeOnMainThreadAsync(async () =>
		{
			var commandRuns = 0;
			for (var close = 0; close < closes; close++)
			{
				Window? window = null;
				var behavior = new TouchBehavior
				{
					PressedOpacity = 0.4,
					PressedScale = 0.8,
					DefaultAnimationDuration = 250,
					Command = new Command(() =>
					{
						commandRuns++;
						CloseWindow(window ?? throw new InvalidOperationException("The window was never opened."));
					})
				};
				window = OpenWindow(new ContentPage { Content = new VerticalStackLayout { Children = { new Grid { HeightRequest = 60, BackgroundColor = Colors.Blue, Behaviors = { behavior } } } } });
				await Task.Delay(1500);
				Assert.NotNull(behavior.Element);
				SimulatePress(behavior);
				await Task.Delay(20 + (close * 10));
				SimulateRelease(behavior);
				await Task.Delay(700);
				Log($"CommandClosesWindow close {close}: attached={behavior.Element is not null}");
			}

			Log($"CommandClosesWindow SURVIVED commandRuns={commandRuns}");
		});
	}
}
