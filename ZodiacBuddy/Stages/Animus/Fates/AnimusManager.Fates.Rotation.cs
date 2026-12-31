using System;
using ZodiacBuddy.Engine.Fates;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private string _experimentalGrinderFallbackLogKey = string.Empty;
	private DateTime _experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
	private ulong _experimentalGrinderMacroAnchorId;
	private ulong _experimentalGrinderPendingMacroTargetId;
	private DateTime _experimentalGrinderPendingMacroTargetSince = DateTime.MinValue;
	private ulong _experimentalGrinderPullCandidateId;
	private DateTime _experimentalGrinderPullCandidateSince = DateTime.MinValue;
	private DateTime _experimentalGrinderPullProbeUntil = DateTime.MinValue;
	private ulong _experimentalGrinderSuppressedPullCandidateId;
	private DateTime _experimentalGrinderSuppressedPullCandidateUntil = DateTime.MinValue;
	private DateTime _experimentalGrinderNextPullAt = DateTime.MinValue;
	private string _experimentalGrinderPullHoldReason = string.Empty;
	private DateTime _experimentalGrinderRotationStartupConfirmedSince = DateTime.MinValue;
	private bool _experimentalGrinderRotationStartupHandoffCompleted;

	private void ResetExperimentalGrinderCombatForNewRun()
	{
		_experimentalGrinderFallbackLogKey = string.Empty;
		_experimentalGrinderRotationStartupConfirmedSince = DateTime.MinValue;
		_experimentalGrinderRotationStartupHandoffCompleted = false;
		ResetExperimentalGrinderRetentionForNewRun();
		ResetExperimentalGrinderTargetOwnershipState();
	}

	private void ResetExperimentalGrinderTargetOwnershipState()
	{
		_experimentalGrinderRotationTargetMissingSince = DateTime.MinValue;
		_experimentalGrinderMacroAnchorId = 0;
		_experimentalGrinderPendingMacroTargetId = 0;
		_experimentalGrinderPendingMacroTargetSince = DateTime.MinValue;
		ClearExperimentalGrinderPullCandidate();
		_experimentalGrinderSuppressedPullCandidateId = 0;
		_experimentalGrinderSuppressedPullCandidateUntil = DateTime.MinValue;
		_experimentalGrinderNextPullAt = DateTime.MinValue;
		_experimentalGrinderPullHoldReason = string.Empty;
	}

	private void StartFateRotation()
	{
		ResetExperimentalGrinderTargetOwnershipState();
		_fateRotation.Acquire();
	}

	private bool EnsureExperimentalGrinderRotation(RotationTargeting targeting)
		=> _fateContext.Request.Purpose == FateExecutionPurpose.GeneralGrinder
			&& Service.Configuration.FateGrinder.ExperimentalCombat
			&& _fateRotation.AcquireAuto(targeting);

	private void LogExperimentalGrinderFallbackOnce(string key, string detail)
	{
		if (string.Equals(_experimentalGrinderFallbackLogKey, key, System.StringComparison.Ordinal))
		{
			return;
		}

		_experimentalGrinderFallbackLogKey = key;
		Service.PluginLog.Warning($"[ZodiacBuddy/GRINDER-COMBAT] Combat fallback: {detail}");
	}

	private void ReleaseExperimentalGrinderCombatSession(string reason)
	{
		ResetExperimentalGrinderTargetOwnershipState();
		_fateRotation.ReleaseNow(reason);
	}

	private void ReleaseFateRotationNow(string reason)
	{
		ResetExperimentalGrinderTargetOwnershipState();
		_fateRotation.ReleaseNow(reason);
	}

	private void RequestFateRotationStop(string reason)
	{
		ResetExperimentalGrinderTargetOwnershipState();
		_fateRotation.RequestStop(reason);
	}

	private void ProcessFateRotationStopRetry()
		=> _fateRotation.ProcessStopRetry();
}
