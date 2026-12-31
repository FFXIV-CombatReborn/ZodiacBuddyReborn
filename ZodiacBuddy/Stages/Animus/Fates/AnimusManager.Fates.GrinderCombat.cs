using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Engine.Fates;
using ZodiacBuddy.Stages.Animus.Data;
using ZodiacBuddy.Stages.Animus.Travel;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private const float GrinderBossMaxHpRatio = 2.5f;
	private const double GrinderRotationTargetReacquireGraceMs = 750d;
	private const double GrinderRotationStartupSettleMs = 600d;
	private const double GrinderMacroTargetCommitMs = 500d;
	private const float GrinderForlornPriorityRadius = 25f;
	private const uint ForlornNameId = 6737;
	private const uint ForlornMaidenNameId = 6738;

	private bool EnsureExperimentalGrinderRotationStartupSettled(
		IFate fate,
		IReadOnlyList<IBattleNpc> enemies,
		ExperimentalGrinderCombatPolicy combatPolicy,
		RotationTargeting targeting,
		DateTime now)
	{
		if (_experimentalGrinderRotationStartupHandoffCompleted)
		{
			return true;
		}

		if (GetCurrentFateId() != fate.FateId)
		{
			_experimentalGrinderRotationStartupConfirmedSince = DateTime.MinValue;
			_fateContext.AutomationStatus =
				$"Experimental grinder: waiting for FateId={fate.FateId} to remain registered before the rotation plugin is started.";
			return false;
		}

		if (_experimentalGrinderRotationStartupConfirmedSince == DateTime.MinValue)
		{
			_experimentalGrinderRotationStartupConfirmedSince = now;
		}

		var elapsedMs = (now - _experimentalGrinderRotationStartupConfirmedSince).TotalMilliseconds;
		if (elapsedMs < GrinderRotationStartupSettleMs)
		{
			_fateContext.AutomationStatus =
				$"Experimental grinder: FATE entry confirmed; waiting {GrinderRotationStartupSettleMs - elapsedMs:F0}ms before starting the rotation plugin to avoid an entry-frame outside-FATE target.";
			return false;
		}

		var handoffTarget = GetCurrentExperimentalGrinderTarget(fate.FateId)
			?? SelectExperimentalGrinderSeedTarget(enemies, combatPolicy);
		IBattleNpc? existingTarget = Svc.Targets.Target as IBattleNpc;
		if (handoffTarget != null
			&& (existingTarget == null || !FateTargeting.IsFateEnemy(existingTarget, fate.FateId)))
		{
			Svc.Targets.Target = handoffTarget;
			Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-COMBAT] Seeded startup target '{handoffTarget.Name.TextValue}' ({handoffTarget.GameObjectId}), targeting={targeting}.");
		}

		_experimentalGrinderRotationStartupHandoffCompleted = true;
		return true;
	}

	private bool TryDriveExperimentalGrinderCombat(IFate fate)
	{
		if (!IsExperimentalGrinderCombatEligibleFate(fate))
		{
			if (_fateRotation.IsAutoOwned)
			{
				var reason = _fateContext.Request.Purpose != FateExecutionPurpose.GeneralGrinder
					|| !Service.Configuration.FateGrinder.ExperimentalCombat
						? "experimental General Grinder combat is not active for this execution path"
						: "this FATE has known special/profile combat handling and remains on the proven executor";
				ReleaseExperimentalGrinderCombatSession(reason);
			}
			return false;
		}

		var enemies = GetLoadedGrinderFateEnemies(fate.FateId);
		if (enemies.Count == 0)
		{
			return DriveExperimentalGrinderNoObjectiveTargets(fate);
		}

		var combatPolicy = ClassifyExperimentalGrinderCombat(enemies);
		var targeting = combatPolicy == ExperimentalGrinderCombatPolicy.Boss
			? RotationTargeting.HighestMaxHp
			: RotationTargeting.Nearest;

		var now = DateTime.Now;
		if (!EnsureExperimentalGrinderRotationStartupSettled(fate, enemies, combatPolicy, targeting, now))
		{
			return true;
		}

		if (!EnsureExperimentalGrinderRotation(targeting))
		{
			ReleaseExperimentalGrinderCombatSession("automatic targeting could not be started");
			LogExperimentalGrinderFallbackOnce(
				"rotation-auto-mode",
				$"FateId={fate.FateId} could not start automatic targeting.");
			return false;
		}

		foreach (var enemy in enemies)
		{
			_fateContext.KnownCombatEnemyIds.Add(enemy.GameObjectId);
		}

		now = DateTime.Now;
		var target = GetCurrentExperimentalGrinderTarget(fate.FateId);
		if (target == null)
		{
			if (Svc.Targets.Target is IBattleNpc invalidTarget
				&& FateTargeting.IsAttackableEnemy(invalidTarget)
				&& !FateTargeting.IsFateEnemy(invalidTarget, fate.FateId))
			{
				target = SelectExperimentalGrinderSeedTarget(enemies, combatPolicy);
				if (target != null)
				{
					Svc.Targets.Target = target;
					_experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
					ClearExperimentalGrinderMacroTargetCandidate();
					Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-COMBAT] Replaced outside-FATE target '{invalidTarget.Name.TextValue}' with '{target.Name.TextValue}' ({target.GameObjectId}).");
				}
			}
			else
			{
				if (_experimentalGrinderRotationTargetMissingSince == DateTime.MinValue)
				{
					_experimentalGrinderRotationTargetMissingSince = now;
					_fateContext.CombatTargetId = 0;
					_fateCombatEngagement.Reset();
					_experimentalGrinderMacroAnchorId = 0;
					ClearExperimentalGrinderMacroTargetCandidate();
					if (_fateContext.NavigationActive && _fateContext.NavigationIntent == FateNavigationIntent.CombatTarget)
					{
						StopFateOwnedNavigation();
					}
				}

				var missingMs = (now - _experimentalGrinderRotationTargetMissingSince).TotalMilliseconds;
				if (missingMs < GrinderRotationTargetReacquireGraceMs)
				{
					_fateContext.AutomationStatus =
						$"Experimental grinder: waiting {GrinderRotationTargetReacquireGraceMs - missingMs:F0}ms for the rotation plugin to choose the next current-FATE target; ZBR targeting is idle.";
					return true;
				}

				target = SelectExperimentalGrinderSeedTarget(enemies, combatPolicy);
				if (target != null)
				{
					Svc.Targets.Target = target;
					_experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
					Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-COMBAT] Seeded fallback target '{target.Name.TextValue}' ({target.GameObjectId}) after {missingMs:F0}ms.");
				}
			}
		}
		else if (_experimentalGrinderRotationTargetMissingSince != DateTime.MinValue)
		{
			_experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
		}

		if (target == null)
		{
			return DriveExperimentalGrinderNoObjectiveTargets(fate);
		}

		var player = Player.Object!;
		var actualThreatIds = FateTargeting.GetCurrentFateThreatIds(fate.FateId);
		RefreshExperimentalGrinderPackAnchor(fate, combatPolicy, player, actualThreatIds);

		if (_experimentalGrinderPullCandidateId == 0
			&& Service.Configuration.FateGrinder.MultiPullEnabled
			&& combatPolicy == ExperimentalGrinderCombatPolicy.GenericPack
			&& actualThreatIds.Count > 0
			&& !actualThreatIds.Contains(target.GameObjectId)
			&& !IsForlorn(target))
		{
			if (TryStartExperimentalGrinderMultiPull(fate, enemies, target, combatPolicy, player, false, out var retentionPullStatus))
			{
				_fateContext.AutomationStatus = retentionPullStatus;
				return true;
			}

			if (_experimentalGrinderPullCandidateId != 0)
			{
				StopFateOwnedNavigation();
				_experimentalGrinderMacroAnchorId = 0;
				ClearExperimentalGrinderMacroTargetCandidate();
				_fateContext.AutomationStatus =
					$"Experimental grinder: committed multi-pull candidate is being held ({_experimentalGrinderPullHoldReason}); the rotation plugin stays active but ordinary BossMod/navmesh target-follow movement is deferred.";
				return true;
			}

			var rejectedTarget = target;
			var retentionReason = BuildExperimentalGrinderRotationRetentionReason(
				rejectedTarget,
				enemies,
				actualThreatIds,
				Service.Configuration.FateGrinder.EffectiveMultiPullRadius);
			var retainedTarget = RestoreExperimentalGrinderRetainedPackTarget(
				fate.FateId,
				actualThreatIds,
				rejectedTarget.GameObjectId,
				retentionReason);

			StopFateOwnedNavigation();
			_experimentalGrinderMacroAnchorId = 0;
			ClearExperimentalGrinderMacroTargetCandidate();

			if (retainedTarget != null)
			{
				target = retainedTarget;
				Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Kept retained pressure instead of chasing '{rejectedTarget.Name.TextValue}': {retentionReason}.");
			}
			else
			{
				_fateContext.AutomationStatus =
					$"Experimental grinder: refusing to chase unengaged {rejectedTarget.Name.TextValue} because a retained pack is active; waiting for retained pressure to resolve.";
				return true;
			}
		}

		_fateContext.NoCombatTargetSince = DateTime.MinValue;
		_fateContext.CombatTargetId = target.GameObjectId;
		_fateContext.KnownCombatEnemyIds.Add(target.GameObjectId);
		_fateCombatEngagement.Reset();

		var horizontalDistance = MathF.Sqrt(NavigationGeometry.HorizontalDistanceSquared(player.Position, target.Position));
		var macroHandoffDistance = GetFateCombatMacroHandoffDistance(target);
		if (_experimentalGrinderPullCandidateId != 0)
		{
			if (TryStartExperimentalGrinderMultiPull(fate, enemies, target, combatPolicy, player, true, out var committedPullStatus))
			{
				_fateContext.AutomationStatus = committedPullStatus;
				return true;
			}

			if (_experimentalGrinderPullCandidateId != 0)
			{
				StopFateOwnedNavigation();
				_experimentalGrinderMacroAnchorId = 0;
				ClearExperimentalGrinderMacroTargetCandidate();
				_fateContext.AutomationStatus =
					$"Experimental grinder: committed multi-pull candidate is being held ({_experimentalGrinderPullHoldReason}); the rotation plugin stays active but ordinary BossMod/navmesh target-follow movement is deferred.";
				return true;
			}
		}

		var macroNavigationActive = _fateContext.NavigationActive
			&& _fateContext.NavigationIntent == FateNavigationIntent.CombatTarget;
		if (macroNavigationActive
			&& _experimentalGrinderMacroAnchorId != 0
			&& _experimentalGrinderMacroAnchorId != target.GameObjectId)
		{
			if (IsLoadedExperimentalGrinderFateEnemy(_experimentalGrinderMacroAnchorId, fate.FateId))
			{
				if (!IsExperimentalGrinderMacroTargetStable(target.GameObjectId, now, out var remainingMs))
				{
					_fateContext.AutomationStatus =
						$"Experimental grinder: the rotation plugin retargeted to {target.Name.TextValue}; holding the existing navmesh anchor for {remainingMs:F0}ms before any macro repath.";
					return true;
				}

				_experimentalGrinderMacroAnchorId = 0;
			}
			else
			{
				StopFateOwnedNavigation();
				_experimentalGrinderMacroAnchorId = 0;
				ClearExperimentalGrinderMacroTargetCandidate();
			}
		}

		if (horizontalDistance > macroHandoffDistance)
		{
			if (!(macroNavigationActive && _experimentalGrinderMacroAnchorId == target.GameObjectId)
				&& !IsExperimentalGrinderMacroTargetStable(target.GameObjectId, now, out var remainingMs))
			{
				var waitTelemetryAvailable = BossModControl.TryGetNavigationState(out _);
				if (waitTelemetryAvailable)
				{
					_ = _fateTacticalMovement.Acquire(player.ClassJob.RowId, false);
				}

				_fateContext.AutomationStatus =
					$"Experimental grinder: the rotation plugin chose {target.Name.TextValue} at {horizontalDistance:F1}y; waiting {remainingMs:F0}ms before committing a navmesh approach.";
				return true;
			}

			ClearExperimentalGrinderMacroTargetCandidate();
			ReleaseFateTacticalMovement();
			EnsureFateNavigation(target.Position, false, $"experimental grinder combat target {target.GameObjectId}", FateNavigationIntent.CombatTarget);
			_experimentalGrinderMacroAnchorId = target.GameObjectId;
			_fateContext.AutomationStatus = $"Experimental grinder: navmesh is closing on {target.Name.TextValue} ({horizontalDistance:F1}y) while the rotation plugin stays active and may attack/retarget during the approach.";
			return true;
		}

		StopFateOwnedNavigation();
		_experimentalGrinderMacroAnchorId = 0;

		if (TryStartExperimentalGrinderMultiPull(fate, enemies, target, combatPolicy, player, true, out var multiPullStatus))
		{
			_fateContext.AutomationStatus = multiPullStatus;
			return true;
		}

		var bossModTelemetryAvailable = BossModControl.TryGetNavigationState(out _);
		if (bossModTelemetryAvailable && _fateTacticalMovement.Acquire(player.ClassJob.RowId, false))
		{
			ClearExperimentalGrinderMacroTargetCandidate();
			_fateTerrainRecovery.Tick(_fateTacticalMovement, target.GameObjectId, player.Position);
			if (_fateTerrainRecovery.IsRecovering)
			{
				_fateContext.AutomationStatus = $"Experimental grinder: {_fateTerrainRecovery.Status} The rotation plugin remains active during the scoped recovery.";
				return true;
			}

			var moving = BossModControl.TryGetNavigationState(out var navigationState) && navigationState.MovementActive;
			_fateContext.AutomationStatus = $"Experimental grinder: automatic targeting ({targeting}) is always-on while BossMod follows the live hard target {target.Name.TextValue} ({horizontalDistance:F1}y, BossMod moving={moving}).";
			return true;
		}

		ReleaseFateTacticalMovement();
		var distance = Vector3.Distance(player.Position, target.Position);
		if (distance > FateCombatEngageDistance)
		{
			if (!IsExperimentalGrinderMacroTargetStable(target.GameObjectId, now, out var remainingMs))
			{
				_fateContext.AutomationStatus =
					$"Experimental grinder: BossMod is unavailable; waiting {remainingMs:F0}ms for a stable target before navmesh fallback.";
				return true;
			}

			ClearExperimentalGrinderMacroTargetCandidate();
			EnsureFateNavigation(target.Position, false, $"experimental grinder navmesh fallback target {target.GameObjectId}", FateNavigationIntent.CombatTarget);
			_experimentalGrinderMacroAnchorId = target.GameObjectId;
			_fateContext.AutomationStatus = $"Experimental grinder: BossMod tactical movement is unavailable; navmesh is approaching {target.Name.TextValue} while the rotation plugin remains active ({distance:F1}y).";
		}
		else
		{
			ClearExperimentalGrinderMacroTargetCandidate();
			StopFateOwnedNavigation();
			_experimentalGrinderMacroAnchorId = 0;
			_fateContext.AutomationStatus = $"Experimental grinder: BossMod tactical movement is unavailable; fighting {target.Name.TextValue} with the rotation plugin always on and no forced movement.";
		}

		return true;
	}

	private static bool HasNearbyForlorn(IReadOnlyList<IBattleNpc> enemies, Vector3 playerPosition)
	{
		var radiusSquared = GrinderForlornPriorityRadius * GrinderForlornPriorityRadius;
		foreach (var enemy in enemies)
		{
			if (IsForlorn(enemy)
				&& NavigationGeometry.HorizontalDistanceSquared(playerPosition, enemy.Position) <= radiusSquared)
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsForlorn(IBattleNpc enemy)
		=> enemy.NameId is ForlornNameId or ForlornMaidenNameId;

	private bool IsExperimentalGrinderMacroTargetStable(ulong targetId, DateTime now, out double remainingMs)
	{
		if (_experimentalGrinderPendingMacroTargetId != targetId)
		{
			_experimentalGrinderPendingMacroTargetId = targetId;
			_experimentalGrinderPendingMacroTargetSince = now;
			remainingMs = GrinderMacroTargetCommitMs;
			return false;
		}

		var elapsedMs = (now - _experimentalGrinderPendingMacroTargetSince).TotalMilliseconds;
		remainingMs = Math.Max(0d, GrinderMacroTargetCommitMs - elapsedMs);
		return elapsedMs >= GrinderMacroTargetCommitMs;
	}

	private void ClearExperimentalGrinderMacroTargetCandidate()
	{
		_experimentalGrinderPendingMacroTargetId = 0;
		_experimentalGrinderPendingMacroTargetSince = DateTime.MinValue;
	}

	private static bool IsLoadedExperimentalGrinderFateEnemy(ulong gameObjectId, ushort fateId)
		=> FindLoadedExperimentalGrinderFateEnemy(gameObjectId, fateId) != null;

	private static IBattleNpc? FindLoadedExperimentalGrinderFateEnemy(ulong gameObjectId, ushort fateId)
	{
		if (gameObjectId == 0 || fateId == 0)
		{
			return null;
		}

		foreach (var obj in Svc.Objects)
		{
			if (obj.GameObjectId == gameObjectId
				&& obj is IBattleNpc npc
				&& FateTargeting.IsFateEnemy(npc, fateId))
			{
				return npc;
			}
		}

		return null;
	}

	private bool IsExperimentalGrinderCombatEligibleFate(IFate fate)
		=> _fateContext.Request.Purpose == FateExecutionPurpose.GeneralGrinder
			&& Service.Configuration.FateGrinder.ExperimentalCombat
			&& !IsDefendFate(fate.FateId)
			&& !IsEscortFate(fate.FateId)
			&& !IsCollectFate(fate.FateId)
			&& !FateMetadata.PrefersEventObjects(fate.FateId)
			&& FateMetadata.GetPrimaryCombatTargetName(fate.FateId) == null
			&& FateMetadata.GetSecondaryCombatTargetName(fate.FateId) == null
			&& FateMetadata.GetFallbackSpawnerName(fate.FateId) == null;

	private bool DriveExperimentalGrinderNoObjectiveTargets(IFate fate)
	{
		if (_fateRotation.IsAutoOwned)
		{
			ReleaseExperimentalGrinderCombatSession("no current-FATE objective enemy is loaded");
		}

		var fallbackThreat = _fateCombatTargets.SelectFallbackDirectThreat(fate.FateId, fate.Position, fate.Radius);
		if (fallbackThreat != null)
		{
			DriveFateEnemy(fate, fallbackThreat);
			return true;
		}

		_fateContext.CombatTargetId = 0;
		_fateCombatEngagement.Reset();
		ReleaseFateTacticalMovement();

		if (_fateContext.NoCombatTargetSince == DateTime.MinValue)
		{
			_fateContext.NoCombatTargetSince = DateTime.Now;
			StopFateOwnedNavigation();
			_fateContext.AutomationStatus = $"Experimental grinder is waiting briefly for the next objective wave in {FateMetadata.GetName(fate.FateId)}; automatic targeting is paused while no current-FATE enemy is loaded.";
			return true;
		}

		if ((DateTime.Now - _fateContext.NoCombatTargetSince).TotalMilliseconds < FateCombatReacquireDelayMs)
		{
			StopFateOwnedNavigation();
			_fateContext.AutomationStatus = $"Experimental grinder is waiting briefly for the next objective wave in {FateMetadata.GetName(fate.FateId)}; the rotation plugin remains paused until a current-FATE enemy is visible.";
			return true;
		}

		var centerDestination = ResolveReachableFateDestination(fate.Position, Math.Min(12f, Math.Max(6f, fate.Radius * 0.25f)), fate.Position.Y) ?? fate.Position;
		var centerDistanceSquared = NavigationGeometry.HorizontalDistanceSquared(Player.Object!.Position, centerDestination);
		if (centerDistanceSquared > FateCombatReacquireCenterTolerance * FateCombatReacquireCenterTolerance)
		{
			EnsureFateNavigation(centerDestination, false, $"experimental grinder FATE center reacquire {fate.FateId}", FateNavigationIntent.ReacquireCenter);
			_fateContext.AutomationStatus = $"No current-FATE enemies are visible in {FateMetadata.GetName(fate.FateId)}; moving toward the encounter center with the rotation plugin paused to avoid unrelated overworld targets.";
			return true;
		}

		StopFateOwnedNavigation();
		_fateContext.AutomationStatus = $"Near the center of {FateMetadata.GetName(fate.FateId)}; waiting for the next objective enemy with the rotation plugin paused.";
		return true;
	}

	private static List<IBattleNpc> GetLoadedGrinderFateEnemies(ushort fateId)
	{
		List<IBattleNpc> enemies = new List<IBattleNpc>();
		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc && FateTargeting.IsFateEnemy(npc, fateId))
			{
				enemies.Add(npc);
			}
		}
		return enemies;
	}

	private static IBattleNpc? GetCurrentExperimentalGrinderTarget(ushort fateId)
		=> Svc.Targets.Target is IBattleNpc current && FateTargeting.IsFateEnemy(current, fateId)
			? current
			: null;

	private static IBattleNpc? SelectExperimentalGrinderSeedTarget(IReadOnlyList<IBattleNpc> enemies, ExperimentalGrinderCombatPolicy policy)
	{
		var player = Player.Object;
		if (player == null || enemies.Count == 0)
		{
			return null;
		}

		IBattleNpc? best = null;
		var bestDistance = float.MaxValue;
		uint bestMaxHp = 0;
		foreach (var enemy in enemies)
		{
			var distance = Vector3.DistanceSquared(player.Position, enemy.Position);
			if (policy == ExperimentalGrinderCombatPolicy.Boss)
			{
				if (best == null || enemy.MaxHp > bestMaxHp || (enemy.MaxHp == bestMaxHp && distance < bestDistance))
				{
					best = enemy;
					bestMaxHp = enemy.MaxHp;
					bestDistance = distance;
				}
			}
			else if (best == null || distance < bestDistance)
			{
				best = enemy;
				bestDistance = distance;
			}
		}

		return best;
	}

	private static ExperimentalGrinderCombatPolicy ClassifyExperimentalGrinderCombat(IReadOnlyList<IBattleNpc> enemies)
	{
		if (enemies.Count <= 1)
		{
			return ExperimentalGrinderCombatPolicy.Boss;
		}

		uint highest = 0;
		uint second = 0;
		foreach (var enemy in enemies)
		{
			var hp = enemy.MaxHp;
			if (hp > highest)
			{
				second = highest;
				highest = hp;
			}
			else if (hp > second)
			{
				second = hp;
			}
		}

		if (second == 0 || highest >= second * GrinderBossMaxHpRatio)
		{
			return ExperimentalGrinderCombatPolicy.Boss;
		}

		return ExperimentalGrinderCombatPolicy.GenericPack;
	}

	private enum ExperimentalGrinderCombatPolicy
	{
		GenericPack,
		Boss,
	}
}
