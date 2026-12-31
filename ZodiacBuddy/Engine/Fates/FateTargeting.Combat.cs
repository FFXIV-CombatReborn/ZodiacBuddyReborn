using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ZodiacBuddy.Engine.Fates;

internal static unsafe partial class FateTargeting
{
	internal static IBattleNpc? GetBestCombatTargetByName(ushort fateId, ulong stickyTargetId, string targetName)
	{
		if (stickyTargetId != 0)
		{
			foreach (var obj in Svc.Objects)
			{
				if (obj is IBattleNpc sticky
					&& sticky.GameObjectId == stickyTargetId
					&& IsFateEnemy(sticky, fateId)
					&& sticky.Name.TextValue.Equals(targetName, StringComparison.OrdinalIgnoreCase))
				{
					return sticky;
				}
			}
		}

		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		IBattleNpc? nearest = null;
		var nearestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| !IsFateEnemy(npc, fateId)
				|| !npc.Name.TextValue.Equals(targetName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			if (distance < nearestDistance)
			{
				nearestDistance = distance;
				nearest = npc;
			}
		}

		return nearest;
	}

	internal static IBattleNpc? GetNearestCombatTarget(ushort fateId, ulong stickyTargetId)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		IBattleNpc? nearest = null;
		var nearestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc || !IsFateEnemy(npc, fateId))
			{
				continue;
			}

			if (npc.GameObjectId == stickyTargetId)
			{
				return npc;
			}

			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			if (distance < nearestDistance)
			{
				nearestDistance = distance;
				nearest = npc;
			}
		}

		return nearest;
	}

	internal static IBattleNpc? GetBestCombatTarget(ushort fateId, ulong stickyTargetId, Vector3? leashCenter = null, float leashDistance = float.MaxValue, ulong additionalDefendedObjectId = 0)
	{
		var leashDistanceSquared = leashDistance * leashDistance;
		HashSet<ulong> defendedIds = new HashSet<ulong>();
		if (additionalDefendedObjectId != 0)
		{
			defendedIds.Add(additionalDefendedObjectId);
		}
		else
		{
			foreach (var obj in Svc.Objects)
			{
				if (obj is not IBattleNpc friendly
					|| friendly.IsDead
					|| friendly.MaxHp == 0
					|| GetFateId(friendly) != fateId
					|| IsAttackableEnemy(friendly))
				{
					continue;
				}

				defendedIds.Add(friendly.GameObjectId);
			}
		}

		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		IBattleNpc? highestHpThreat = null;
		IBattleNpc? highestHp = null;
		uint highestThreatMaxHp = 0;
		uint highestMaxHp = 0;
		var highestThreatDistance = float.MaxValue;
		var highestDistance = float.MaxValue;
		var highestThreatIsSticky = false;
		var highestIsSticky = false;

		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| !IsFateEnemy(npc, fateId)
				|| (leashCenter.HasValue && Vector3.DistanceSquared(leashCenter.Value, npc.Position) > leashDistanceSquared))
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			var isSticky = npc.GameObjectId == stickyTargetId;
			var maxHp = npc.MaxHp;
			if (defendedIds.Count > 0 && npc.TargetObjectId != 0 && defendedIds.Contains(npc.TargetObjectId))
			{
				if (highestHpThreat == null
					|| maxHp > highestThreatMaxHp
					|| (maxHp == highestThreatMaxHp && isSticky && !highestThreatIsSticky)
					|| (maxHp == highestThreatMaxHp && isSticky == highestThreatIsSticky && distance < highestThreatDistance))
				{
					highestHpThreat = npc;
					highestThreatMaxHp = maxHp;
					highestThreatDistance = distance;
					highestThreatIsSticky = isSticky;
				}
			}

			if (highestHp == null
				|| maxHp > highestMaxHp
				|| (maxHp == highestMaxHp && isSticky && !highestIsSticky)
				|| (maxHp == highestMaxHp && isSticky == highestIsSticky && distance < highestDistance))
			{
				highestHp = npc;
				highestMaxHp = maxHp;
				highestDistance = distance;
				highestIsSticky = isSticky;
			}
		}

		return leashCenter.HasValue ? highestHpThreat ?? highestHp : highestHp;
	}
}
