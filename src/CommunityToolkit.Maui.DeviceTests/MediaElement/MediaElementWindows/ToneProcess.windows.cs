using System.Diagnostics;
using System.Globalization;

namespace CommunityToolkit.Maui.DeviceTests;

// The other app: a second process that plays a tone again and again. Windows lowers audio per process, so a sound of the test app itself can't stand
// in for it. It ends by itself after two minutes, in case the test app is killed.
sealed class ToneProcess : IDisposable
{
	const string playingMessage = "playing";

	// A busy PC can take more than 30 s to start Windows PowerShell
	static readonly TimeSpan startTimeout = TimeSpan.FromMinutes(2);

	readonly Process process;

	ToneProcess(Process process) => this.process = process;

	/// <summary>
	/// Starts the process, and returns once it plays the tone.
	/// </summary>
	public static async Task<ToneProcess> StartAsync(string wavePath)
	{
		var startInfo = new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, RedirectStandardOutput = true, UseShellExecute = false };
		startInfo.ArgumentList.Add("-NoProfile");
		startInfo.ArgumentList.Add("-NonInteractive");
		startInfo.ArgumentList.Add("-Command");
		startInfo.ArgumentList.Add(string.Create(CultureInfo.InvariantCulture, $"$ErrorActionPreference = 'Stop'; (New-Object System.Media.SoundPlayer '{wavePath.Replace("'", "''", StringComparison.Ordinal)}').PlayLooping(); [Console]::Out.WriteLine('{playingMessage}'); Start-Sleep -Seconds 120"));
		var toneProcess = new ToneProcess(Process.Start(startInfo) ?? throw new InvalidOperationException("Windows PowerShell did not start."));
		try
		{
			await toneProcess.WaitUntilPlayingAsync();
			return toneProcess;
		}
		catch
		{
			toneProcess.Dispose();
			throw;
		}
	}

	public void Dispose()
	{
		process.Kill();

		// The next test measures the device: this tone must be gone by then
		process.WaitForExit();
		process.Dispose();
	}

	async Task WaitUntilPlayingAsync()
	{
		string? message;
		try
		{
			message = await process.StandardOutput.ReadLineAsync().WaitAsync(startTimeout);
		}
		catch (TimeoutException exception)
		{
			throw new TimeoutException($"The second process did not play its tone within {startTimeout.TotalSeconds} s.", exception);
		}

		if (message is not playingMessage)
		{
			throw new InvalidOperationException($"The second process ended, or wrote something else, before it played its tone: '{message}'.");
		}
	}
}