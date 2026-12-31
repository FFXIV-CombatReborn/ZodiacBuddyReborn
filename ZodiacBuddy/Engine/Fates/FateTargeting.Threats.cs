using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ZodiacBuddy.Engine.Fates;

internal static unsafe partial class FateTargeting
{
	private const float DirectThreatFateLeashPadding = 12f;
	private static readonly HashSet<ulong> ProtectedActorIds = [];
	private static readonly HashSet<ulong> PlayerActorIds = [];

	internal static IBattleNpc? GetBestResidualAggroTarget(
		ushort endedFateId,
		HashSet<ulong> knownFateEnemyIds,
		ulong stickyTargetId,
		Vector3 cleanupOrigin,
		float maxPursuitDistance,
		float acquireDistance,
		out bool allowPursuit,
		out int ignoredFormerFateEnemies)
	{
		allowPursuit = false;
		ignoredFormerFateEnemies = 0;
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		var protectedActorIds = BuildProtectedActorIds(out _);
		var maxPursuitDistanceSquared = maxPursuitDistance * maxPursuitDistance;
		var acquireDistanceSquared = acquireDistance * acquireDistance;
		IBattleNpc? nearestOrdinary = null;
		IBattleNpc? nearestFormerFate = null;
		var nearestOrdinaryDistance = float.MaxValue;
		var nearestFormerFateDistance = float.MaxValue;

		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc || !IsAttackableEnemy(npc))
			{
				continue;
			}

			var currentFateId = GetFateId(npc);
			var formerFateEnemy = knownFateEnemyIds.Contains(npc.GameObjectId)
				|| (endedFateId != 0 && currentFateId == endedFateId);
			var targetingProtectedActor = npc.TargetObjectId != 0 && protectedActorIds.Contains(npc.TargetObjectId);
			if (!targetingProtectedActor)
			{
				if (formerFateEnemy)
				{
					ignoredFormerFateEnemies++;
				}

				continue;
			}

			var distanceFromPlayer = Vector3.DistanceSquared(player.Position, npc.Position);
			var distanceFromOrigin = Vector3.DistanceSquared(cleanupOrigin, npc.Position);
			if (distanceFromOrigin > maxPursuitDistanceSquared)
			{
				if (formerFateEnemy)
				{
					ignoredFormerFateEnemies++;
				}

				continue;
			}

			if (npc.GameObjectId == stickyTargetId)
			{
				allowPursuit = true;
				return npc;
			}

			if (distanceFromPlayer > acquireDistanceSquared)
			{
				if (formerFateEnemy)
				{
					ignoredFormerFateEnemies++;
				}

				continue;
			}

			if (formerFateEnemy)
			{
				if (distanceFromPlayer < nearestFormerFateDistance)
				{
					nearestFormerFateDistance = distanceFromPlayer;
					nearestFormerFate = npc;
				}
				continue;
			}

			if (distanceFromPlayer < nearestOrdinaryDistance)
			{
				nearestOrdinaryDistance = distanceFromPlayer;
				nearestOrdinary = npc;
			}
		}

		if (nearestOrdinary != null)
		{
			allowPursuit = true;
			return nearestOrdinary;
		}

		if (nearestFormerFate != null)
		{
			allowPursuit = true;
			return nearestFormerFate;
		}

		return null;
	}

	internal static HashSet<ulong> GetCurrentFateThreatIds(ushort activeFateId)
	{
		HashSet<ulong> result = new HashSet<ulong>();
		if (activeFateId == 0)
		{
			return result;
		}

		var protectedActorIds = BuildProtectedActorIds(out _);
		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc
				&& GetFateId(npc) == activeFateId
				&& npc.TargetObjectId != 0
				&& protectedActorIds.Contains(npc.TargetObjectId)
				&& IsAttackableEnemy(npc))
			{
				result.Add(npc.GameObjectId);
			}
		}

		return result;
	}

	internal static IBattleNpc? GetBestAggroTarget(ulong stickyTargetId)
		=> GetBestDirectThreatTarget(stickyTargetId, out _, out _, out _);

	internal static IBattleNpc? GetBestAggroTarget(ushort activeFateId, ulong stickyTargetId, Vector3 fateCenter, float fateRadius)
		=> GetBestDirectThreatTarget(activeFateId, stickyTargetId, fateCenter, fateRadius, out _, out _, out _);

	internal static IBattleNpc? GetBestDirectThreatTarget(ulong stickyTargetId, out int directThreatCount, out int buddyThreatCount, out bool stickyTargetValid)
		=> GetBestDirectThreatTargetCore(0, stickyTargetId, null, 0f, false, false, out directThreatCount, out buddyThreatCount, out _, out stickyTargetValid);

	internal static IBattleNpc? GetBestDirectThreatTarget(
		ushort activeFateId,
		ulong stickyTargetId,
		Vector3 fateCenter,
		float fateRadius,
		out int directThreatCount,
		out int buddyThreatCount,
		out bool stickyTargetValid)
		=> GetBestDirectThreatTarget(activeFateId, stickyTargetId, fateCenter, fateRadius, false, out directThreatCount, out buddyThreatCount, out _, out stickyTargetValid);

	internal static IBattleNpc? GetBestDirectThreatTarget(
		ushort activeFateId,
		ulong stickyTargetId,
		Vector3 fateCenter,
		float fateRadius,
		bool excludeActiveFateThreats,
		out int directThreatCount,
		out int buddyThreatCount,
		out int ignoredActiveFateThreatCount,
		out bool stickyTargetValid)
		=> GetBestDirectThreatTargetCore(activeFateId, stickyTargetId, fateCenter, fateRadius, true, excludeActiveFateThreats, out directThreatCount, out buddyThreatCount, out ignoredActiveFateThreatCount, out stickyTargetValid);

	private static IBattleNpc? GetBestDirectThreatTargetCore(
		ushort activeFateId,
		ulong stickyTargetId,
		Vector3? fateCenter,
		float fateRadius,
		bool stickyWins,
		bool excludeActiveFateThreats,
		out int directThreatCount,
		out int buddyThreatCount,
		out int ignoredActiveFateThreatCount,
		out bool stickyTargetValid)
	{
		directThreatCount = 0;
		buddyThreatCount = 0;
		ignoredActiveFateThreatCount = 0;
		stickyTargetValid = false;
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		var protectedActorIds = BuildProtectedActorIds(out var playerIds);

		IBattleNpc? sticky = null;
		IBattleNpc? lowestHp = null;
		var lowestCurrentHp = uint.MaxValue;
		var lowestHpDistance = float.MaxValue;
		var lowestIsSticky = false;

		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| npc.TargetObjectId == 0
				|| !protectedActorIds.Contains(npc.TargetObjectId)
				|| !IsDirectThreatInScope(npc, activeFateId, fateCenter, fateRadius)
				|| !IsAttackableEnemy(npc))
			{
				continue;
			}

			if (excludeActiveFateThreats && activeFateId != 0 && GetFateId(npc) == activeFateId)
			{
				ignoredActiveFateThreatCount++;
				continue;
			}

			directThreatCount++;
			if (!playerIds.Contains(npc.TargetObjectId))
			{
				buddyThreatCount++;
			}

			var isSticky = npc.GameObjectId == stickyTargetId;
			if (isSticky)
			{
				stickyTargetValid = true;
				if (stickyWins)
				{
					sticky = npc;
					continue;
				}
			}

			var currentHp = npc.CurrentHp;
			var distance = Vector3.DistanceSquared(player.Position, npc.Position);
			if (lowestHp == null
				|| currentHp < lowestCurrentHp
				|| (currentHp == lowestCurrentHp && isSticky && !lowestIsSticky)
				|| (currentHp == lowestCurrentHp && isSticky == lowestIsSticky && distance < lowestHpDistance))
			{
				lowestHp = npc;
				lowestCurrentHp = currentHp;
				lowestHpDistance = distance;
				lowestIsSticky = isSticky;
			}
		}

		return sticky ?? lowestHp;
	}

	private static bool IsDirectThreatInScope(IBattleNpc npc, ushort activeFateId, Vector3? fateCenter, float fateRadius)
	{
		if (activeFateId == 0 || !fateCenter.HasValue)
		{
			return true;
		}

		if (GetFateId(npc) == activeFateId)
		{
			return true;
		}

		var leash = MathF.Max(0f, fateRadius) + DirectThreatFateLeashPadding;
		var dx = npc.Position.X - fateCenter.Value.X;
		var dz = npc.Position.Z - fateCenter.Value.Z;
		return dx * dx + dz * dz <= leash * leash;
	}

	private static HashSet<ulong> BuildProtectedActorIds(out HashSet<ulong> playerIds)
	{
		playerIds = PlayerActorIds;
		var protectedActorIds = ProtectedActorIds;
		playerIds.Clear();
		protectedActorIds.Clear();
		var player = Player.Object;
		if (player == null)
		{
			return protectedActorIds;
		}

		var playerEntityId = player.EntityId;
		AddActorIdentity(playerIds, player.GameObjectId, playerEntityId);
		AddActorIdentity(protectedActorIds, player.GameObjectId, playerEntityId);

		var companion = Service.BuddyList.CompanionBuddy;
		if (companion != null)
		{
			AddActorIdentity(protectedActorIds, companion.GameObject?.GameObjectId ?? 0, companion.EntityId);
		}

		var pet = Service.BuddyList.PetBuddy;
		if (pet != null)
		{
			AddActorIdentity(protectedActorIds, pet.GameObject?.GameObjectId ?? 0, pet.EntityId);
		}

		foreach (var obj in Svc.Objects)
		{
			if (obj.OwnerId == playerEntityId && obj.GameObjectId != 0)
			{
				AddActorIdentity(protectedActorIds, obj.GameObjectId, obj.EntityId);
			}
		}

		return protectedActorIds;
	}

	private static void AddActorIdentity(HashSet<ulong> actorIds, ulong gameObjectId, uint entityId)
	{
		if (gameObjectId != 0)
		{
			actorIds.Add(gameObjectId);
		}

		if (entityId != 0 && entityId != InvalidMotivationNpcEntityId)
		{
			actorIds.Add(entityId);
		}
	}

	internal static IBattleNpc? GetBestIncidentalAggroTarget(ushort activeFateId, ulong stickyTargetId, Vector3 leashCenter, float leashDistance)
	{
		var player = Player.Object;
		if (player == null)
		{
			return null;
		}

		var protectedActorIds = BuildProtectedActorIds(out _);
		var leashDistanceSquared = leashDistance * leashDistance;
		IBattleNpc? nearest = null;
		var nearestDistance = float.MaxValue;

		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc
				|| npc.TargetObjectId == 0
				|| !protectedActorIds.Contains(npc.TargetObjectId)
				|| GetFateId(npc) == activeFateId
				|| Vector3.DistanceSquared(leashCenter, npc.Position) > leashDistanceSquared
				|| !IsAttackableEnemy(npc))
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
}
