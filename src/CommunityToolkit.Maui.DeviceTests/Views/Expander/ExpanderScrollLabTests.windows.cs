using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Maui.Views;
using WItemsView = Microsoft.UI.Xaml.Controls.ItemsView;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY lab: how often a CollectionView on Windows stops one row past the row it was asked to scroll to, with Expander rows and with plain rows
public partial class ExpanderAnimationBehaviorTests
{
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	public async Task ScrollLab(int part)
	{
		SetupBuilder();
		string[] arms = ["expander", "expanderWithoutBehavior", "plain"];
		var runs = arms.ToDictionary(static arm => arm, static _ => 0);
		var misses = arms.ToDictionary(static arm => arm, static _ => 0);
		var repaired = arms.ToDictionary(static arm => arm, static _ => 0);
		List<string> details = [];
		var clock = Stopwatch.StartNew();

		for (var run = 0; clock.Elapsed < TimeSpan.FromSeconds(220); run++)
		{
			var arm = arms[run % arms.Length];
			var collectionView = CreateLabCollectionView(arm, out var rows);

			await HostInAPageAsync(collectionView, async _ =>
			{
				var itemsView = collectionView.Handler?.PlatformView is Microsoft.UI.Xaml.DependencyObject root ? FindItemsView(root) : null;
				var previousRow = -1;

				foreach (var target in new[] { 0, 50, 0, 75, 20, 75, 33 })
				{
					List<string> samples = [];
					runs[arm]++;
					collectionView.ScrollTo(target, position: ScrollToPosition.Start, animate: false);
					var wait = Stopwatch.StartNew();
					var didSettle = false;

					while (wait.ElapsedMilliseconds < 1500 && !didSettle)
					{
						samples.Add($"{wait.ElapsedMilliseconds}ms {Describe(rows, itemsView)}");
						await Task.Delay(15);
						didSettle = IsSettled(rows, target);
					}

					if (!didSettle)
					{
						misses[arm]++;
						var end = Describe(rows, itemsView);
						collectionView.ScrollTo(target, position: ScrollToPosition.Start, animate: false);
						var isRepaired = await AssertHelpers.Wait(() => IsSettled(rows, target), timeout: 3000);
						repaired[arm] += isRepaired ? 1 : 0;

						if (details.Count < 6)
						{
							details.Add($"LAB MISS {arm} run {run} {previousRow}->{target} end {end} | second scroll {(isRepaired ? "repaired" : "did not repair")}: {Describe(rows, itemsView)} | {string.Join(" || ", samples.Distinct().Take(14))}");
						}
					}

					previousRow = target;
				}
			});
		}

		Assert.Fail($"LAB part {part}: {string.Join("; ", arms.Select(arm => $"{arm} missed {misses[arm]} of {runs[arm]}, second scroll repaired {repaired[arm]}"))}\n{string.Join("\n", details)}");
	}

	static CollectionView CreateLabCollectionView(string arm, out List<View> rows)
	{
		List<View> created = [];
		rows = created;

		return new CollectionView
		{
			WidthRequest = 300,
			HeightRequest = 500,
			ItemsSource = Enumerable.Range(0, 100).Select(static number => new ExpanderRow(number, number % 3 is 0)).ToList(),
			ItemTemplate = new DataTemplate(() =>
			{
				View row;

				if (arm is "plain")
				{
					var content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight };
					content.SetBinding(VisualElement.IsVisibleProperty, static (ExpanderRow item) => item.IsExpanded);
					row = new VerticalStackLayout { Children = { new Label { Text = "Header", HeightRequest = headerHeight }, content } };
				}
				else
				{
					var expander = CreateExpander(withBehavior: arm is "expander");
					expander.SetBinding(Expander.IsExpandedProperty, static (ExpanderRow item) => item.IsExpanded);
					row = expander;
				}

				created.Add(row);
				return row;
			})
		};
	}

	static List<View> GetShownRows(List<View> rows) => [.. rows.Where(static row => row.BindingContext is ExpanderRow && row.Handler is not null && GetVisibleRect(row) is not null)];

	static bool IsSettled(List<View> rows, int target)
	{
		var shown = GetShownRows(rows);
		return shown.Count > 2
			&& shown.Any(row => ((ExpanderRow)row.BindingContext).Number == target)
			&& shown.All(static row => IsAbout(GetPlatformRect(row).Height, ((ExpanderRow)row.BindingContext).IsExpanded ? expandedHeight : headerHeight));
	}

	static string Describe(List<View> rows, WItemsView? itemsView)
	{
		var shown = GetShownRows(rows).Select(static row => (((ExpanderRow)row.BindingContext).Number, Rect: GetPlatformRect(row))).OrderBy(static row => row.Rect.Top).ToList();
		return string.Create(CultureInfo.InvariantCulture, $"offset {itemsView?.ScrollView?.VerticalOffset:F0} of {itemsView?.ScrollView?.ExtentHeight:F0}: {string.Join(",", shown.Select(static row => string.Create(CultureInfo.InvariantCulture, $"{row.Number}@{row.Rect.Top:F0}+{row.Rect.Height:F0}")))}");
	}

	static WItemsView? FindItemsView(Microsoft.UI.Xaml.DependencyObject root)
	{
		if (root is WItemsView itemsView)
		{
			return itemsView;
		}

		for (var index = 0; index < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); index++)
		{
			if (FindItemsView(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index)) is WItemsView found)
			{
				return found;
			}
		}

		return null;
	}
}
