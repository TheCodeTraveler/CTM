using System.Diagnostics;
using System.Globalization;

namespace CommunityToolkit.Maui.DeviceTests;

// The other app: a second process that plays a tone again and again. Windows lowers audio per process, so a sound of the test app itself can't stand
// in for it. It ends by itself after two minutes, in case the test app is killed.
sealed class ToneProcess : IDisposable
{
	readonly Process process;

	ToneProcess(Process process) => this.process = process;

	public static ToneProcess Start(string wavePath)
	{
		var startInfo = new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, UseShellExecute = false };
		startInfo.ArgumentList.Add("-NoProfile");
		startInfo.ArgumentList.Add("-NonInteractive");
		startInfo.ArgumentList.Add("-Command");
		startInfo.ArgumentList.Add(string.Create(CultureInfo.InvariantCulture, $"(New-Object System.Media.SoundPlayer '{wavePath.Replace("'", "''", StringComparison.Ordinal)}').PlayLooping(); Start-Sleep -Seconds 120"));
		return new(Process.Start(startInfo) ?? throw new InvalidOperationException("Windows PowerShell did not start."));
	}

	public void Dispose()
	{
		process.Kill();

		// The next test measures the device: this tone must be gone by then
		process.WaitForExit();
		process.Dispose();
	}
}