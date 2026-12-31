using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Configuration;

/// <summary>
/// Configuration class for Nexus relic.
/// </summary>
[Node(ConfigNodes.Novus)]
public class NovusConfiguration
{
	/// <summary>
	/// Gets or sets a value indicating whether to display the information about equipped relics.
	/// </summary>
	[Setting("Show Novus information", "Opens a small window with the relic's light while it's equipped.")]
	public bool DisplayRelicInfo { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether to show the actual numbers in the RelicGlass addon.
	/// </summary>
	[Setting("Show light numbers in the relic glass", "Adds the exact amount of light to the glass's text.")]
	public bool ShowNumbersInRelicGlass { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether to not display the first message on the RelicGlass addon.
	/// </summary>
	[Setting("Skip the relic glass text animation", "Shows the result right away.")]
	public bool DontPlayRelicGlassAnimation { get; set; } = true;
}
