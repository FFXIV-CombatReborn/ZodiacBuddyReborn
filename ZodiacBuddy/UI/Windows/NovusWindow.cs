using FFXIVClientStructs.FFXIV.Client.Game;
using ZodiacBuddy.Stages.Novus;

namespace ZodiacBuddy.UI.Windows;

/// <summary>
/// Novus information window.
/// </summary>
public class NovusWindow() : InformationWindow("Novus Zodiac Information")
{
	/// <inheritdoc/>
	protected override void DisplayRelicInfo(InventoryItem item)
	{
		if (!NovusRelic.Items.TryGetValue(item.ItemId, out var name))
		{
			return;
		}

		this.DisplayText(name
			.Replace("\u0152", "Oe")
			.Replace("\u0153", "oe"));

		var value = item.SpiritbondOrCollectability;
		this.DisplayProgress(value / 2000f, $"{value}/2000");
	}
}
