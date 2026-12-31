using Newtonsoft.Json;
using System.Collections.Generic;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Configuration;

/// <summary>
/// Configuration class for Nexus relic.
/// </summary>
[Node(ConfigNodes.BonusLight)]
public class BonusLightConfiguration
{
	private const int MinimumSound = 1;
	private const int MaximumSound = 16;

	/// <summary>
	/// Gets the list of Territory Id of duty with bonus of light.
	/// </summary>
	[JsonIgnore] public List<uint> ActiveBonus { get; } = [];

	/// <summary>
	/// Gets or sets a value indicating whether to display the current duty with light bonus on the Novus information window.
	/// </summary>
	[Setting("Show bonus duties in the relic windows", "Lists the duties that currently have the light bonus.")]
	public bool DisplayBonusDuty { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether to notify the user of new duty with bonus light when the relic is not equipped.
	/// </summary>
	[Setting("Only notify with a relic equipped", "Stays quiet about new bonus duties unless a Novus or Zodiac Brave relic is equipped.")]
	public bool NotifyLightBonusOnlyWhenEquipped { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether play sound when notifying about the bonus of light.
	/// </summary>
	[Setting("Play a sound", "Plays a sound along with the light bonus message.")]
	public bool PlaySoundOnLightBonusNotification { get; set; } = true;

	/// <summary>
	/// Gets or sets the sound to play when notifying about the bonus of light.
	/// </summary>
	[DependsOn(nameof(PlaySoundOnLightBonusNotification))]
	[SettingRange(MinimumSound, MaximumSound, 1)]
	[Setting("Notification sound", "One of the game's chat sounds, <se.1> to <se.16>.")]
	public int LightBonusNotificationSound { get; set; } = 9;
}
