namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines whether, on iOS and Android, a <see cref="IMediaElement"/> stops or lowers the audio of other apps, such as the user's music, or plays together
/// with it.
/// </summary>
/// <remarks>
/// <para>
/// Desktop apps behave differently than mobile apps. On Windows and Mac Catalyst (desktop), other apps keep playing at their normal volume in every mode: no
/// mode changes what they do. On iOS and Android (mobile), the mode decides whether other apps' audio stops, gets quieter or keeps playing.
/// </para>
/// <para>
/// Media is audible while it is unmuted and its <see cref="IMediaElement.Volume"/> is above 0. Otherwise it is silent. Media without a sound track
/// counts as audible too, so mute it.
/// </para>
/// <para>When a mode applies, and what else it does:</para>
/// <list type="bullet">
/// <item><description>
/// iOS: <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/> stop other apps' audio when their media starts to play, not when the
/// <c>MediaElement</c> is created. An audible <see cref="DuckOthers"/> lowers it from the same moment. While media plays, a change of the mode,
/// <see cref="IMediaElement.ShouldMute"/> or <see cref="IMediaElement.Volume"/> applies at once, but other apps' audio that <see cref="DuckOthers"/> lowered
/// can stay lower until the media pauses. While it is paused, such a change doesn't stop or lower other apps' audio until the media plays. iOS shows media
/// controls on the lock screen and in Control Center (Now Playing) only for media that stops other apps' audio. Media that lowers it or lets it play can also
/// hide the controls of media that was paused before, as soon as its <c>MediaElement</c> is created. This lasts until media that stops other apps' audio plays.
/// </description></item>
/// <item><description>
/// Android: <see cref="DoNotMix"/> takes Android's audio focus when its media starts to play, <see cref="InterruptWhenAudible"/> once its media plays and is
/// audible. Android then tells the app that had the focus to stop. That app doesn't resume by itself when the media ends. <see cref="DuckOthers"/> takes the
/// focus while its media plays and is audible, only to lower other apps' audio. With these three modes, the media pauses when another app or another
/// <c>MediaElement</c> takes the focus for good. During a short interruption, such as a phone call, <see cref="IMediaElement.CurrentState"/> is
/// <see cref="MediaElementState.Paused"/>, then <see cref="MediaElementState.Playing"/> again. If Android refuses the focus, for example because the app is in the
/// background without the foreground service of the media notification, the media stays <see cref="MediaElementState.Paused"/>. <see cref="MixWithOthers"/>
/// doesn't take the focus.
/// </description></item>
/// </list>
/// <para>
/// On iOS and Mac Catalyst, all <c>MediaElement</c>s of an app share one audio session. When several play, the strongest mode applies to all of them:
/// <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/> win over an audible <see cref="DuckOthers"/>, which wins over
/// <see cref="MixWithOthers"/>, which wins over a silent <see cref="InterruptWhenAudible"/>. When one pauses, ends or is closed, the strongest mode of those
/// that still play applies.
/// A category that the app itself sets on that session after the <c>MediaElement</c> was created, for example to record audio, stays in place when the media
/// plays. On iOS, it then decides whether other apps' audio stops. Changing the mode replaces it, at the latest when the media plays again. Only a change between
/// two modes that set up the session in the same way leaves it in place: between <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/>, or
/// between <see cref="MixWithOthers"/> and a silent <see cref="DuckOthers"/>.
/// Creating another <c>MediaElement</c> can replace it too: at once if the new one uses <see cref="MixWithOthers"/>, <see cref="DuckOthers"/> or a silent
/// <see cref="InterruptWhenAudible"/>, otherwise later, for example when any media of the app starts to play or is unmuted while it plays.
/// </para>
/// <para>
/// On iOS, the apps that were stopped are told that they can resume once the handler of every <c>MediaElement</c> that has played is
/// disconnected, for example because its page was closed. Pausing or muting the media, or calling <c>MediaElement.Dispose()</c>, doesn't do that.
/// <see cref="DuckOthers"/> is different. Once an audible <see cref="DuckOthers"/> applies, and until a mode that stops other apps' audio applies again, all
/// other apps, also those that were stopped earlier, are told that they can resume already shortly after the last media of the app pauses or ends.
/// </para>
/// <para>
/// In every mode, audible media that plays is paused when the system reports that the headphones, or another device that played the sound, were unplugged or
/// disconnected. It stays paused until it is played again. <c>MediaElement</c> doesn't pause silent media then, but on iOS and Mac Catalyst the system's
/// player may.
/// </para>
/// <para>
/// When other headphones take over from the disconnected ones, the media pauses on iOS and Mac Catalyst and keeps playing on Windows. Android reports no disconnect
/// while another kind of external output, such as a Bluetooth headset, a USB device or an HDMI display, is still connected: the media then keeps playing.
/// </para>
/// <para>
/// Windows doesn't report headphones in a jack that it doesn't list as a device of its own: the media then keeps playing. When the removed device was the
/// only audio output, playback fails instead: <c>MediaElement.MediaFailed</c> is raised. The media can play on by itself once an output is connected again,
/// while <see cref="IMediaElement.CurrentState"/> is still <see cref="MediaElementState.Failed"/>.
/// </para>
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Plays the media together with other apps' audio, such as the user's music, which keeps playing on every platform. This is the default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// On iOS, the lock screen and Control Center then don't show the media's title, artwork and controls (Now Playing): Apple leaves out apps whose audio
	/// mixes with other apps' audio. Choose <see cref="DoNotMix"/> for media that needs them.
	/// </para>
	/// <para>
	/// On iOS, another <c>MediaElement</c> of the app can still stop other apps' audio, for example one in <see cref="DoNotMix"/> mode that plays.
	/// </para>
	/// </remarks>
	MixWithOthers = 0,

	/// <summary>
	/// Stops other apps' audio on iOS and Android when the media starts to play, even if it is muted. On Windows and Mac Catalyst, other apps keep playing.
	/// </summary>
	/// <remarks>
	/// Choose it for music, podcasts and films that need media controls on the iOS lock screen. On Android, the other apps don't resume by themselves when
	/// the media ends.
	/// </remarks>
	DoNotMix = 1,

	/// <summary>
	/// Lets other apps' audio play while this media is muted or its volume is 0. On iOS and Android, other apps' audio stops as soon as the media plays
	/// while it is unmuted and its volume is above 0. On Windows and Mac Catalyst, other apps keep playing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A <c>MediaElement</c> is unmuted at full volume by default: on iOS and Android, mute it before it plays to leave the user's music alone. Muting it again
	/// doesn't make other apps resume.
	/// </para>
	/// <para>
	/// On iOS and Mac Catalyst, silent media can put the audio session of the whole app in Apple's Ambient category. On iOS, Silent mode and locking
	/// the screen then silence all of the app's audio, not only this media. For background playback and picture-in-picture, prefer another mode: Apple
	/// describes both for its Playback category, which the other modes use.
	/// </para>
	/// </remarks>
	InterruptWhenAudible = 2,

	/// <summary>
	/// On iOS and Android, lowers the volume of other apps' audio while the media plays and can be heard, and brings it back when the media pauses,
	/// stops, ends or fails. Muting brings it back too, on iOS possibly only once the media pauses. On Windows and Mac Catalyst, <c>DuckOthers</c> doesn't
	/// lower other apps' audio. They keep playing at their normal volume.
	/// </summary>
	/// <remarks>
	/// <para>Use it for a short clip over the user's music. For longer media, use <see cref="DoNotMix"/> or <see cref="MixWithOthers"/>.</para>
	/// <para>On iOS and Android, other apps' audio stays lower while the media buffers, seeks with <c>MediaElement.SeekTo</c> or starts its next loop. It also
	/// stays lower while the next <see cref="IMediaElement.Source"/> loads, if you set it while the media plays or directly in <c>MediaElement.MediaEnded</c>,
	/// and it plays by itself (<see cref="IMediaElement.ShouldAutoPlay"/>) or you call <c>Play()</c> right away. If that media never loads, other apps' audio
	/// comes back once <c>MediaElement.MediaFailed</c> is raised. With a server that never answers, that can take minutes. If you set the <c>Source</c> later,
	/// other apps' audio can come back up in between. Media at volume 0 counts as muted. Media without a sound track counts as audible, so mute it.</para>
	/// <para>On Android, an app that plays speech, such as a podcast app, may pause until the media is done, and an app that Android doesn't lower, for
	/// example because it plays without the audio focus, keeps playing at full volume.</para>
	/// <para>On iOS, other apps' audio can stay lower until no <see cref="IMediaElement"/> of the app plays, for example when the
	/// media is muted but plays on.</para>
	/// <para>On iOS, sound that the app plays without a <c>MediaElement</c> can stop shortly after the media pauses, ends or is closed.</para>
	/// </remarks>
	DuckOthers = 3,
}
