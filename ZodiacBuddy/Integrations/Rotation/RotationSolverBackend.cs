namespace ZodiacBuddy.Integrations.Rotation;

internal sealed class RotationSolverBackend : IRotationBackend
{
	private const string Owner = "ZodiacBuddyReborn";

	public string Name => "Rotation Solver Reborn";

	public bool Enabled => RotationSolverReborn.Enabled;

	public bool Active => Enabled && RotationSolverReborn.AutorotationActive();

	public bool TryStartManual()
	{
		if (!Enabled)
		{
			return false;
		}

		SetFateFilters(false);
		RotationSolverReborn.ChangeOperatingModeWithOverrides(
			RotationSolverOperatingMode.Manual,
			RotationSolverHostileType.AllTargetsCanAttack,
			RotationSolverSettingOverride.ForceOff,
			RotationSolverSettingOverride.ForceOff,
			RotationSolverSettingOverride.UseSetting);
		return Active;
	}

	public bool TryStartAuto(RotationTargeting targeting)
	{
		if (!Enabled)
		{
			return false;
		}

		SetFateFilters(true);
		RotationSolverReborn.AutodutyChangeOperatingModeWithOverrides(
			RotationSolverOperatingMode.AutoDuty,
			targeting == RotationTargeting.HighestMaxHp ? RotationSolverTargetingType.HighMaxHP : RotationSolverTargetingType.Nearest,
			RotationSolverHostileType.AllTargetsCanAttack,
			RotationSolverSettingOverride.ForceOn,
			RotationSolverSettingOverride.ForceOff,
			RotationSolverSettingOverride.UseSetting);
		return Active;
	}

	public void Stop()
		=> RotationSolverReborn.ChangeOperatingMode(RotationSolverOperatingMode.Off);

	public void Relinquish()
		=> RotationSolverReborn.Config.ClearTemporary(Owner);

	private static void SetFateFilters(bool enabled)
	{
		var value = enabled ? "true" : "false";
		RotationSolverReborn.Config.SetTemporary(Owner, "target.IgnoreNonFateInFate", value);
		RotationSolverReborn.Config.SetTemporary(Owner, "target.ForlornPriority", value);
	}
}
