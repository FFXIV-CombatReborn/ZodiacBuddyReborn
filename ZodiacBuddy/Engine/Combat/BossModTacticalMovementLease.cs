using System;
using System.Collections.Generic;

namespace ZodiacBuddy.Engine.Combat;

internal sealed class BossModTacticalMovementLease
{
	internal const float CloseRangeDistance = 2.6f;
	private const float CloseRangeCaptureDistance = 0.8f;
	private const float RangedDistance = 10f;

	private static readonly HashSet<uint> CloseRangeClassJobs =
	[
		1, 2, 3, 4,
		19, 20, 21, 22,
		29, 30, 32, 34,
		37, 39, 41,
	];

	private static readonly TimeSpan AcquireRetryDelay = TimeSpan.FromSeconds(2);

	private IBossModBackend? backend;
	private IBossModBackend? rejectedBackend;
	private DateTime nextAcquireAttemptAt = DateTime.MinValue;
	private float configuredRange;

	internal bool IsOwned => backend != null;
	internal float ConfiguredRange => configuredRange;
	internal static bool IsCloseRangeClassJob(uint classJobId) => CloseRangeClassJobs.Contains(classJobId);

	internal bool Acquire(uint classJobId, bool useMeleeCaptureRange = false)
	{
		var closeRange = IsCloseRangeClassJob(classJobId);
		var requestedRange = closeRange
			? useMeleeCaptureRange ? CloseRangeCaptureDistance : CloseRangeDistance
			: RangedDistance;
		var active = BossModControl.Active;
		if (backend != null && backend != active)
		{
			Release();
		}

		if (active == null)
		{
			return false;
		}

		if (backend != null)
		{
			if (MathF.Abs(configuredRange - requestedRange) < 0.05f)
			{
				return true;
			}

			if (!active.TrySetRange(requestedRange))
			{
				return false;
			}

			configuredRange = requestedRange;
			Service.PluginLog.Verbose($"[ZodiacBuddy/FATE] {active.Name} tactical movement range adjusted to {requestedRange:F1}y{(useMeleeCaptureRange && closeRange ? " for initial melee capture" : string.Empty)}.");
			return true;
		}

		if (rejectedBackend == active && DateTime.Now < nextAcquireAttemptAt)
		{
			return false;
		}

		if (!active.TryAcquire(requestedRange))
		{
			rejectedBackend = active;
			nextAcquireAttemptAt = DateTime.Now.Add(AcquireRetryDelay);
			return false;
		}

		rejectedBackend = null;
		backend = active;
		configuredRange = requestedRange;
		Service.PluginLog.Verbose($"[ZodiacBuddy/FATE] {active.Name} tactical movement acquired at {requestedRange:F1}y{(useMeleeCaptureRange && closeRange ? " for initial melee capture" : string.Empty)}; actions and autonomous targeting are suppressed.");
		return true;
	}

	internal bool TrySetMovementPaused(bool paused)
		=> backend?.TrySetMovementPaused(paused) ?? false;

	internal void Release()
	{
		if (backend is not { } owned)
		{
			return;
		}

		backend = null;
		configuredRange = 0f;
		owned.Release();
		Service.PluginLog.Verbose($"[ZodiacBuddy/FATE] {owned.Name} tactical movement released and its previous settings restored.");
	}
}
