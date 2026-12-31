using ECommons.GameHelpers;
using System;

namespace ZodiacBuddy.Integrations.Rotation;

internal sealed class WrathComboBackend : IRotationBackend
{
	internal const string PluginName = "ZodiacBuddyReborn";
	private const int UserCancelledReason = 0;

	private static readonly TimeSpan RegistrationRetryDelay = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan RevokedDelay = TimeSpan.FromMinutes(2);

	private Guid? lease;
	private uint leasedJob;
	private DateTime nextRegistrationAt = DateTime.MinValue;

	public string Name => "WrathCombo";

	public bool Enabled => WrathCombo.Enabled;

	public bool Active
		=> lease != null
			&& Enabled
			&& Player.Object is { } player
			&& player.ClassJob.RowId == leasedJob
			&& WrathCombo.GetAutoRotationState();

	public bool TryStartManual()
		=> TryStart(WrathDpsRotationMode.Manual, false);

	public bool TryStartAuto(RotationTargeting targeting)
		=> TryStart(targeting == RotationTargeting.HighestMaxHp ? WrathDpsRotationMode.HighestMax : WrathDpsRotationMode.Nearest, true);

	public void Stop()
	{
		if (lease is { } id)
		{
			Accept(WrathCombo.SetAutoRotationState(id, false));
		}
	}

	public void Relinquish()
	{
		if (lease is not { } id)
		{
			return;
		}

		ForgetLease();
		WrathCombo.ReleaseControl(id);
	}

	internal void OnLeaseCancelled(int reason, string details)
	{
		ForgetLease();
		if (reason != UserCancelledReason)
		{
			return;
		}

		nextRegistrationAt = DateTime.Now.Add(RevokedDelay);
		Service.PluginLog.Warning($"[ZodiacBuddy/IPC] WrathCombo's user revoked the lease. {details}");
		ZodiacBuddyPlugin.PrintError($"You revoked ZodiacBuddy's control in WrathCombo, so it can't attack for {RevokedDelay.TotalMinutes:F0} minutes.");
	}

	private bool TryStart(WrathDpsRotationMode mode, bool auto)
	{
		if (!Enabled || Player.Object is not { } player || !TryRegister(out var id))
		{
			return false;
		}

		if (!Accept(WrathCombo.SetAutoRotationState(id, true)))
		{
			return false;
		}

		var job = player.ClassJob.RowId;
		if (leasedJob != job)
		{
			if (!Accept(WrathCombo.SetCurrentJobAutoRotationReady(id)))
			{
				Stop();
				return false;
			}

			leasedJob = job;
		}

		if (SetOption(id, WrathAutoRotationOption.DpsRotationMode, (int)mode)
			&& SetOption(id, WrathAutoRotationOption.InCombatOnly, false)
			&& SetOption(id, WrathAutoRotationOption.OnlyAttackInCombat, false))
		{
			SetOption(id, WrathAutoRotationOption.FatePriority, auto);
			SetOption(id, WrathAutoRotationOption.QuestPriority, false);
			SetOption(id, WrathAutoRotationOption.DpsAlwaysHardTarget, auto);
			SetOption(id, WrathAutoRotationOption.HealerAlwaysHardTarget, false);
			SetOption(id, WrathAutoRotationOption.HealerRotationMode, (int)WrathHealerRotationMode.LowestCurrent);
			return lease != null;
		}

		Stop();
		return false;
	}

	private bool TryRegister(out Guid id)
	{
		if (lease is { } current)
		{
			id = current;
			return true;
		}

		id = Guid.Empty;
		var now = DateTime.Now;
		if (now < nextRegistrationAt || !WrathCombo.IPCReady())
		{
			return false;
		}

		if (WrathCombo.RegisterForLeaseWithCallback(PluginName, PluginName, null) is not { } registered)
		{
			nextRegistrationAt = now.Add(RegistrationRetryDelay);
			Service.PluginLog.Warning("[ZodiacBuddy/IPC] WrathCombo did not grant a lease.");
			return false;
		}

		lease = registered;
		leasedJob = 0;
		id = registered;
		return true;
	}

	private bool SetOption(Guid id, WrathAutoRotationOption option, object value)
		=> Accept(WrathCombo.SetAutoRotationConfigState(id, (int)option, value));

	private bool Accept(WrathSetResult? result)
	{
		switch (result)
		{
			case WrathSetResult.Okay:
			case WrathSetResult.OkayWorking:
			case WrathSetResult.Duplicate:
			return true;
			case WrathSetResult.InvalidLease:
			case WrathSetResult.BlacklistedLease:
			ForgetLease();
			return false;
			default:
			return false;
		}
	}

	private void ForgetLease()
	{
		lease = null;
		leasedJob = 0;
	}
}
