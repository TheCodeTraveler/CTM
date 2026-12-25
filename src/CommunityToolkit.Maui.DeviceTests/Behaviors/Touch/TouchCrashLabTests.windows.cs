using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Maui.Behaviors;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using FrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using RenderTargetBitmap = Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap;
using UIElement = Microsoft.UI.Xaml.UIElement;
using VisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY. One category per scenario: on Windows every category is its own launch of the app, so a crash ends only its own scenario.
public abstract class TouchCrashLab : TouchBehaviorTestBase
{
	static readonly string folder = Environment.GetEnvironmentVariable("LAB_OUTPUT") ?? Path.Combine(Path.GetTempPath(), "ctm-touch-lab");
	static int isRecording;

	protected sealed record Row(string Name, Color? HighlightColor);

	protected static void Log(string line)
	{
		Directory.CreateDirectory(folder);
		File.AppendAllText(Path.Combine(folder, "lab.log"), $"{Environment.GetEnvironmentVariable("LAB_VARIANT")} {line}{Environment.NewLine}");
	}

	protected async Task RunListAsync(string scenario, Func<View> createItem, Func<List<View>, Task>? act = null)
	{
		RecordUnhandledExceptions(scenario);
		SetupBuilder();

		var items = new List<View>();
		var collectionView = new CollectionView
		{
			ItemsSource = new[] { new Row("row a", null), new Row("row b", null), new Row("row c", null) },
			WidthRequest = 220,
			HeightRequest = 200,
			ItemTemplate = new DataTemplate(() =>
			{
				var item = createItem();
				items.Add(item);
				return item;
			})
		};

		await RunLoadedAsync(collectionView, async _ =>
		{
			Log($"{scenario} LIST LOADED handler={collectionView.Handler?.GetType().Name} platformView={collectionView.Handler?.PlatformView?.GetType().Name}");
			await Task.Delay(2500);
			Describe(scenario, "after attach", items);
			await SavePictureAsync(collectionView, $"{scenario}-1-attached");

			if (act is not null)
			{
				await act(items);
				await Task.Delay(1500);
				Describe(scenario, "after act", items);
				await SavePictureAsync(collectionView, $"{scenario}-2-acted");
			}
		});

		Log($"{scenario} SURVIVED items={items.Count}");
	}

	protected static TouchBehavior GetTouchBehavior(Element element) =>
		((VisualElement)element).Behaviors.OfType<TouchBehavior>().Single();

	protected static void RecordUnhandledExceptions(string scenario)
	{
		if (Interlocked.Exchange(ref isRecording, 1) is 1)
		{
			return;
		}

		AppDomain.CurrentDomain.UnhandledException += (_, e) => Log($"{scenario} APPDOMAIN UNHANDLED {e.ExceptionObject}");
		Microsoft.UI.Xaml.Application.Current.UnhandledException += (_, e) => Log($"{scenario} XAML UNHANDLED handled={e.Handled} {e.Message} {e.Exception}");
	}

	protected static void Describe(string scenario, string step, List<View> items)
	{
		foreach (var item in items)
		{
			var platformView = item.Handler?.PlatformView as FrameworkElement;
			var container = (item.Handler as IPlatformViewHandler)?.ContainerView as FrameworkElement;
			Log($"{scenario} {step}: {item.GetType().Name} text={(item as Label)?.Text} size={platformView?.ActualWidth:F0}x{platformView?.ActualHeight:F0} parent={Parent(platformView)} container={container?.GetType().Name ?? "none"} containerParent={Parent(container)} isLoaded={platformView?.IsLoaded} behaviorAttached={item.Behaviors.OfType<TouchBehavior>().FirstOrDefault()?.Element is not null} background={item.BackgroundColor?.ToHex() ?? "null"}");
		}

		static string Parent(FrameworkElement? view) => view is null ? "-" : VisualTreeHelper.GetParent(view)?.GetType().Name ?? "none";
	}

	static async Task SavePictureAsync(VisualElement element, string name)
	{
		try
		{
			var target = new RenderTargetBitmap();
			await target.RenderAsync((UIElement)element.Handler!.PlatformView!);
			var pixels = (await target.GetPixelsAsync()).ToArray();
			using var stream = new InMemoryRandomAccessStream();
			var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
			encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)target.PixelWidth, (uint)target.PixelHeight, 96, 96, pixels);
			await encoder.FlushAsync();
			var bytes = new byte[stream.Size];
			await stream.ReadAsync(bytes.AsBuffer(), (uint)stream.Size, InputStreamOptions.None);
			await File.WriteAllBytesAsync(Path.Combine(folder, $"{Environment.GetEnvironmentVariable("LAB_VARIANT")}-{name}.png"), bytes);
		}
		catch (Exception ex)
		{
			Log($"{name} PICTURE FAILED {ex.GetType().Name} {ex.Message}");
		}
	}

	protected static Label CreateLabelWithABoundColor(TouchBehavior behavior)
	{
		var label = CreateLabel(behavior);
		label.SetBinding(VisualElement.BackgroundColorProperty, new Binding(nameof(Row.HighlightColor)));
		return label;
	}

	protected static Task SetTheColorOfTheFirstRowAsync(List<View> items)
	{
		try
		{
			items[0].BackgroundColor = Colors.Yellow;
			Log($"app set Yellow, BackgroundColor is now {items[0].BackgroundColor?.ToHex() ?? "null"}");
		}
		catch (Exception ex)
		{
			Log($"app set Yellow and got {ex.GetType().Name} {ex.Message}");
		}

		return Task.CompletedTask;
	}

	protected static Label CreateLabel(params TouchBehavior[] behaviors)
	{
		var label = new Label { WidthRequest = 180, HeightRequest = 40, FontSize = 20, TextColor = Colors.Blue };
		label.SetBinding(Label.TextProperty, new Binding(nameof(Row.Name)));
		foreach (var behavior in behaviors)
		{
			label.Behaviors.Add(behavior);
		}

		return label;
	}
}

[Category(TestCategory.TouchLabLabelRootWithoutBehavior)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootWithoutBehavior : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootWithoutBehavior", () => CreateLabel());
}

[Category(TestCategory.TouchLabLabelRoot)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRoot : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRoot", () => CreateLabel(new TouchBehavior()));
}

[Category(TestCategory.TouchLabImageRoot)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabImageRoot : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("ImageRoot", () => new Microsoft.Maui.Controls.Image { WidthRequest = 40, HeightRequest = 40, Source = "touch_red.png", Behaviors = { new ImageTouchBehavior() } });
}

[Category(TestCategory.TouchLabLayoutRoot)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLayoutRoot : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LayoutRoot", () => new Microsoft.Maui.Controls.Grid { Children = { CreateLabel(new TouchBehavior()) } });
}

[Category(TestCategory.TouchLabLabelRootPress)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootPress : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootPress", () => CreateLabel(new TouchBehavior { PressedBackgroundColor = Colors.Red }), items =>
	{
		SimulatePress(GetTouchBehavior(items[0]));
		return Task.CompletedTask;
	});
}

// The attach adds no container for a layout; the pressed state's Shadow does, on the first press
[Category(TestCategory.TouchLabLayoutRootPressShadow)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLayoutRootPressShadow : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LayoutRootPressShadow", () =>
	{
		var grid = new Microsoft.Maui.Controls.Grid { Children = { CreateLabel() }, Behaviors = { new TouchBehavior() } };
		var pressed = new Microsoft.Maui.Controls.VisualState { Name = TouchBehavior.PressedVisualState };
		pressed.Setters.Add(new Microsoft.Maui.Controls.Setter { Property = VisualElement.ShadowProperty, Value = new Shadow { Brush = Brush.Black, Radius = 8, Opacity = 0.5f } });
		var states = new Microsoft.Maui.Controls.VisualStateGroup { Name = "TouchStates" };
		states.States.Add(new Microsoft.Maui.Controls.VisualState { Name = TouchBehavior.UnpressedVisualState });
		states.States.Add(pressed);
		Microsoft.Maui.Controls.VisualStateManager.SetVisualStateGroups(grid, new VisualStateGroupList { states });
		return grid;
	}, items =>
	{
		SimulatePress(GetTouchBehavior(items[0]));
		return Task.CompletedTask;
	});
}

// The app binds the row's colour, which is null for these rows: the attach then leaves BackgroundColor alone, and the first press or hover paints
[Category(TestCategory.TouchLabLabelRootBoundColorPress)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootBoundColorPress : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootBoundColorPress", () => CreateLabelWithABoundColor(new TouchBehavior { PressedBackgroundColor = Colors.Red }), items =>
	{
		SimulatePress(GetTouchBehavior(items[0]));
		return Task.CompletedTask;
	});
}

[Category(TestCategory.TouchLabLabelRootBoundColorHover)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootBoundColorHover : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootBoundColorHover", () => CreateLabelWithABoundColor(new TouchBehavior { HoveredBackgroundColor = Colors.Green }), items =>
	{
		GetTouchBehavior(items[0]).HandleHover(CommunityToolkit.Maui.Core.HoverStatus.Entered);
		return Task.CompletedTask;
	});
}

[Category(TestCategory.TouchLabLabelRootThenAppSetsColor)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootThenAppSetsColor : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootThenAppSetsColor", () => CreateLabel(new TouchBehavior()), SetTheColorOfTheFirstRowAsync);
}

[Category(TestCategory.TouchLabLabelRootAppSetsColorWithoutBehavior)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabLabelRootAppSetsColorWithoutBehavior : TouchCrashLab
{
	[Fact]
	public Task Run() => RunListAsync("LabelRootAppSetsColorWithoutBehavior", () => CreateLabel(), SetTheColorOfTheFirstRowAsync);
}
