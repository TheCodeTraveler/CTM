using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace CommunityToolkit.Maui.DeviceTests;

// Reads how loud everything is that Windows mixes for the default playback device. Windows measures it before the volume of the device, so it also
// works on a muted PC (https://learn.microsoft.com/windows/win32/api/endpointvolume/nn-endpointvolume-iaudiometerinformation). The volume that an
// app shows in the mixer doesn't tell: Windows lowers an app by a separate factor.
static partial class PlaybackDeviceMeter
{
	const int renderDataFlow = 0;
	const int multimediaRole = 1;
	const uint allClassContexts = 23;

	// The mix of a device that plays nothing is exactly zero
	const float audiblePeak = 0.0005f;

	static readonly Guid deviceEnumeratorClassId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

	// One reading covers about 10 ms, and a looping sound has a short gap: the highest of many readings is the level of the sound
	static readonly TimeSpan window = TimeSpan.FromMilliseconds(300);
	static readonly TimeSpan readingInterval = TimeSpan.FromMilliseconds(20);
	static readonly TimeSpan soundStartTimeout = TimeSpan.FromSeconds(30);

	// Off the UI thread: the Core Audio objects are then created and released in the multithreaded apartment
	public static Task<float> GetPeakAsync() => Task.Run(async () =>
	{
		var meter = GetMeterOfTheDefaultDevice();
		var peak = 0f;
		var stopwatch = Stopwatch.StartNew();
		do
		{
			meter.GetPeakValue(out var reading);
			peak = Math.Max(peak, reading);
			await Task.Delay(readingInterval);
		}
		while (stopwatch.Elapsed < window);

		return peak;
	});

	public static async Task<bool> TryWaitForPeakAsync(Func<float, bool> isExpected, TimeSpan timeout)
	{
		var stopwatch = Stopwatch.StartNew();
		do
		{
			if (isExpected(await GetPeakAsync()))
			{
				return true;
			}
		}
		while (stopwatch.Elapsed < timeout);

		return false;
	}

	// Two readings must agree, because a sound that is just starting is not at its level yet
	public static async Task<float> WaitForSteadyPeakAsync()
	{
		List<float> peaks = [0f];
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < soundStartTimeout)
		{
			var peak = await GetPeakAsync();
			if (peak > audiblePeak && Math.Abs(peak - peaks[^1]) <= peak * 0.1f)
			{
				return peak;
			}

			peaks.Add(peak);
		}

		// The peaks tell a silent device from a sound that never settles, and their number tells a PC that was too busy to measure
		throw new TimeoutException(string.Create(CultureInfo.InvariantCulture,
			$"The playback device played no steady sound in {stopwatch.Elapsed.TotalSeconds:F1} s. Its {peaks.Count - 1} peaks: {string.Join(", ", peaks.Skip(1).Select(static peak => peak.ToString("F4", CultureInfo.InvariantCulture)))}."));
	}

	static IAudioMeterInformation GetMeterOfTheDefaultDevice()
	{
		Marshal.ThrowExceptionForHR(CoCreateInstance(deviceEnumeratorClassId, IntPtr.Zero, allClassContexts, typeof(IMMDeviceEnumerator).GUID, out var deviceEnumerator));
		deviceEnumerator.GetDefaultAudioEndpoint(renderDataFlow, multimediaRole, out var device);
		device.Activate(typeof(IAudioMeterInformation).GUID, allClassContexts, IntPtr.Zero, out var meter);
		return meter;
	}

	[LibraryImport("ole32.dll")]
	private static partial int CoCreateInstance(in Guid classId, IntPtr outer, uint classContext, in Guid interfaceId, out IMMDeviceEnumerator instance);

	// Only the methods that are called have their real signature. The others keep the order of the native interface.
	[GeneratedComInterface]
	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	internal partial interface IMMDeviceEnumerator
	{
		void EnumAudioEndpoints();
		void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
	}

	[GeneratedComInterface]
	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	internal partial interface IMMDevice
	{
		void Activate(in Guid interfaceId, uint classContext, IntPtr activationParameters, out IAudioMeterInformation meter);
	}

	[GeneratedComInterface]
	[Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
	internal partial interface IAudioMeterInformation
	{
		void GetPeakValue(out float peak);
	}
}