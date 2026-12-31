using RebornMaterial;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Configuration;

/// <summary>
/// Configuration class for weapons information window.
/// </summary>
[Node(ConfigNodes.RelicWindows)]
public class InformationWindowConfiguration
{
	internal const int MinimumProgressSize = 80;
	private const int MaximumProgressSize = 500;

	/// <summary>
	/// Gets or sets a value indicating whether to enable manual resizing of the weapons information window.
	/// </summary>
	[Setting("Manual size", "Keeps the size you drag these windows to instead of fitting them to their contents.")]
	public bool ManualSize { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether to enable click through the weapons information window.
	/// </summary>
	[Setting("Clickthrough", "Lets clicks pass through these windows. Turn this off here to use them again.")]
	public bool ClickThrough { get; set; }

	/// <summary>
	/// Gets or sets the color of the progress bar on weapons information.
	/// </summary>
	[Setting("Progress bar color", "The filled part of the bars in these windows.", Keywords = "colour", AllowTransparency = true)]
	public Vector4 ProgressColor { get; set; } = M3ColorMath.FromRgb(0x633494);

	/// <summary>
	/// Gets or sets a value indicating whether to resize automatically the progress bar.
	/// </summary>
	[Setting("Automatic progress bar width", "Makes the progress bars as wide as the rest of the window.")]
	public bool ProgressAutoSize { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating the size of the progress bar.
	/// </summary>
	[SettingRange(MinimumProgressSize, MaximumProgressSize, 1, Format = "%.0f px")]
	[Setting("Progress bar width", "Used while the automatic width is off.", Keywords = "size")]
	public int ProgressSize { get; set; } = 130;
}
