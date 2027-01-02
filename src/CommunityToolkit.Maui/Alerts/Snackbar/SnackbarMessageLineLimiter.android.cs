using Android.Widget;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

// Lets the message of a snackbar use the free height of the window. A TextView ends a text that is too long with an ellipsis only at its maximum
// number of lines, not at its maximum height, so the free height is applied as a number of lines.
sealed class SnackbarMessageLineLimiter
{
	readonly View snackbarView;
	readonly TextView messageView;

	int limitedToHeight;

	public SnackbarMessageLineLimiter(View snackbarView, TextView messageView)
	{
		this.snackbarView = snackbarView;
		this.messageView = messageView;
		messageView.SetMaxLines(int.MaxValue);
	}

	static int CountLinesWithin(Android.Text.Layout textLayout, int height)
	{
		var lineCount = 0;
		while (lineCount < textLayout.LineCount && textLayout.GetLineBottom(lineCount) <= height)
		{
			lineCount++;
		}

		return Math.Max(lineCount, 1);
	}

	// Call it after a layout pass of the snackbar. It returns whether the laid-out message fits: a frame of one that does not would show it
	// beyond the free height, and the layout pass that it asks for makes it fit.
	public bool TryLimitToHeight(int maximumHeight)
	{
		if (messageView.Layout is not Android.Text.Layout textLayout)
		{
			return true;
		}

		var hasMoreRoom = maximumHeight > limitedToHeight;
		limitedToHeight = maximumHeight;

		// The layout has only the lines up to the current limit: the next layout pass has them all, and is limited then
		if (hasMoreRoom && messageView.MaxLines != int.MaxValue)
		{
			messageView.SetMaxLines(int.MaxValue);
			return true;
		}

		// Everything in the snackbar but the text: the paddings, and an action button that is too wide to stay next to the message
		var textHeight = messageView.Height - messageView.CompoundPaddingTop - messageView.CompoundPaddingBottom;
		var freeTextHeight = maximumHeight - (snackbarView.Height - textHeight);

		if (textLayout.Height > freeTextHeight && CountLinesWithin(textLayout, freeTextHeight) is var maximumLines && maximumLines != messageView.MaxLines)
		{
			messageView.SetMaxLines(maximumLines);
			return false;
		}

		return true;
	}
}
