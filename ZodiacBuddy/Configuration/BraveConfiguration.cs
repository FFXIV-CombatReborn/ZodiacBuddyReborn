using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Configuration;

/// <summary>
/// Configuration class for Zodiac Brave relic.
/// </summary>
[Node(ConfigNodes.Brave)]
public class BraveConfiguration
{
	/// <summary>
	/// Gets or sets a value indicating whether to display the information about the equipped relic.
	/// </summary>
	[Setting("Show Zodiac Brave information", "Opens a small window with the relic's mahatma progress while it's equipped.")]
	public bool DisplayRelicInfo { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether to show the actual numbers in the RelicMagicite addon.
	/// </summary>
	[Setting("Show light numbers in the relic magicite", "Adds the exact amount of light to the magicite's text.")]
	public bool ShowNumbersInRelicMagicite { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether to not display the first message on the RelicMagicite addon.
	/// </summary>
	[Setting("Skip the relic magicite text animation", "Shows the result right away.")]
	public bool DontPlayRelicMagiciteAnimation { get; set; } = true;
}
