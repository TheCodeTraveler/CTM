using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Alerts;

/// <summary>
/// Extension methods for <see cref="VisualElement"/>.
/// </summary>
public static class SnackbarVisualElementExtension
{
	/// <summary>
	/// Display snackbar anchored to <see cref="VisualElement"/>
	/// </summary>
	/// <param name="visualElement">Anchor element</param>
	/// <param name="message">Text of the snackbar</param>
	/// <param name="actionButtonText">Text of the snackbar button</param>
	/// <param name="action">Action of the snackbar button</param>
	/// <param name="duration">Snackbar duration</param>
	/// <param name="visualOptions">Snackbar visual options</param>
	/// <param name="token">Cancellation token</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="actionButtonText"/> is <see langword="null"/>.</exception>
	public static Task DisplaySnackbar(
		this VisualElement? visualElement,
		string message,
		Action? action = null,
		string actionButtonText = AlertDefaults.ActionButtonText,
		TimeSpan? duration = null,
		SnackbarOptions? visualOptions = null,
		CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(actionButtonText);

		return Snackbar.Make(message, action, actionButtonText, duration, visualOptions, visualElement).Show(token);
	}
}

/// <inheritdoc/>
public partial class Snackbar : ISnackbar
{
#if ANDROID || IOS || MACCATALYST
	// .NET MAUI opens the modal page of a start page only when the start page is loaded, which can take seconds on a slow device
	static readonly TimeSpan modalPageLoadedTimeout = TimeSpan.FromSeconds(5);
#endif

	static readonly WeakEventManager weakEventManager = new();

	bool isDisposed;
	WeakReference<IView>? weakView;

	/// <summary>
	/// Initializes a new instance of <see cref="Snackbar"/>
	/// </summary>
	public Snackbar()
	{
#if WINDOWS
		if (!Options.ShouldEnableSnackbarOnWindows)
		{
			throw new InvalidOperationException($"Additional setup is required in the Package.appxmanifest file to enable {nameof(Snackbar)} on Windows. Additonally, `{nameof(AppBuilderExtensions.UseMauiCommunityToolkit)}(options => options.{nameof(Options.SetShouldEnableSnackbarOnWindows)}({bool.TrueString.ToLower()});` must be called to enable Snackbar on Windows. See the Platform Specific Initialization section of the {nameof(Snackbar)} documentaion for more information: https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/snackbar")
			{
				HelpLink = "https://learn.microsoft.com/dotnet/communitytoolkit/maui/alerts/snackbar"
			};
		}
#endif

		Duration = GetDefaultTimeSpan();
		VisualOptions = new SnackbarOptions();
	}

	/// <summary>
	/// Occurs when the Snackbar is shown. On Android, iOS and Mac Catalyst, that is when it has fully appeared.
	/// </summary>
	public static event EventHandler Shown
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Occurs when Snackbar is dismissed.
	/// </summary>
	public static event EventHandler Dismissed
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Returns <see langword="true"/> if the <see cref="Snackbar"/> is currently visible.
	/// </summary>
	/// <remarks>
	/// On Android, iOS and Mac Catalyst, it becomes <see langword="true"/> when the Snackbar has fully appeared, usually after <c>Show</c> returns, and
	/// stays <see langword="true"/> until the Snackbar is gone. On iOS and Mac Catalyst with VoiceOver on, the Snackbar appears at once, so it can already be
	/// <see langword="true"/> when <c>Show</c> returns. To know when it appears, subscribe to <see cref="Shown"/> before calling <c>Show</c>.
	/// </remarks>
	public static bool IsShown { get; private set; }

	/// <inheritdoc/>
	public string Text
	{
		get;
		init => field = value ?? throw new ArgumentNullException(nameof(value));
	} = string.Empty;

	/// <inheritdoc/>
	public string ActionButtonText
	{
		get;
		init => field = value ?? throw new ArgumentNullException(nameof(value));
	} = AlertDefaults.ActionButtonText;

	/// <inheritdoc/>
	public SnackbarOptions VisualOptions { get; init; }

	/// <inheritdoc/>
	public TimeSpan Duration { get; init; }

	/// <inheritdoc/>
	public Action? Action { get; init; }

	/// <inheritdoc/>
	/// <remarks>
	/// The snackbar appears 8 units above the top edge of its anchor when the anchor is visible on the screen and the whole snackbar fits above it. Otherwise it
	/// appears where it goes without an anchor: at the bottom of the screen, or above a docked software keyboard. It stays there when the page scrolls
	/// or changes its layout, when the anchor moves or is removed, and when another page is shown. It is placed again, by the same rule, only when the
	/// window is rotated or resized, or when the software keyboard opens, changes its height or closes. A message that is too long for the room above
	/// the anchor is shown at the bottom of the screen. On Android, a snackbar shown on a modal page leaves with that page. Windows does not use the anchor.
	/// </remarks>
	public IView? Anchor
	{
		get => weakView is not null && weakView.TryGetTarget(out var view) ? view : null;
		init
		{
			if (value is null)
			{
				weakView = null;
				return;
			}

			weakView = new(value);
		}
	}

	/// <summary>
	/// Create new Snackbar
	/// </summary>
	/// <param name="message">Snackbar message</param>
	/// <param name="actionButtonText">Snackbar action button text</param>
	/// <param name="duration">Snackbar duration</param>
	/// <param name="action">Snackbar action</param>
	/// <param name="visualOptions">Snackbar visual options</param>
	/// <param name="anchor">Snackbar anchor</param>
	/// <returns>New instance of Snackbar</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="actionButtonText"/> is <see langword="null"/>.</exception>
	public static ISnackbar Make(
		string message,
		Action? action = null,
		string actionButtonText = AlertDefaults.ActionButtonText,
		TimeSpan? duration = null,
		SnackbarOptions? visualOptions = null,
		IView? anchor = null)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(actionButtonText);

		return new Snackbar
		{
			Text = message,
			Action = action,
			ActionButtonText = actionButtonText,
			Duration = duration ?? GetDefaultTimeSpan(),
			VisualOptions = visualOptions ?? new(),
			Anchor = anchor
		};
	}

	/// <summary>
	/// Dispose Snackbar
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Show Snackbar
	/// </summary>
	public virtual Task Show(CancellationToken token = default) => ShowPlatform(token);

	/// <summary>
	/// Dismiss Snackbar
	/// </summary>
	public virtual Task Dismiss(CancellationToken token = default) => DismissPlatform(token);

	internal static TimeSpan GetDefaultTimeSpan() => TimeSpan.FromSeconds(3);

#if ANDROID || IOS || MACCATALYST
	private static partial bool IsOpening(Page modalPage);

	Page? GetActiveModalPage()
	{
		var window = (Anchor as VisualElement)?.Window ?? Application.Current?.Windows.FirstOrDefault();

		return window?.Page?.Navigation.ModalStack.LastOrDefault();
	}

	// .NET MAUI raises Appearing of a modal page, and ShowPopup returns, before the page is on the screen: it would then cover the snackbar
	async Task WaitUntilActiveModalPageIsLoaded(CancellationToken token)
	{
		if (GetActiveModalPage() is not Page modalPage || !IsOpening(modalPage))
		{
			return;
		}

		var loadedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		modalPage.Loaded += OnLoaded;

		try
		{
			await loadedSource.Task.WaitAsync(modalPageLoadedTimeout, token);
		}
		catch (TimeoutException)
		{
			// The modal page never opened, for example because the app replaced the page below it: the snackbar is shown on that page
		}
		finally
		{
			modalPage.Loaded -= OnLoaded;
		}

		void OnLoaded(object? sender, EventArgs e) => loadedSource.TrySetResult();
	}
#endif

	void OnShown()
	{
		IsShown = true;
		weakEventManager.HandleEvent(this, EventArgs.Empty, nameof(Shown));
	}

	void OnDismissed()
	{
		IsShown = false;
		weakEventManager.HandleEvent(this, EventArgs.Empty, nameof(Dismissed));
	}
}