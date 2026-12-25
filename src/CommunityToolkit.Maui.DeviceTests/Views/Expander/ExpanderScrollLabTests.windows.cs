using System.Diagnostics;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// FORK ONLY lab: the scrolls of ScrolledCollectionViewWithBoundIsExpandedShowsEachItemsStateWithoutFrames, before and after the fix
public partial class ExpanderAnimationBehaviorTests
{
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task ScrollLab(int part)
	{
		SetupBuilder();
		string[] arms = ["before", "after"];
		var runs = new int[arms.Length];
		var misses = new int[arms.Length];
		var animationFrames = new int[arms.Length];
		var clock = Stopwatch.StartNew();

		for (var run = 0; clock.Elapsed < TimeSpan.FromSeconds(165); run++)
		{
			var arm = run % arms.Length;
			var expanders = new List<Expander>();
			List<string> fractionWrites = [];
			var collectionView = CreateCollectionView(expanders, 100, isRowExpanded: static row => row % 3 is 0, bindIsExpanded: true, fractionWrites);

			await HostInAPageAsync(collectionView, async _ =>
			{
				foreach (var row in new[] { 0, 50, 0, 75, 20, 75, 33 })
				{
					runs[arm]++;

					if (arm is 0)
					{
						collectionView.ScrollTo(row, position: ScrollToPosition.Start, animate: false);
					}
					else
					{
						await ScrollToRowAsync(collectionView, expanders, row);
					}

					var didTheRowsSettle = await AssertHelpers.Wait(() => FindShownExpander(expanders, row) is not null && GetShownExpanders(expanders).Count() > 2 && GetShownExpanders(expanders).All(ShowsTheStateOfItsRow), timeout: arm is 0 ? 1500 : layoutTimeout, interval: 20);
					misses[arm] += didTheRowsSettle ? 0 : 1;
				}

				animationFrames[arm] += fractionWrites.Count;
			});
		}

		Assert.Fail($"LAB part {part}: {string.Join("; ", arms.Select((arm, index) => $"{arm} missed {misses[index]} of {runs[index]}, animation frames {animationFrames[index]}"))}");
	}
}
