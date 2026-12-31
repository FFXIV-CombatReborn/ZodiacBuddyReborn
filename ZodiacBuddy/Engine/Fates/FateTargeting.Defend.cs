using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ZodiacBuddy.Engine.Fates;

internal readonly record struct FateDefendThreatSelection(
	IBattleNpc? Target,
	IGameObject? ProtectedObject,
	int ProtectedAttackerCount,
	int TotalObjectiveThreatCount);

internal static unsafe partial class FateTargeting
{
	internal static FateDefendThreatSelection GetBestDefendObjectiveThreat(ushort fateId, ulong stickyTargetId, ulong stickyProtectedObjectId, float objectiveSwitchHpMargin)
	{
		var player = Player.Object;
		if (player == null || fateId == 0)
		{
			return default;
		}

		Dictionary<ulong, IGameObject> protectedByIdentity = new Dictionary<ulong, IGameObject>();
		Dictionary<ulong, IGameObject> protectedByGameObjectId = new Dictionary<ulong, IGameObject>();
		foreach (var obj in Svc.Objects)
		{
			if (!IsDefendProtectedObject(obj, fateId))
			{
				continue;
			}

			if (obj.GameObjectId != 0)
			{
				protectedByIdentity[obj.GameObjectId] = obj;
				protectedByGameObjectId[obj.GameObjectId] = obj;
			}
			if (obj.EntityId != 0 && obj.EntityId != InvalidMotivationNpcEntityId)
			{
				protectedByIdentity[obj.EntityId] = obj;
			}
		}

		if (protectedByGameObjectId.Count == 0)
		{
			return default;
		}

		Dictionary<ulong, List<IBattleNpc>> attackersByProtectedObject = new Dictionary<ulong, List<IBattleNpc>>();
		var totalObjectiveThreatCount = 0;
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc enemy
				|| !IsFateEnemy(enemy, fateId)
				|| enemy.TargetObjectId == 0
				|| !protectedByIdentity.TryGetValue(enemy.TargetObjectId, out var protectedObject)
				|| protectedObject.GameObjectId == 0)
			{
				continue;
			}

			if (!attackersByProtectedObject.TryGetValue(protectedObject.GameObjectId, out var attackers))
			{
				attackers = [];
				attackersByProtectedObject[protectedObject.GameObjectId] = attackers;
			}
			attackers.Add(enemy);
			totalObjectiveThreatCount++;
		}

		if (attackersByProtectedObject.Count == 0)
		{
			return default;
		}

		IGameObject? bestProtectedObject = null;
		var bestProtectedAttackers = 0;
		var bestProtectedHealth = float.MaxValue;
		var bestProtectedDistance = float.MaxValue;
		foreach (var pair in attackersByProtectedObject)
		{
			if (!protectedByGameObjectId.TryGetValue(pair.Key, out var protectedObject))
			{
				continue;
			}

			var health = GetDefendProtectedHealthRatio(protectedObject);
			var distance = Vector3.DistanceSquared(player.Position, protectedObject.Position);
			var isSticky = protectedObject.GameObjectId == stickyProtectedObjectId;
			var bestIsSticky = bestProtectedObject?.GameObjectId == stickyProtectedObjectId;
			if (bestProtectedObject == null
				|| health < bestProtectedHealth
				|| (MathF.Abs(health - bestProtectedHealth) < 0.0001f && pair.Value.Count > bestProtectedAttackers)
				|| (MathF.Abs(health - bestProtectedHealth) < 0.0001f && pair.Value.Count == bestProtectedAttackers && isSticky && !bestIsSticky)
				|| (MathF.Abs(health - bestProtectedHealth) < 0.0001f && pair.Value.Count == bestProtectedAttackers && isSticky == bestIsSticky && distance < bestProtectedDistance))
			{
				bestProtectedObject = protectedObject;
				bestProtectedAttackers = pair.Value.Count;
				bestProtectedHealth = health;
				bestProtectedDistance = distance;
			}
		}

		if (bestProtectedObject == null)
		{
			return default;
		}

		if (stickyProtectedObjectId != 0
			&& bestProtectedObject.GameObjectId != stickyProtectedObjectId
			&& protectedByGameObjectId.TryGetValue(stickyProtectedObjectId, out var stickyProtectedObject)
			&& attackersByProtectedObject.TryGetValue(stickyProtectedObjectId, out var stickyProtectedAttackers))
		{
			var stickyHealth = GetDefendProtectedHealthRatio(stickyProtectedObject);
			var attackerAdvantage = bestProtectedAttackers - stickyProtectedAttackers.Count;
			if (stickyHealth <= bestProtectedHealth + MathF.Max(0f, objectiveSwitchHpMargin) && attackerAdvantage < 3)
			{
				bestProtectedObject = stickyProtectedObject;
				bestProtectedAttackers = stickyProtectedAttackers.Count;
			}
		}

		if (!attackersByProtectedObject.TryGetValue(bestProtectedObject.GameObjectId, out var selectedAttackers)
			|| selectedAttackers.Count == 0)
		{
			return default;
		}

		IBattleNpc? selectedTarget = null;
		var selectedTargetHp = uint.MaxValue;
		var selectedTargetDistance = float.MaxValue;
		foreach (var attacker in selectedAttackers)
		{
			if (attacker.GameObjectId == stickyTargetId)
			{
				selectedTarget = attacker;
				break;
			}

			var distance = Vector3.DistanceSquared(player.Position, attacker.Position);
			if (selectedTarget == null
				|| attacker.CurrentHp < selectedTargetHp
				|| (attacker.CurrentHp == selectedTargetHp && distance < selectedTargetDistance))
			{
				selectedTarget = attacker;
				selectedTargetHp = attacker.CurrentHp;
				selectedTargetDistance = distance;
			}
		}

		return new(selectedTarget, bestProtectedObject, bestProtectedAttackers, totalObjectiveThreatCount);
	}

	private static bool IsDefendProtectedObject(IGameObject obj, ushort fateId)
	{
		if (obj.Address == nint.Zero
			|| GetFateId(obj) != fateId
			|| obj.OwnerId != 0
			|| obj.ObjectKind != ObjectKind.BattleNpc && obj.ObjectKind != ObjectKind.EventObj)
		{
			return false;
		}

		if (obj is IBattleNpc battleNpc)
		{
			return !battleNpc.IsDead && battleNpc.CurrentHp != 0 && battleNpc.MaxHp > 0 && !IsAttackableEnemy(battleNpc);
		}

		return true;
	}

	private static float GetDefendProtectedHealthRatio(IGameObject obj)
		=> obj is IBattleNpc battleNpc && battleNpc.MaxHp > 0
			? Math.Clamp((float)battleNpc.CurrentHp / battleNpc.MaxHp, 0f, 1f)
			: 1f;
}
