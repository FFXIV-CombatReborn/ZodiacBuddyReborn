using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ZodiacBuddy.Engine.Fates;

internal static unsafe partial class FateTargeting
{
	private const float MaxStarterDistanceFromStaging = 160f;

	internal static IBattleNpc? GetFriendlyFateNpcByName(ushort fateId, string expectedName)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		IBattleNpc? best = null;
		var bestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| npc.IsDead
				|| npc.MaxHp == 0
				|| GetFateId(npc) != fateId
				|| IsAttackableEnemy(npc)
				|| !npc.Name.TextValue.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				best = npc;
			}
		}

		return best;
	}

	internal static IBattleNpc? GetMostTargetedFriendlyFateNpc(ushort fateId)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		Dictionary<ulong, int> attackersByTarget = new Dictionary<ulong, int>();
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc enemy
				|| !IsFateEnemy(enemy, fateId)
				|| enemy.TargetObjectId == 0)
			{
				continue;
			}

			attackersByTarget.TryGetValue(enemy.TargetObjectId, out var count);
			attackersByTarget[enemy.TargetObjectId] = count + 1;
		}

		IBattleNpc? best = null;
		var bestAttackers = 0;
		var bestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| !IsFriendlyFateNpc(npc, fateId)
				|| !attackersByTarget.TryGetValue(npc.GameObjectId, out var attackerCount)
				|| attackerCount == 0)
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			if (best == null
				|| attackerCount > bestAttackers
				|| (attackerCount == bestAttackers && distance < bestDistance))
			{
				best = npc;
				bestAttackers = attackerCount;
				bestDistance = distance;
			}
		}

		return best;
	}

	internal static IGameObject? GetMostTargetedFateObject(ushort fateId)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		Dictionary<ulong, int> attackersByTarget = new Dictionary<ulong, int>();
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc enemy
				|| !IsFateEnemy(enemy, fateId)
				|| enemy.TargetObjectId == 0)
			{
				continue;
			}

			attackersByTarget.TryGetValue(enemy.TargetObjectId, out var count);
			attackersByTarget[enemy.TargetObjectId] = count + 1;
		}

		IGameObject? best = null;
		var bestAttackers = 0;
		var bestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (GetFateId(obj) != fateId
				|| !attackersByTarget.TryGetValue(obj.GameObjectId, out var attackerCount)
				|| attackerCount == 0
				|| obj is IBattleNpc battleNpc && IsAttackableEnemy(battleNpc))
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, obj.Position);
			if (best == null
				|| attackerCount > bestAttackers
				|| (attackerCount == bestAttackers && distance < bestDistance))
			{
				best = obj;
				bestAttackers = attackerCount;
				bestDistance = distance;
			}
		}

		return best;
	}

	internal static IGameObject? GetNearestEventObject(ushort fateId)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		IGameObject? best = null;
		var bestDistance = float.MaxValue;
		foreach (var obj in Svc.Objects)
		{
			if (obj.ObjectKind != ObjectKind.EventObj
				|| !obj.IsTargetable
				|| GetFateId(obj) != fateId)
			{
				continue;
			}

			var distance = Vector3.DistanceSquared(player.Position, obj.Position);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				best = obj;
			}
		}

		return best;
	}

	internal static IGameObject? FindStartNpc(ushort fateId, Vector3 stagingPosition, string? fallbackName = null)
	{
		var manager = FateManager.Instance();
		var context = manager == null ? null : manager->GetFateById(fateId);
		var motivationNpc = context == null ? 0u : context->MotivationNpc;
		var motivationNpcUsable = motivationNpc != 0 && motivationNpc != InvalidMotivationNpcEntityId;

		IGameObject? named = null;
		IGameObject? namedWithIcon = null;
		IGameObject? exact = null;
		IGameObject? nearbyIcon = null;
		var namedDistance = float.MaxValue;
		var namedWithIconDistance = float.MaxValue;
		var exactDistance = float.MaxValue;
		var iconDistance = float.MaxValue;

		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		foreach (var obj in Svc.Objects)
		{
			if (!obj.IsTargetable)
			{
				continue;
			}

			if (obj is IBattleNpc battleNpc && IsAttackableEnemy(battleNpc))
			{
				continue;
			}

			var playerDistance = Vector3.DistanceSquared(player.Position, obj.Position);
			var stagingDistance = Vector3.DistanceSquared(stagingPosition, obj.Position);
			var withinStarterArea = stagingDistance <= MaxStarterDistanceFromStaging * MaxStarterDistanceFromStaging;

			if (withinStarterArea
				&& motivationNpcUsable
				&& obj.EntityId == motivationNpc
				&& playerDistance < exactDistance)
			{
				exactDistance = playerDistance;
				exact = obj;
			}

			if (withinStarterArea
				&& !string.IsNullOrWhiteSpace(fallbackName)
				&& obj.Name.TextValue.Equals(fallbackName, StringComparison.OrdinalIgnoreCase))
			{
				if (playerDistance < namedDistance)
				{
					namedDistance = playerDistance;
					named = obj;
				}

				if (GetNameplateIconId(obj) != 0 && playerDistance < namedWithIconDistance)
				{
					namedWithIconDistance = playerDistance;
					namedWithIcon = obj;
				}
			}

			if (GetNameplateIconId(obj) == 0)
			{
				continue;
			}

			if (stagingDistance > 20f * 20f)
			{
				continue;
			}

			if (playerDistance < iconDistance)
			{
				iconDistance = playerDistance;
				nearbyIcon = obj;
			}
		}

		return string.IsNullOrWhiteSpace(fallbackName)
			? exact ?? nearbyIcon
			: namedWithIcon ?? named ?? exact;
	}

	internal static void LogStartNpcCandidates(ushort fateId, Vector3 stagingPosition, string fallbackName)
	{
		var manager = FateManager.Instance();
		var context = manager == null ? null : manager->GetFateById(fateId);
		var motivationNpc = context == null ? 0u : context->MotivationNpc;
		var motivationNpcUsable = motivationNpc != 0 && motivationNpc != InvalidMotivationNpcEntityId;
		Service.PluginLog.Verbose($"[ZodiacBuddy/FATE] Starter diagnostic FateId={fateId} motivationNpc={motivationNpc} motivationUsable={motivationNpcUsable} fallback='{fallbackName}' staging={stagingPosition}.");

		foreach (var obj in Svc.Objects)
		{
			var name = obj.Name.TextValue;
			var nameMatch = name.Equals(fallbackName, StringComparison.OrdinalIgnoreCase);
			var motivationMatch = motivationNpcUsable && obj.EntityId == motivationNpc;
			var stagingDistance = Vector3.DistanceSquared(stagingPosition, obj.Position);
			if (!nameMatch && !motivationMatch && stagingDistance > 30f * 30f)
			{
				continue;
			}

			Service.PluginLog.Verbose(
				$"[ZodiacBuddy/FATE] Starter candidate FateId={fateId} name='{name}' kind={obj.ObjectKind} targetable={obj.IsTargetable} " +
				$"entityId={obj.EntityId} gameObjectId={obj.GameObjectId} icon={GetNameplateIconId(obj)} objectFateId={GetFateId(obj)} " +
				$"position={obj.Position} stagingDistance={MathF.Sqrt(stagingDistance):F1} withinStarterArea={stagingDistance <= MaxStarterDistanceFromStaging * MaxStarterDistanceFromStaging} " +
				$"nameMatch={nameMatch} motivationMatch={motivationMatch}.");
		}
	}
}
