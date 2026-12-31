using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Engine.Fates;
using ZodiacBuddy.Stages.Animus.Travel;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private const byte GrinderMultiPullStopProgressPercent = 90;
	private const double GrinderMultiPullCandidateTimeoutMs = 7000d;
	private const double GrinderMultiPullProbeSettleMs = 1200d;
	private const double GrinderMultiPullRetrySuppressMs = 3000d;
	private const double GrinderMultiPullPressureLossDebounceMs = 350d;
	private const double GrinderMultiPullRetentionRecoveryMs = 5000d;

	private Vector3? _experimentalGrinderPackAnchor;
	private readonly HashSet<ulong> _experimentalGrinderPullProtectedThreatIds = new();
	private DateTime _experimentalGrinderPullPressureLossSince = DateTime.MinValue;
	private ulong _experimentalGrinderPullPressureLostId;
	private DateTime _experimentalGrinderRetentionHoldUntil = DateTime.MinValue;
	private int _experimentalGrinderAdaptivePackCeiling;

	private bool TryStartExperimentalGrinderMultiPull(
		IFate fate,
		IReadOnlyList<IBattleNpc> enemies,
		IBattleNpc currentTarget,
		ExperimentalGrinderCombatPolicy combatPolicy,
		IPlayerCharacter player,
		bool countCurrentTargetAsEngaged,
		out string status)
	{
		status = string.Empty;
		var config = Service.Configuration.FateGrinder;
		if (!config.MultiPullEnabled || combatPolicy != ExperimentalGrinderCombatPolicy.GenericPack)
		{
			ClearExperimentalGrinderPullCandidate();
			ClearExperimentalGrinderPullHold();
			return false;
		}

		var classJobId = player.ClassJob.RowId;
		var jobAbbreviation = FateGrinderMultiPullProfiles.GetAbbreviation(classJobId);
		var configuredPackSize = FateGrinderMultiPullProfiles.GetPackSize(config, classJobId);
		if (configuredPackSize <= 1)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold($"{jobAbbreviation} profile is set to a single target");
			return false;
		}

		var actualThreatIds = FateTargeting.GetCurrentFateThreatIds(fate.FateId);
		if (actualThreatIds.Count == 0 && _experimentalGrinderPullCandidateId == 0)
		{
			_experimentalGrinderPackAnchor = null;
			SetExperimentalGrinderPullHold("waiting for the first current-FATE enemy to establish real pressure before adding another pull");
			return false;
		}

		var desiredPackSize = _experimentalGrinderAdaptivePackCeiling > 0
			? Math.Min(configuredPackSize, _experimentalGrinderAdaptivePackCeiling)
			: configuredPackSize;
		var pendingCandidate = FindLoadedExperimentalGrinderFateEnemy(_experimentalGrinderPullCandidateId, fate.FateId);
		var candidateActuallyEngaged = pendingCandidate != null && actualThreatIds.Contains(pendingCandidate.GameObjectId);

		HashSet<ulong> engagedIds = new HashSet<ulong>(actualThreatIds);
		if (countCurrentTargetAsEngaged
			&& (_experimentalGrinderPullCandidateId == 0 || currentTarget.GameObjectId != _experimentalGrinderPullCandidateId || candidateActuallyEngaged))
		{
			engagedIds.Add(currentTarget.GameObjectId);
		}

		var engagedCount = engagedIds.Count;
		var now = DateTime.Now;

		if (_experimentalGrinderPullCandidateId != 0
			&& TryDetectExperimentalGrinderProtectedPressureLoss(fate.FateId, actualThreatIds, now, out var lostThreatId, out var lostThreatName))
		{
			var candidateId = _experimentalGrinderPullCandidateId;
			var candidateName = pendingCandidate?.Name.TextValue ?? candidateId.ToString();
			if (_fateContext.NavigationActive && _fateContext.NavigationIntent == FateNavigationIntent.PullCandidate)
			{
				StopFateOwnedNavigation();
			}

			var retainedCount = Math.Max(2, actualThreatIds.Count);
			var previousCeiling = _experimentalGrinderAdaptivePackCeiling > 0
				? _experimentalGrinderAdaptivePackCeiling
				: configuredPackSize;
			_experimentalGrinderAdaptivePackCeiling = Math.Min(previousCeiling, retainedCount);
			_experimentalGrinderRetentionHoldUntil = now.AddMilliseconds(GrinderMultiPullRetentionRecoveryMs);
			RestoreExperimentalGrinderRetainedPackTarget(
				fate.FateId,
				actualThreatIds,
				candidateId,
				"a deliberate pull caused previously engaged pressure to drop");
			SuppressExperimentalGrinderPullCandidate(candidateId, now);
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold(
				$"pack retention loss detected on {lostThreatName}; adaptive ceiling {_experimentalGrinderAdaptivePackCeiling}/{configuredPackSize}");
			Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Aborted '{candidateName}' ({candidateId}); lost pressure on '{lostThreatName}' ({lostThreatId}), pack ceiling={_experimentalGrinderAdaptivePackCeiling}/{configuredPackSize}.");
			return false;
		}

		if (candidateActuallyEngaged)
		{
			var acquiredName = pendingCandidate!.Name.TextValue;
			var acquiredId = pendingCandidate.GameObjectId;
			if (_fateContext.NavigationActive && _fateContext.NavigationIntent == FateNavigationIntent.PullCandidate)
			{
				StopFateOwnedNavigation();
			}

			ClearExperimentalGrinderPullCandidate();
			_experimentalGrinderNextPullAt = DateTime.Now.AddMilliseconds(600);
			ClearExperimentalGrinderPullHold();
			Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Acquired '{acquiredName}' ({acquiredId}), pack={actualThreatIds.Count}/{desiredPackSize}.");
			return false;
		}

		if (engagedCount >= desiredPackSize)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold($"pack full {engagedCount}/{desiredPackSize}{(desiredPackSize != configuredPackSize ? $" (configured {configuredPackSize}; retention-capped)" : string.Empty)}");
			return false;
		}

		if (player.MaxHp == 0)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold("player HP is unavailable");
			return false;
		}

		var hpPercent = (int)MathF.Round(player.CurrentHp * 100f / player.MaxHp);
		if (hpPercent < config.EffectiveMultiPullHpFloorPercent)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold($"HP {hpPercent}% is below {config.EffectiveMultiPullHpFloorPercent}%");
			return false;
		}

		if (fate.Progress >= GrinderMultiPullStopProgressPercent)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold($"FATE progress is {fate.Progress}%");
			return false;
		}

		if (HasNearbyForlorn(enemies, player.Position))
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold("Forlorn priority target is nearby");
			return false;
		}

		_ = FateTargeting.GetBestDirectThreatTarget(
			fate.FateId,
			0,
			fate.Position,
			fate.Radius,
			true,
			out var externalThreats,
			out _,
			out _,
			out _);
		if (externalThreats > 0)
		{
			ClearExperimentalGrinderPullCandidate();
			SetExperimentalGrinderPullHold($"external threat pressure={externalThreats}");
			return false;
		}

		var pullRadius = config.EffectiveMultiPullRadius;
		var pullRadiusSquared = pullRadius * pullRadius;
		if (now < _experimentalGrinderRetentionHoldUntil)
		{
			var remainingMs = (_experimentalGrinderRetentionHoldUntil - now).TotalMilliseconds;
			SetExperimentalGrinderPullHold($"consolidating retained pack after aggro loss ({remainingMs:F0}ms)");
			return false;
		}

		var maxPackSpread = pullRadius + 4f;
		var maxPackSpreadSquared = maxPackSpread * maxPackSpread;
		foreach (var enemy in enemies)
		{
			if (engagedIds.Contains(enemy.GameObjectId)
				&& NavigationGeometry.HorizontalDistanceSquared(player.Position, enemy.Position) > maxPackSpreadSquared)
			{
				ClearExperimentalGrinderPullCandidate();
				SetExperimentalGrinderPullHold($"current pack is already spread beyond {maxPackSpread:F0}y");
				return false;
			}
		}

		if (_experimentalGrinderPullCandidateId != 0)
		{
			if (pendingCandidate == null)
			{
				var lostId = _experimentalGrinderPullCandidateId;
				ClearExperimentalGrinderPullCandidate();
				_experimentalGrinderNextPullAt = now.AddMilliseconds(600);
				SetExperimentalGrinderPullHold($"pull candidate {lostId} disappeared");
				return false;
			}

			if (!IsExperimentalGrinderCandidateInsideRetentionEnvelope(
					pendingCandidate,
					enemies,
					engagedIds,
					pullRadius,
					maxPackSpread,
					out var retentionReason))
			{
				var abandonedId = pendingCandidate.GameObjectId;
				var abandonedName = pendingCandidate.Name.TextValue;
				RestoreExperimentalGrinderRetainedPackTarget(
					fate.FateId,
					actualThreatIds,
					abandonedId,
					retentionReason);
				SuppressExperimentalGrinderPullCandidate(abandonedId, now);
				ClearExperimentalGrinderPullCandidate();
				_experimentalGrinderNextPullAt = now.AddMilliseconds(600);
				SetExperimentalGrinderPullHold(retentionReason);
				Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Abandoned '{abandonedName}' ({abandonedId}): {retentionReason}.");
				return false;
			}

			var candidateDistanceSquared = NavigationGeometry.HorizontalDistanceSquared(player.Position, pendingCandidate.Position);
			if (candidateDistanceSquared > pullRadiusSquared)
			{
				var abandonedId = pendingCandidate.GameObjectId;
				var abandonedName = pendingCandidate.Name.TextValue;
				SuppressExperimentalGrinderPullCandidate(abandonedId, now);
				ClearExperimentalGrinderPullCandidate();
				SetExperimentalGrinderPullHold($"committed candidate {abandonedName} moved outside {pullRadius:F0}y");
				return false;
			}

			if (_experimentalGrinderPullCandidateSince != DateTime.MinValue
				&& (now - _experimentalGrinderPullCandidateSince).TotalMilliseconds >= GrinderMultiPullCandidateTimeoutMs)
			{
				var timedOutId = pendingCandidate.GameObjectId;
				var timedOutName = pendingCandidate.Name.TextValue;
				SuppressExperimentalGrinderPullCandidate(timedOutId, now);
				ClearExperimentalGrinderPullCandidate();
				_experimentalGrinderNextPullAt = now.AddMilliseconds(600);
				SetExperimentalGrinderPullHold($"candidate {timedOutName} did not join pressure within {GrinderMultiPullCandidateTimeoutMs / 1000d:F0}s");
				Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Timed out '{timedOutName}' ({timedOutId}); suppressed for {GrinderMultiPullRetrySuppressMs / 1000d:F0}s.");
				return false;
			}

			if (_fateContext.NavigationActive && _fateContext.NavigationIntent == FateNavigationIntent.PullCandidate)
			{
				status =
					$"Experimental grinder: {jobAbbreviation} multi-pull {engagedCount}/{desiredPackSize}; committed pull candidate {pendingCandidate.Name.TextValue} while the rotation plugin freely retargets/attacks.";
				return true;
			}

			if (_experimentalGrinderPullProbeUntil != DateTime.MinValue)
			{
				if (now < _experimentalGrinderPullProbeUntil)
				{
					var remainingMs = (_experimentalGrinderPullProbeUntil - now).TotalMilliseconds;
					ClearExperimentalGrinderPullHold();
					status =
						$"Experimental grinder: close-pull probe on committed {pendingCandidate.Name.TextValue}; waiting {remainingMs:F0}ms for real pressure while the rotation plugin remains active and movement stays neutral.";
					return true;
				}

				var failedId = pendingCandidate.GameObjectId;
				var failedName = pendingCandidate.Name.TextValue;
				SuppressExperimentalGrinderPullCandidate(failedId, now);
				ClearExperimentalGrinderPullCandidate();
				_experimentalGrinderNextPullAt = now.AddMilliseconds(600);
				SetExperimentalGrinderPullHold($"close pass on {failedName} did not establish pressure");
				Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Probe missed '{failedName}' ({failedId}); suppressed for {GrinderMultiPullRetrySuppressMs / 1000d:F0}s.");
				return false;
			}

			if (now < _experimentalGrinderNextPullAt)
			{
				SetExperimentalGrinderPullHold($"holding committed candidate {pendingCandidate.Name.TextValue} before retrying its local path");
				return false;
			}

			ClearExperimentalGrinderPullHold();
			return StartExperimentalGrinderPullNudge(
				pendingCandidate,
				currentTarget,
				player,
				jobAbbreviation,
				engagedCount,
				desiredPackSize,
				pullRadius,
				now,
				out status,
				continuingCandidate: true);
		}

		if (now < _experimentalGrinderNextPullAt)
		{
			SetExperimentalGrinderPullHold($"settling pack {engagedCount}/{desiredPackSize}");
			return false;
		}

		IBattleNpc? candidate = null;
		var bestDistanceSquared = float.MaxValue;
		string? nearestRetentionRejection = null;
		var nearestRejectedDistanceSquared = float.MaxValue;
		foreach (var enemy in enemies)
		{
			if (engagedIds.Contains(enemy.GameObjectId)
				|| IsForlorn(enemy)
				|| IsExperimentalGrinderPullCandidateSuppressed(enemy.GameObjectId, now))
			{
				continue;
			}

			var distanceSquared = NavigationGeometry.HorizontalDistanceSquared(player.Position, enemy.Position);
			if (distanceSquared > pullRadiusSquared)
			{
				continue;
			}

			if (!IsExperimentalGrinderCandidateInsideRetentionEnvelope(
					enemy,
					enemies,
					engagedIds,
					pullRadius,
					maxPackSpread,
					out var retentionReason))
			{
				if (distanceSquared < nearestRejectedDistanceSquared)
				{
					nearestRejectedDistanceSquared = distanceSquared;
					nearestRetentionRejection = retentionReason;
				}
				continue;
			}

			if (distanceSquared >= bestDistanceSquared)
			{
				continue;
			}

			candidate = enemy;
			bestDistanceSquared = distanceSquared;
		}

		if (candidate == null)
		{
			SetExperimentalGrinderPullHold(nearestRetentionRejection ?? $"no unengaged FATE enemy within {pullRadius:F0}y");
			return false;
		}

		_experimentalGrinderPullProtectedThreatIds.Clear();
		foreach (var threatId in actualThreatIds)
		{
			_experimentalGrinderPullProtectedThreatIds.Add(threatId);
		}

		_experimentalGrinderPullPressureLossSince = DateTime.MinValue;
		_experimentalGrinderPullPressureLostId = 0;
		_experimentalGrinderPullCandidateId = candidate.GameObjectId;
		_experimentalGrinderPullCandidateSince = now;
		_experimentalGrinderNextPullAt = DateTime.MinValue;
		ClearExperimentalGrinderPullHold();
		return StartExperimentalGrinderPullNudge(
			candidate,
			currentTarget,
			player,
			jobAbbreviation,
			engagedCount,
			desiredPackSize,
			pullRadius,
			now,
			out status,
			continuingCandidate: false);
	}

	private bool StartExperimentalGrinderPullNudge(
		IBattleNpc candidate,
		IBattleNpc currentTarget,
		IPlayerCharacter player,
		string jobAbbreviation,
		int engagedCount,
		int desiredPackSize,
		float pullRadius,
		DateTime now,
		out string status,
		bool continuingCandidate)
	{
		status = string.Empty;
		var candidateDistance = MathF.Sqrt(NavigationGeometry.HorizontalDistanceSquared(player.Position, candidate.Position));
		var arrivalDistance = GetExperimentalGrinderPullArrivalDistance(candidate);
		ClearExperimentalGrinderMacroTargetCandidate();
		EnsureFateNavigation(
			candidate.Position,
			false,
			$"local multi-pull candidate {candidate.GameObjectId}",
			FateNavigationIntent.PullCandidate,
			arrivalDistance);
		if (!_fateContext.NavigationActive || _fateContext.NavigationIntent != FateNavigationIntent.PullCandidate)
		{
			_experimentalGrinderNextPullAt = now.AddMilliseconds(600);
			SetExperimentalGrinderPullHold("local pull navigation was unavailable");
			return false;
		}

		if (!continuingCandidate)
		{
			Service.PluginLog.Verbose($"[ZodiacBuddy/GRINDER-PULL] Pulling '{candidate.Name.TextValue}' ({candidate.GameObjectId}), pack={engagedCount}/{desiredPackSize}, distance={candidateDistance:F1}y.");
		}

		status =
			$"Experimental grinder: {jobAbbreviation} multi-pull {engagedCount}/{desiredPackSize}; " +
			$"committed acquisition of {candidate.Name.TextValue} ({candidateDistance:F1}y) while the rotation plugin keeps target/action ownership.";
		return true;
	}

	private static float GetExperimentalGrinderPullArrivalDistance(IBattleNpc candidate)
	{
		return Math.Clamp(candidate.HitboxRadius + 0.75f, 2.25f, 4f);
	}

	private void ClearExperimentalGrinderPullCandidate()
	{
		_experimentalGrinderPullCandidateId = 0;
		_experimentalGrinderPullCandidateSince = DateTime.MinValue;
		_experimentalGrinderPullProbeUntil = DateTime.MinValue;
		_experimentalGrinderPullProtectedThreatIds.Clear();
		_experimentalGrinderPullPressureLossSince = DateTime.MinValue;
		_experimentalGrinderPullPressureLostId = 0;
	}

	private void ResetExperimentalGrinderRetentionForNewRun()
	{
		_experimentalGrinderPackAnchor = null;
		_experimentalGrinderPullProtectedThreatIds.Clear();
		_experimentalGrinderPullPressureLossSince = DateTime.MinValue;
		_experimentalGrinderPullPressureLostId = 0;
		_experimentalGrinderRetentionHoldUntil = DateTime.MinValue;
		_experimentalGrinderAdaptivePackCeiling = 0;
	}

	private bool TryDetectExperimentalGrinderProtectedPressureLoss(
		ushort fateId,
		HashSet<ulong> actualThreatIds,
		DateTime now,
		out ulong lostThreatId,
		out string lostThreatName)
	{
		lostThreatId = 0;
		lostThreatName = string.Empty;
		if (_experimentalGrinderPullProtectedThreatIds.Count == 0)
		{
			_experimentalGrinderPullPressureLossSince = DateTime.MinValue;
			_experimentalGrinderPullPressureLostId = 0;
			return false;
		}

		ulong missingId = 0;
		var missingName = string.Empty;
		foreach (var protectedId in _experimentalGrinderPullProtectedThreatIds)
		{
			if (actualThreatIds.Contains(protectedId))
			{
				continue;
			}

			var stillAlive = FindLoadedExperimentalGrinderFateEnemy(protectedId, fateId);
			if (stillAlive == null)
			{
				_experimentalGrinderPullProtectedThreatIds.Remove(protectedId);
				continue;
			}

			missingId = protectedId;
			missingName = stillAlive.Name.TextValue;
			break;
		}

		if (missingId == 0)
		{
			_experimentalGrinderPullPressureLossSince = DateTime.MinValue;
			_experimentalGrinderPullPressureLostId = 0;
			return false;
		}

		if (_experimentalGrinderPullPressureLostId != missingId)
		{
			_experimentalGrinderPullPressureLostId = missingId;
			_experimentalGrinderPullPressureLossSince = now;
			return false;
		}

		if (_experimentalGrinderPullPressureLossSince == DateTime.MinValue)
		{
			_experimentalGrinderPullPressureLossSince = now;
		}

		if ((now - _experimentalGrinderPullPressureLossSince).TotalMilliseconds < GrinderMultiPullPressureLossDebounceMs)
		{
			return false;
		}

		lostThreatId = missingId;
		lostThreatName = missingName;
		return true;
	}

	private void RefreshExperimentalGrinderPackAnchor(
		IFate fate,
		ExperimentalGrinderCombatPolicy combatPolicy,
		IPlayerCharacter player,
		HashSet<ulong> actualThreatIds)
	{
		var config = Service.Configuration.FateGrinder;
		if (!config.MultiPullEnabled || combatPolicy != ExperimentalGrinderCombatPolicy.GenericPack)
		{
			_experimentalGrinderPackAnchor = null;
			return;
		}

		if (actualThreatIds.Count == 0)
		{
			if (_experimentalGrinderPullCandidateId == 0 && _experimentalGrinderPackAnchor != null)
			{
				_experimentalGrinderPackAnchor = null;
				_experimentalGrinderRetentionHoldUntil = DateTime.MinValue;
			}

			return;
		}

		if (_experimentalGrinderPackAnchor != null)
		{
			return;
		}

		_experimentalGrinderPackAnchor = player.Position;
	}

	private string BuildExperimentalGrinderRotationRetentionReason(
		IBattleNpc target,
		IReadOnlyList<IBattleNpc> enemies,
		HashSet<ulong> actualThreatIds,
		float pullRadius)
	{
		if (!IsExperimentalGrinderCandidateInsideRetentionEnvelope(
				target,
				enemies,
				actualThreatIds,
				pullRadius,
				pullRadius + 4f,
				out var envelopeReason))
		{
			return envelopeReason;
		}

		return "the rotation plugin selected a current-FATE mob that is not part of actual retained pressure; only the deliberate multi-pull planner may physically acquire additional mobs while a pack is active";
	}

	private bool IsExperimentalGrinderCandidateInsideRetentionEnvelope(
		IBattleNpc candidate,
		IReadOnlyList<IBattleNpc> enemies,
		HashSet<ulong> engagedIds,
		float pullRadius,
		float maxPackSpread,
		out string reason)
	{
		reason = string.Empty;
		if (_experimentalGrinderPackAnchor is Vector3 packAnchor
			&& NavigationGeometry.HorizontalDistanceSquared(packAnchor, candidate.Position) > pullRadius * pullRadius)
		{
			reason = $"candidate {candidate.Name.TextValue} would leave the local pack anchor by more than {pullRadius:F0}y";
			return false;
		}

		var maxPackSpreadSquared = maxPackSpread * maxPackSpread;
		foreach (var enemy in enemies)
		{
			if (!engagedIds.Contains(enemy.GameObjectId) || enemy.GameObjectId == candidate.GameObjectId)
			{
				continue;
			}

			if (NavigationGeometry.HorizontalDistanceSquared(enemy.Position, candidate.Position) <= maxPackSpreadSquared)
			{
				continue;
			}

			reason = $"candidate {candidate.Name.TextValue} would stretch the retained pack beyond {maxPackSpread:F0}y from {enemy.Name.TextValue}";
			return false;
		}

		return true;
	}

	private IBattleNpc? RestoreExperimentalGrinderRetainedPackTarget(
		ushort fateId,
		HashSet<ulong> actualThreatIds,
		ulong rejectedCandidateId,
		string reason)
	{
		if (actualThreatIds.Count == 0)
		{
			return null;
		}

		if (Svc.Targets.Target is IBattleNpc existing && actualThreatIds.Contains(existing.GameObjectId))
		{
			return existing;
		}

		var player = Player.Object;
		IBattleNpc? retainedTarget = null;
		var bestDistanceSquared = float.MaxValue;
		foreach (var threatId in actualThreatIds)
		{
			var threat = FindLoadedExperimentalGrinderFateEnemy(threatId, fateId);
			if (threat == null)
			{
				continue;
			}

			var distanceSquared = player == null
				? 0f
				: NavigationGeometry.HorizontalDistanceSquared(player.Position, threat.Position);
			if (retainedTarget != null && distanceSquared >= bestDistanceSquared)
			{
				continue;
			}

			retainedTarget = threat;
			bestDistanceSquared = distanceSquared;
		}

		if (retainedTarget == null)
		{
			return null;
		}

		Svc.Targets.Target = retainedTarget;
		_experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
		_experimentalGrinderMacroAnchorId = 0;
		ClearExperimentalGrinderMacroTargetCandidate();
		return retainedTarget;
	}

	private void SuppressExperimentalGrinderPullCandidate(ulong candidateId, DateTime now)
	{
		_experimentalGrinderSuppressedPullCandidateId = candidateId;
		_experimentalGrinderSuppressedPullCandidateUntil = now.AddMilliseconds(GrinderMultiPullRetrySuppressMs);
	}

	private bool IsExperimentalGrinderPullCandidateSuppressed(ulong candidateId, DateTime now)
	{
		if (_experimentalGrinderSuppressedPullCandidateId == 0)
		{
			return false;
		}

		if (now >= _experimentalGrinderSuppressedPullCandidateUntil)
		{
			_experimentalGrinderSuppressedPullCandidateId = 0;
			_experimentalGrinderSuppressedPullCandidateUntil = DateTime.MinValue;
			return false;
		}

		return _experimentalGrinderSuppressedPullCandidateId == candidateId;
	}

	private void SetExperimentalGrinderPullHold(string reason)
	{
		if (string.Equals(_experimentalGrinderPullHoldReason, reason, StringComparison.Ordinal))
		{
			return;
		}

		_experimentalGrinderPullHoldReason = reason;
	}

	private void ClearExperimentalGrinderPullHold()
		=> _experimentalGrinderPullHoldReason = string.Empty;
}
