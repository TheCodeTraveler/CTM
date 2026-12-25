using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Behaviors;
using FrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using Image = Microsoft.Maui.Controls.Image;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY. Real mouse input on real .NET MAUI windows (the hosted runner has an interactive desktop).
public abstract class TouchCrashMouseLab : TouchCrashWindowLab
{
	const uint leftButtonDown = 0x0002;
	const uint leftButtonUp = 0x0004;

	protected static Task RunMouseAsync(string scenario, Func<View> createView, Func<Func<View>, Page> createPage, bool presses)
	{
		RecordUnhandledExceptions(scenario);

		return InvokeOnMainThreadAsync(async () =>
		{
			var commandRuns = 0;
			var views = new List<View>();
			var window = OpenWindow(createPage(() =>
			{
				var created = createView();
				var behavior = GetTouchBehavior(created);
				behavior.Command = new Command(() => commandRuns++);
				behavior.HoverStatusChanged += (_, e) => Log($"{scenario} hover status {e.Status}");
				behavior.CurrentTouchStatusChanged += (_, e) => Log($"{scenario} touch status {e.Status}");
				views.Add(created);
				return created;
			}));
			await Task.Delay(4000);
			var view = views.Single(static created => created.IsLoaded);
			Describe(scenario, "after attach", [view]);

			var platformWindow = (Microsoft.UI.Xaml.Window)(window.Handler?.PlatformView ?? throw new InvalidOperationException("The window has no platform window."));
			platformWindow.Activate();
			if (platformWindow.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
			{
				presenter.IsAlwaysOnTop = true;
			}

			for (var click = 1; click <= 3; click++)
			{
				MoveMouse(platformWindow, view, -60);
				await Task.Delay(500);
				MoveMouse(platformWindow, view, 0);
				await Task.Delay(100);
				MoveMouse(platformWindow, view, 2);
				await Task.Delay(1000);
				if (presses)
				{
					mouse_event(leftButtonDown, 0, 0, 0, 0);
					await Task.Delay(150);
					mouse_event(leftButtonUp, 0, 0, 0, 0);
					await Task.Delay(1000);
				}

				Describe(scenario, $"after round {click} (commandRuns={commandRuns})", [view]);
			}

			CloseWindow(window);
			await Task.Delay(1000);
			Log($"{scenario} SURVIVED commandRuns={commandRuns}");
		});
	}

	protected static Image CreateImageWithABoundColor(TouchBehavior behavior)
	{
		var image = new Image { Source = "touch_red.png", WidthRequest = 100, HeightRequest = 100, HorizontalOptions = LayoutOptions.Center, BindingContext = new Row("image", null), Behaviors = { behavior } };
		image.SetBinding(VisualElement.BackgroundColorProperty, new Binding(nameof(Row.HighlightColor)));
		return image;
	}

	protected static Page CreatePage(Func<View> createView) => new ContentPage { Content = new VerticalStackLayout { Padding = new Thickness(100), Children = { createView() } } };

	protected static Page CreatePageWithCollectionView(Func<View> createRow) => new ContentPage
	{
		Content = new CollectionView { ItemsSource = new[] { new Row("row a", null) }, ItemTemplate = new DataTemplate(createRow) }
	};

	static void MoveMouse(Microsoft.UI.Xaml.Window window, View view, int offset)
	{
		var platformView = (FrameworkElement)(view.Handler?.PlatformView ?? throw new InvalidOperationException("The view has no platform view."));
		var scale = platformView.XamlRoot.RasterizationScale;
		var center = platformView.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(platformView.ActualWidth / 2, platformView.ActualHeight / 2));
		var point = new NativePoint { X = (int)(center.X * scale) + offset, Y = (int)(center.Y * scale) + (offset < 0 ? 120 : offset) };
		ClientToScreen(WinRT.Interop.WindowNative.GetWindowHandle(window), ref point);
		SetCursorPos(point.X, point.Y);
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativePoint
	{
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

	[DllImport("user32.dll")]
	static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extraInfo);
}

[Category(TestCategory.TouchLabMousePressPageImage)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMousePressPageImage : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MousePressPageImage", () => new Image { Source = "touch_red.png", WidthRequest = 100, HeightRequest = 100, Behaviors = { new TouchBehavior { PressedBackgroundColor = Colors.LightGray, DefaultAnimationDuration = 250 } } }, CreatePage, true);
}

[Category(TestCategory.TouchLabMousePressPageImageBoundColorAnimated)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMousePressPageImageBoundColorAnimated : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MousePressPageImageBoundColorAnimated", () => CreateImageWithABoundColor(new TouchBehavior { PressedBackgroundColor = Colors.LightGray, DefaultAnimationDuration = 250 }), CreatePage, true);
}

[Category(TestCategory.TouchLabMousePressPageImageBoundColor)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMousePressPageImageBoundColor : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MousePressPageImageBoundColor", () => CreateImageWithABoundColor(new TouchBehavior { PressedBackgroundColor = Colors.LightGray }), CreatePage, true);
}

[Category(TestCategory.TouchLabMousePressPageGridShadow)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMousePressPageGridShadow : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MousePressPageGridShadow", () =>
	{
		var grid = new Microsoft.Maui.Controls.Grid { WidthRequest = 100, HeightRequest = 100, HorizontalOptions = LayoutOptions.Center, Behaviors = { new TouchBehavior() } };
		var pressed = new Microsoft.Maui.Controls.VisualState { Name = TouchBehavior.PressedVisualState };
		pressed.Setters.Add(new Microsoft.Maui.Controls.Setter { Property = VisualElement.ShadowProperty, Value = new Shadow { Brush = Brush.Black, Radius = 8, Opacity = 0.5f } });
		var states = new Microsoft.Maui.Controls.VisualStateGroup { Name = "TouchStates" };
		states.States.Add(new Microsoft.Maui.Controls.VisualState { Name = TouchBehavior.UnpressedVisualState });
		states.States.Add(pressed);
		Microsoft.Maui.Controls.VisualStateManager.SetVisualStateGroups(grid, new Microsoft.Maui.Controls.VisualStateGroupList { states });
		return grid;
	}, CreatePage, true);
}

[Category(TestCategory.TouchLabMousePressRowBoundColor)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMousePressRowBoundColor : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MousePressRowBoundColor", () => CreateLabelWithABoundColor(new TouchBehavior { PressedBackgroundColor = Colors.Red }), CreatePageWithCollectionView, true);
}

[Category(TestCategory.TouchLabMouseHoverRowBoundColor)]
[Collection(TestCollections.DisableParallelization)]
public sealed class TouchLabMouseHoverRowBoundColor : TouchCrashMouseLab
{
	[Fact]
	public Task Run() => RunMouseAsync("MouseHoverRowBoundColor", () => CreateLabelWithABoundColor(new TouchBehavior { HoveredBackgroundColor = Colors.Green }), CreatePageWithCollectionView, false);
}
