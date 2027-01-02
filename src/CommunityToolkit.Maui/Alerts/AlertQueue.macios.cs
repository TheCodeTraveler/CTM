using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Alerts;

// As on Android, one alert of a kind is on the screen at a time, and the next one appears when the one that it replaces has left
sealed class AlertQueue<TAlert> where TAlert : Alert
{
	TAlert? alertOnScreen;

	// The alert that was asked for last: the one on the screen, or the one that waits for it to leave
	public TAlert? Latest { get; private set; }

	public void ShowWhenScreenIsFree(TAlert alert)
	{
		var replacedAlert = Latest;
		Latest = alert;
		replacedAlert?.Dismiss();
		ShowLatestIfScreenIsFree();
	}

	// Call it for every alert that was dismissed, also for one that never appeared
	public void Remove(TAlert alert)
	{
		if (alertOnScreen == alert)
		{
			alertOnScreen = null;
		}

		if (Latest == alert)
		{
			Latest = null;
		}

		ShowLatestIfScreenIsFree();
	}

	void ShowLatestIfScreenIsFree()
	{
		if (alertOnScreen is null && Latest is TAlert alert)
		{
			alertOnScreen = alert;
			alert.Show();
		}
	}
}
