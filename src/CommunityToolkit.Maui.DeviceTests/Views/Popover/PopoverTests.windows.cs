using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using WApplication = Microsoft.UI.Xaml.Application;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFlyoutPlacementMode = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode;
using WFocusManager = Microsoft.UI.Xaml.Input.FocusManager;
using WFocusManagerGotFocusEventArgs = Microsoft.UI.Xaml.Input.FocusManagerGotFocusEventArgs;
using WFocusManagerLostFocusEventArgs = Microsoft.UI.Xaml.Input.FocusManagerLostFocusEventArgs;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRect = Windows.Foundation.Rect;
using WUnhandledExceptionEventArgs = Microsoft.UI.Xaml.UnhandledExceptionEventArgs;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	[Fact]
	public Task HidingTheFlyoutOutsideOfThePopoverCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		getPresenter().NativeFlyout?.Hide();
		var result = await WaitForStepAsync(showTask, "ShowAsync after the flyout was hidden");

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	// Hide() raises Closing like Escape and a click outside do, so this covers the gate for all three
	[Fact]
	public Task AFlyoutThatCannotBeDismissedStaysOpenWhenHidden() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		var presenter = getPresenter();

		// Act
		presenter.NativeFlyout?.Hide();

		// Assert
		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(popover.IsOpen);

		// Act
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task LeadingAndTrailingAreNotMirroredTwice() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Leading });
		await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
		var requestedPlacementMode = getPresenter().RequestedPlacementMode;
		var side = GetSideOfAnchor(GetNativePopoverBoundsInWindow(getPresenter()), GetAnchorBoundsInWindow(anchor));

		// Assert
		Assert.Equal(WFlyoutPlacementMode.Left, requestedPlacementMode);
		Assert.Equal(PopoverSide.Right, side);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, anchorFlowDirection: FlowDirection.RightToLeft);

	[Fact]
	public Task OpenedIsRaisedAfterTheFlyoutOpened() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var isFlyoutPresenterLoadedInOpened = false;
		// IsOpen is already true right after ShowAt, but WinUI raises its own Opened only once the FlyoutPresenter is loaded
		popover.Opened += (_, _) => isFlyoutPresenterLoadedInOpened = getPresenter().NativeFlyout?.Content is WFrameworkElement content && FindFlyoutPresenter(content)?.IsLoaded is true;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(isFlyoutPresenterLoadedInOpened);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	// Each test opens a window of the system's default size, and AppWindow.Resize sets the outer size, so the XamlRoot is smaller by the window frame
	const double windowFrameTolerance = 60;

	static async Task<Rect> ResizeWindowAsync(View anchor, double width, double height)
	{
		var window = anchor.Window ?? throw new InvalidOperationException("The anchor has no window.");
		window.Width = width;
		window.Height = height;

		Rect? previousWindowBounds = null;
		await AssertionExtensions.AssertEventually(() =>
		{
			var windowBounds = GetWindowBounds(anchor);
			var isResizedAndStill = windowBounds.Width <= width && windowBounds.Width >= width - windowFrameTolerance
				&& windowBounds.Height <= height && windowBounds.Height >= height - windowFrameTolerance
				&& windowBounds == previousWindowBounds
				&& IsInside(GetAnchorBoundsInWindow(anchor), windowBounds);
			previousWindowBounds = windowBounds;
			return isResizedAndStill;
		}, nativeStateTimeout, interval: 100, message: $"The window was not resized to {width} x {height} DIPs and laid out.");

		return GetWindowBounds(anchor);
	}

	// WinUI closes an open flyout whenever its window changes size, without raising Closing, so dismissal off can't keep it open
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ResizingTheWindowClosesThePopoverWithAnchorUnavailable(bool canBeDismissedByTappingOutsideOfPopover) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		await ResizeWindowAsync(anchor, 800, 600);
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom, CanBeDismissedByTappingOutsideOfPopover = canBeDismissedByTappingOutsideOfPopover });
		var presenter = getPresenter();

		// Act
		await ResizeWindowAsync(anchor, 600, 500);
		var result = await WaitForStepAsync(showTask, "ShowAsync after the window was resized");

		// Assert
		Assert.Equal(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
		Assert.Equal(PopoverAnchorAvailability.Available, presenter.GetAnchorAvailability(anchor));
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	}, horizontalOptions: LayoutOptions.Start, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task LongTextWrapsInsideTheWindow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 1;
		var oneLineLabel = new Label { Text = "One line" };
		var longLabel = new Label { Text = string.Join(' ', Enumerable.Repeat("This popover explains a setting in a few short sentences.", 8)) };
		var popover = CreatePopover(out var getPresenter, new VerticalStackLayout { Children = { oneLineLabel, longLabel } });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
		var windowBounds = GetWindowBounds(anchor);
		var oneLineHeight = ((WFrameworkElement)oneLineLabel.Handler!.PlatformView!).ActualHeight;
		var longLabelHeight = ((WFrameworkElement)longLabel.Handler!.PlatformView!).ActualHeight;
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.True(oneLineHeight > 0 && longLabelHeight > 1.5 * oneLineHeight, $"The long text is {longLabelHeight} DIPs high and one line is {oneLineHeight} DIPs, so it did not wrap.");
		Assert.True(windowBounds.Inflate(tolerance, tolerance).Contains(bodyBounds), $"The popover {bodyBounds} is not inside the window {windowBounds}.");
	});

	// Layout rounding and single-precision transforms put an edge that touches the window up to a fraction of a DIP outside it
	static bool IsInside(Rect bounds, Rect windowBounds) =>
		bounds.Left >= windowBounds.Left - 1 && bounds.Top >= windowBounds.Top - 1
		&& bounds.Right <= windowBounds.Right + 1 && bounds.Bottom <= windowBounds.Bottom + 1;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativeFlyout?.IsOpen is true;

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.NativeFlyout;

	static bool IsShown(object nativePopover) => nativePopover is WFlyout { IsOpen: true };

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		if (presenter.NativeFlyout?.Content is not WFrameworkElement content)
		{
			throw new InvalidOperationException("The flyout is not shown.");
		}

		// The FlyoutPresenter is the body of the flyout: its border and background surround the popover content
		var body = FindFlyoutPresenter(content) ?? content;
		return GetBoundsInWindow(body);
	}

	static Rect GetAnchorBoundsInWindow(View anchor) =>
		GetBoundsInWindow(anchor.Handler?.PlatformView as WFrameworkElement ?? throw new InvalidOperationException("The anchor has no platform view."));

	static Rect GetWindowBounds(View anchor)
	{
		var xamlRoot = (anchor.Handler?.PlatformView as WFrameworkElement)?.XamlRoot ?? throw new InvalidOperationException("The anchor is not in a window.");
		return new Rect(0, 0, xamlRoot.Size.Width, xamlRoot.Size.Height);
	}

	static WFlyoutPresenter? FindFlyoutPresenter(WFrameworkElement content)
	{
		for (var current = WVisualTreeHelper.GetParent(content); current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (current is WFlyoutPresenter flyoutPresenter)
			{
				return flyoutPresenter;
			}
		}

		return null;
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public Task DiagnoseTheFocusEventOrderAroundClosed(bool shouldFocusAnEntry, bool shouldCloseWithCloseAsync) => RunWithAnchorAsync(async (_, anchor) =>
	{
		var trace = new List<string>();
		var stopwatch = System.Diagnostics.Stopwatch.StartNew();
		var entry = new Entry { Text = "Focused" };
		View content = shouldFocusAnEntry ? new VerticalStackLayout { Children = { entry } } : new Label { Text = "Not focusable" };
		PopoverPresenter? presenter = null;
		var popover = new Popover { Content = content, CreatePresenter = () => presenter = new PopoverPresenter() };
		var xamlRoot = ((WFrameworkElement)(anchor.Handler?.PlatformView ?? throw new InvalidOperationException("No anchor platform view."))).XamlRoot;
		WeakReference? entryReference = null;
		WeakReference? focusedBeforeCloseReference = null;

		WFocusManager.GotFocus += OnGotFocus;
		WFocusManager.LostFocus += OnLostFocus;
		WApplication.Current.UnhandledException += OnUnhandledException;
		popover.Closed += OnPopoverClosed;
		var releaseEvent = new ManualResetEventSlim(true);

		try
		{
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
			Add($"Opened focused={DescribeFocusedElement()}");
			if (shouldFocusAnEntry)
			{
				entry.Focus();
				await AssertionExtensions.AssertEventually(() => entry.IsFocused, nativeStateTimeout, message: "The Entry did not get focus.");
				entryReference = CreateWeakReferenceToPlatformView(entry);
			}

			if (presenter?.NativeFlyout is WFlyout nativeFlyout)
			{
				nativeFlyout.Closing += (_, _) => Add($"FlyoutClosing focused={DescribeFocusedElement()}");
				nativeFlyout.Closed += (_, _) => Add($"FlyoutClosed focused={DescribeFocusedElement()}");
			}

			focusedBeforeCloseReference = CreateWeakReferenceToFocusedElement();
			Add($"BeforeClose focused={DescribeFocusedElement()}");
			releaseEvent = await BlockTheFinalizerThreadAsync();

			if (shouldCloseWithCloseAsync)
			{
				var closeTask = popover.CloseAsync();
				Add($"CloseAsyncReturned focused={DescribeFocusedElement()}");
				await WaitForStepAsync(closeTask, "CloseAsync");
			}
			else
			{
				presenter?.NativeFlyout?.Hide();
				Add($"HideReturned focused={DescribeFocusedElement()}");
			}

			await WaitForStepAsync(showTask, "ShowAsync after the close");
			await Task.Delay(1000);
		}
		catch (Exception exception)
		{
			Add($"STOPPED {exception.GetType().Name}: {exception.Message}");
		}
		finally
		{
			WFocusManager.GotFocus -= OnGotFocus;
			WFocusManager.LostFocus -= OnLostFocus;
			WApplication.Current.UnhandledException -= OnUnhandledException;
			releaseEvent.Set();
		}

		Assert.Fail($"DIAG focusEntry={shouldFocusAnEntry} closeAsync={shouldCloseWithCloseAsync}: {string.Join(" | ", trace)}");

		void Add(string step) => trace.Add($"{stopwatch.ElapsedMilliseconds}ms {step}");

		string Describe(object? element) => element is null
			? "null"
			: element.GetType().Name
				+ (entryReference?.Target is object entryView && ReferenceEquals(element, entryView) ? "[Entry]" : string.Empty)
				+ (focusedBeforeCloseReference?.Target is object focusedView && ReferenceEquals(element, focusedView) ? "[FocusedBeforeClose]" : string.Empty);

		// In a method of its own, so that no frame that is still running during the collection in Closed keeps the focused element reachable;
		// after that collection, reading the focused element can fail like reading OldFocusedElement does
		[MethodImpl(MethodImplOptions.NoInlining)]
		string DescribeFocusedElement()
		{
			try
			{
				return Describe(WFocusManager.GetFocusedElement(xamlRoot));
			}
			catch (Exception exception)
			{
				return $"THREW {exception.GetType().Name} 0x{exception.HResult:X8}";
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference CreateWeakReferenceToFocusedElement() => new(WFocusManager.GetFocusedElement(xamlRoot) ?? new object());

		void OnGotFocus(object? sender, WFocusManagerGotFocusEventArgs e)
		{
			try
			{
				Add($"GotFocus {Describe(e.NewFocusedElement)}");
			}
			catch (Exception exception)
			{
				Add($"GotFocus THREW {exception.GetType().Name} 0x{exception.HResult:X8}");
			}
		}

		void OnLostFocus(object? sender, WFocusManagerLostFocusEventArgs e)
		{
			try
			{
				Add($"LostFocus {Describe(e.OldFocusedElement)}");
			}
			catch (Exception exception)
			{
				Add($"LostFocus THREW {exception.GetType().Name} 0x{exception.HResult:X8}");
			}
		}

		void OnPopoverClosed(object? sender, IPopoverResult result)
		{
			Add($"PopoverClosed {result.CloseReason} focused={DescribeFocusedElement()}");
			GC.Collect();
			Add($"GcDone entryAlive={entryReference?.IsAlive} focusedBeforeCloseAlive={focusedBeforeCloseReference?.IsAlive}");
		}

		void OnUnhandledException(object sender, WUnhandledExceptionEventArgs e)
		{
			e.Handled = true;
			Add($"Unhandled {e.Exception?.GetType().Name} 0x{e.Exception?.HResult:X8} {e.Message}");
		}
	});

	// WinUI raises FocusManager.LostFocus for the Entry after Closed, and .NET MAUI's handler of it terminated the app when a full collection in
	// between, here in the app's Closed handler, had found the Entry of the closed popover unreachable
	[Fact]
	public Task AFullCollectionInClosedRaisesNoUnhandledExceptionWhenAnEntryOfThePopoverHadFocus() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var entry = new Entry { Text = "Focused" };
		PopoverPresenter? presenter = null;
		var popover = new Popover { Content = new VerticalStackLayout { Children = { entry } }, CreatePresenter = () => presenter = new PopoverPresenter() };
		var unhandledExceptions = new List<Exception>();
		var wasLostFocusOfTheEntryRaisedAfterTheCollection = false;
		var focusMovedAfterClosedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		entry.Focus();
		await AssertionExtensions.AssertEventually(() => entry.IsFocused, nativeStateTimeout, message: "The Entry of the popover did not get focus.");
		var entryPlatformViewReference = CreateWeakReferenceToPlatformView(entry);
		var finalizerThreadReleaseEvent = await BlockTheFinalizerThreadAsync();

		WApplication.Current.UnhandledException += OnUnhandledException;
		popover.Closed += OnClosed;

		try
		{
			// Act
			// CloseAsync raises Closed only after a continuation, which can lose the race against the queued focus events
			presenter?.NativeFlyout?.Hide();
			await WaitForStepAsync(showTask, "ShowAsync after the flyout was hidden");
			await WaitForStepAsync(focusMovedAfterClosedSource.Task, "FocusManager.GotFocus after Closed");
		}
		finally
		{
			WFocusManager.LostFocus -= OnFocusManagerLostFocus;
			WFocusManager.GotFocus -= OnFocusManagerGotFocus;
			WApplication.Current.UnhandledException -= OnUnhandledException;
			finalizerThreadReleaseEvent.Set();
		}

		// Assert
		Assert.Empty(unhandledExceptions);
		Assert.True(wasLostFocusOfTheEntryRaisedAfterTheCollection, "WinUI did not raise FocusManager.LostFocus for the Entry after the collection in Closed.");

		void OnClosed(object? sender, IPopoverResult result)
		{
			WFocusManager.LostFocus += OnFocusManagerLostFocus;
			WFocusManager.GotFocus += OnFocusManagerGotFocus;

			// A blocking collection pumps no messages, so WinUI raises the queued focus events only after it ends
			GC.Collect();
		}

		void OnFocusManagerLostFocus(object? sender, WFocusManagerLostFocusEventArgs e)
		{
			if (entryPlatformViewReference.Target is object entryPlatformView && ReferenceEquals(e.OldFocusedElement, entryPlatformView))
			{
				wasLostFocusOfTheEntryRaisedAfterTheCollection = true;
			}
		}

		void OnFocusManagerGotFocus(object? sender, WFocusManagerGotFocusEventArgs e) => focusMovedAfterClosedSource.TrySetResult();

		// Unhandled, the exception terminates the test app
		void OnUnhandledException(object sender, WUnhandledExceptionEventArgs e)
		{
			e.Handled = true;
			unhandledExceptions.Add(e.Exception);
		}
	});

	// Weak and in a method of its own, so that the test doesn't keep the Entry reachable the way the fix under test does
	static WeakReference CreateWeakReferenceToPlatformView(View view) =>
		new(view.Handler?.PlatformView ?? throw new InvalidOperationException("The view has no platform view."));

	// WinUI deletes an element, and its queued FocusManager.LostFocus can no longer fail, once the finalizer thread released the .NET wrapper that a
	// full collection found unreachable; a busy finalizer thread leaves that window open, and blocking it makes the window certain
	static async Task<ManualResetEventSlim> BlockTheFinalizerThreadAsync()
	{
		var releaseEvent = new ManualResetEventSlim();
		var blockedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		CreateGarbageThatBlocksTheFinalizerThread(blockedSource, releaseEvent);
		GC.Collect(0);

		try
		{
			await WaitForStepAsync(blockedSource.Task, "Blocking the finalizer thread");
		}
		catch
		{
			releaseEvent.Set();
			throw;
		}

		return releaseEvent;
	}

	// Created in its own method so that nothing on the caller's stack keeps it alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static void CreateGarbageThatBlocksTheFinalizerThread(TaskCompletionSource blockedSource, ManualResetEventSlim releaseEvent) =>
		_ = new FinalizerThreadBlocker(blockedSource, releaseEvent);

	static Rect GetBoundsInWindow(WFrameworkElement element)
	{
		var rootElement = element.XamlRoot?.Content ?? throw new InvalidOperationException("The element is not in a window.");
		var bounds = element.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));

		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, _ => scenario());

	sealed class FinalizerThreadBlocker(TaskCompletionSource blockedSource, ManualResetEventSlim releaseEvent)
	{
		// Ends the block even if the test never releases it, so that the finalizers of the later tests still run
		static readonly TimeSpan blockTimeout = TimeSpan.FromSeconds(30);

		~FinalizerThreadBlocker()
		{
			blockedSource.TrySetResult();
			releaseEvent.Wait(blockTimeout);
		}
	}
}