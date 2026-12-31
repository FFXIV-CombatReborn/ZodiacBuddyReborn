using FFXIVClientStructs.FFXIV.Client.Game;

namespace ZodiacBuddy.Engine.Helpers;

/// <summary>
/// Utility methods.
/// </summary>
internal static class InventoryHelper
{
	/// <summary>
	/// Return the item equipped on the slot id.
	/// </summary>
	/// <param name="index">Slot index of the desired item.</param>
	/// <returns>Equipped item on the slot or the default item 0.</returns>
	public static unsafe InventoryItem GetEquippedItem(int index)
	{
		var im = InventoryManager.Instance();
		if (im == null)
		{
			return default;
		}

		var equipped = im->GetInventoryContainer(InventoryType.EquippedItems);
		if (equipped == null)
		{
			return default;
		}

		var slot = equipped->GetInventorySlot(index);
		return slot == null ? default : *slot;
	}
}
