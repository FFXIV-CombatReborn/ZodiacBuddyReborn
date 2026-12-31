using Dalamud.Game.ClientState.Conditions;
using ECommons.DalamudServices;
using System;

namespace ZodiacBuddy.Engine.Combat;

internal sealed class RotationLease(string logTag)
{
	private static readonly TimeSpan VerifyInterval = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan StopRetryWindow = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan StopRetryInterval = TimeSpan.FromMilliseconds(500);

	private IRotationBackend? backend;
	private RotationTargeting? autoTargeting;
	private DateTime nextStartAttemptAt = DateTime.MinValue;
	private DateTime nextVerifyAt = DateTime.MinValue;
	private DateTime stopRetryUntil = DateTime.MinValue;
	private DateTime nextStopAttemptAt = DateTime.MinValue;

	internal bool IsOwned => backend != null;
	internal bool IsAutoOwned => backend != null && autoTargeting != null;
	internal bool HasPendingStop => stopRetryUntil != DateTime.MinValue;

	internal bool Acquire()
		=> Start(null);

	internal bool AcquireAuto(RotationTargeting targeting)
		=> Start(targeting);

	internal void ReleaseNow(string reason)
	{
		if (backend is not { } owned)
		{
			return;
		}

		owned.Stop();
		Service.PluginLog.Verbose($"[ZodiacBuddy/{logTag}] {owned.Name} stopped: {reason}.");
		ClearOwnership();
	}

	internal void RequestStop(string reason)
	{
		if (backend is not { } owned)
		{
			return;
		}

		if (!HasPendingStop)
		{
			Service.PluginLog.Verbose($"[ZodiacBuddy/{logTag}] {owned.Name} stop requested: {reason}.");
			stopRetryUntil = DateTime.Now.Add(StopRetryWindow);
			nextStopAttemptAt = DateTime.MinValue;
		}

		ProcessStopRetry();
	}

	internal void ProcessStopRetry()
	{
		var now = DateTime.Now;
		if (backend is not { } owned || !HasPendingStop || now < nextStopAttemptAt)
		{
			return;
		}

		owned.Stop();
		if (!owned.Active)
		{
			ClearOwnership();
			return;
		}

		nextStopAttemptAt = now.Add(StopRetryInterval);
		if (now < stopRetryUntil)
		{
			return;
		}

		Service.PluginLog.Warning($"[ZodiacBuddy/{logTag}] {owned.Name} still reports its rotation as running after repeated stop requests.");
		ClearOwnership();
	}

	private bool Start(RotationTargeting? targeting)
	{
		var active = RotationControl.Active;
		if (backend is { } previous && previous != active)
		{
			previous.Stop();
			ClearOwnership();
		}

		if (active == null)
		{
			return false;
		}

		if (HasPendingStop)
		{
			ClearPendingStop();
			nextVerifyAt = DateTime.MinValue;
		}

		if (Svc.Condition[ConditionFlag.Unconscious] || Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
		{
			return backend != null;
		}

		var now = DateTime.Now;
		var unchanged = backend != null && autoTargeting == targeting;
		if (unchanged)
		{
			if (now < nextVerifyAt)
			{
				return true;
			}

			nextVerifyAt = now.Add(VerifyInterval);
			if (active.Active)
			{
				return true;
			}
		}
		else if (now < nextStartAttemptAt)
		{
			return false;
		}

		if (!(targeting is { } auto ? active.TryStartAuto(auto) : active.TryStartManual()))
		{
			nextStartAttemptAt = now.Add(VerifyInterval);
			backend?.Stop();
			ClearOwnership();
			return false;
		}

		if (backend == null)
		{
			backend = active;
			RotationControl.Hold(active);
		}

		autoTargeting = targeting;
		nextVerifyAt = now.Add(VerifyInterval);
		var mode = targeting is { } type ? $"automatic targeting ({type})" : "manual targeting";
		Service.PluginLog.Verbose(unchanged
			? $"[ZodiacBuddy/{logTag}] {active.Name} had turned itself off; restarted with {mode}."
			: $"[ZodiacBuddy/{logTag}] {active.Name} started with {mode}.");
		return true;
	}

	private void ClearOwnership()
	{
		if (backend is { } owned)
		{
			backend = null;
			RotationControl.Drop(owned);
		}

		autoTargeting = null;
		ClearPendingStop();
	}

	private void ClearPendingStop()
	{
		stopRetryUntil = DateTime.MinValue;
		nextStopAttemptAt = DateTime.MinValue;
	}
}
