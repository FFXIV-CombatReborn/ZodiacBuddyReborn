using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using System.Collections.Generic;
using FFXIVGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace ZodiacBuddy.Engine.Fates;

internal static unsafe partial class FateTargeting
{
	private const uint InvalidMotivationNpcEntityId = 0xE0000000;

	internal static ushort GetFateId(IGameObject obj)
		=> obj.Address == nint.Zero ? (ushort)0 : ((FFXIVGameObject*)obj.Address)->FateId;

	internal static uint GetNameplateIconId(IGameObject obj)
		=> obj.Address == nint.Zero ? 0u : ((FFXIVGameObject*)obj.Address)->NamePlateIconId;

	internal static bool IsHostileEnemy(IBattleNpc npc)
	{
		try
		{
			return ObjectFunctions.IsHostile(npc);
		}
		catch
		{
			return npc.BattleNpcKind == BattleNpcSubKind.Combatant;
		}
	}

	internal static bool IsAttackableEnemy(IBattleNpc npc)
		=> npc.Address != nint.Zero
			&& !npc.IsDead
			&& npc.CurrentHp != 0
			&& npc.IsTargetable
			&& IsHostileEnemy(npc);

	internal static bool IsFateEnemy(IGameObject obj, ushort fateId)
		=> fateId != 0
			&& obj is IBattleNpc npc
			&& GetFateId(obj) == fateId
			&& IsAttackableEnemy(npc);

	internal static bool IsFriendlyFateNpc(IBattleNpc npc, ushort fateId)
		=> fateId != 0
			&& !npc.IsDead
			&& npc.MaxHp > 0
			&& GetFateId(npc) == fateId
			&& !IsAttackableEnemy(npc);

	internal static bool TryGetFriendlyFateNpc(ulong gameObjectId, ushort fateId, out IBattleNpc npc)
	{
		if (gameObjectId != 0
			&& TryGetObject(gameObjectId, out var obj)
			&& obj is IBattleNpc candidate
			&& IsFriendlyFateNpc(candidate, fateId))
		{
			npc = candidate;
			return true;
		}

		npc = default!;
		return false;
	}

	internal static void TrackVisibleFateEnemyIds(ushort fateId, HashSet<ulong> knownFateEnemyIds)
	{
		if (fateId == 0)
		{
			return;
		}

		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc
				&& GetFateId(npc) == fateId
				&& IsAttackableEnemy(npc))
			{
				knownFateEnemyIds.Add(npc.GameObjectId);
			}
		}
	}

	internal static int CountKnownEnemiesStillTagged(ushort fateId, HashSet<ulong> knownFateEnemyIds)
	{
		if (fateId == 0 || knownFateEnemyIds.Count == 0)
		{
			return 0;
		}

		var count = 0;
		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc
				&& knownFateEnemyIds.Contains(npc.GameObjectId)
				&& GetFateId(npc) == fateId)
			{
				count++;
			}
		}
		return count;
	}

	internal static IGameObject? FindByEntityId(uint entityId)
	{
		if (entityId == 0 || entityId == InvalidMotivationNpcEntityId)
		{
			return null;
		}

		foreach (var obj in Svc.Objects)
		{
			if (obj.EntityId == entityId)
			{
				return obj;
			}
		}

		return null;
	}

	internal static bool TryGetObject(ulong gameObjectId, out IGameObject obj)
	{
		foreach (var candidate in Svc.Objects)
		{
			if (candidate.GameObjectId == gameObjectId)
			{
				obj = candidate;
				return true;
			}
		}

		obj = default!;
		return false;
	}
}
