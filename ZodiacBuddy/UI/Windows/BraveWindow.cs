using FFXIVClientStructs.FFXIV.Client.Game;
using ZodiacBuddy.Stages.Brave;

namespace ZodiacBuddy.UI.Windows;

/// <summary>
/// Brave information window.
/// </summary>
public class BraveWindow() : InformationWindow("Zodiac Brave Information")
{
	/// <inheritdoc/>
	protected override void DisplayRelicInfo(InventoryItem item)
	{
		if (!BraveRelic.Items.TryGetValue(item.ItemId, out var name))
		{
			return;
		}

		this.DisplayText(name
			.Replace("\u0152", "Oe")
			.Replace("\u0153", "oe"));

		var mahatmaValue = (item.SpiritbondOrCollectability / 500) + 1;
		if (item.SpiritbondOrCollectability == 0)
		{
			mahatmaValue = 0;
		}

		this.DisplayProgress(mahatmaValue / 12f, $"{mahatmaValue}/12");

		var value = item.SpiritbondOrCollectability % 500;
		if (value == 1)
		{
			value -= 1;
		}

		this.DisplayProgress(value / 80f, $"{value / 2}/40");
	}
}
