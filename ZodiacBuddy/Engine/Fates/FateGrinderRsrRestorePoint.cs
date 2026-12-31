using System;

namespace ZodiacBuddy.Engine.Fates;

internal enum FateGrinderRsrRestoreResult
{
	Restored,
	NoBackup,
	Conflict,
	Failed,
}

internal static class FateGrinderRsrRestorePoint
{
	private const string HostileTypePath = "target.HostileType";
	private const string IgnoreNonFatePath = "target.IgnoreNonFateInFate";
	private const string ForlornPriorityPath = "target.ForlornPriority";

	internal static bool TryReadCurrent(out RotationSolverGrinderSettings settings, out string error)
	{
		settings = default;
		error = string.Empty;
		if (!RotationSolverReborn.Enabled)
		{
			error = "Rotation Solver Reborn isn't loaded, or it needs an update";
			return false;
		}

		var hostileType = RotationSolverReborn.Config.Get(HostileTypePath);
		if (string.IsNullOrWhiteSpace(hostileType)
			|| !bool.TryParse(RotationSolverReborn.Config.Get(IgnoreNonFatePath), out var ignoreNonFate)
			|| !bool.TryParse(RotationSolverReborn.Config.Get(ForlornPriorityPath), out var forlornPriority))
		{
			error = "Rotation Solver Reborn didn't report these settings";
			return false;
		}

		settings = new RotationSolverGrinderSettings(hostileType, ignoreNonFate, forlornPriority);
		return true;
	}

	internal static FateGrinderRsrRestoreResult TryRestore(bool force, out string message)
	{
		var backup = Service.Configuration.FateGrinder.RsrSettingsBackup;
		if (!backup.IsValid)
		{
			message = "No saved RSR restore point.";
			return FateGrinderRsrRestoreResult.NoBackup;
		}

		if (!RotationControl.TryRelinquishRotationSolver())
		{
			message = "Stop the running automation first. Nothing changed.";
			return FateGrinderRsrRestoreResult.Failed;
		}

		if (!TryReadCurrent(out var current, out var readError))
		{
			message = $"Could not read the current RSR settings. Nothing changed. {readError}.";
			return FateGrinderRsrRestoreResult.Failed;
		}

		if (!force && !MatchesApplied(current, backup))
		{
			message = $"RSR changed after ZodiacBuddy applied its preset. Current: {Format(current)}.";
			return FateGrinderRsrRestoreResult.Conflict;
		}

		RotationSolverGrinderSettings original = new RotationSolverGrinderSettings(
			backup.OriginalHostileType,
			backup.OriginalIgnoreNonFateInFate,
			backup.HasForlornPrioritySnapshot ? backup.OriginalForlornPriority : current.ForlornPriority);
		if (!TryWrite(original) || !TryReadCurrent(out var verified, out _) || !Matches(verified, original))
		{
			message = "Could not restore every RSR setting. The restore point was kept.";
			return FateGrinderRsrRestoreResult.Failed;
		}

		backup.Clear();
		Service.Configuration.Save();
		Service.PluginLog.Verbose($"[ZodiacBuddy/FATE-GRINDER-RSR] Saved settings restored; forced={force}.");
		message = "Previous RSR settings restored.";
		return FateGrinderRsrRestoreResult.Restored;
	}

	internal static void KeepCurrentAndClearBackup()
	{
		var backup = Service.Configuration.FateGrinder.RsrSettingsBackup;
		if (!backup.IsValid)
		{
			return;
		}

		backup.Clear();
		Service.Configuration.Save();
		Service.PluginLog.Verbose("[ZodiacBuddy/FATE-GRINDER-RSR] Restore point cleared; current settings kept.");
	}

	internal static string Format(RotationSolverGrinderSettings settings)
		=> $"Hostile={settings.HostileType}, IgnoreNonFATE={OnOff(settings.IgnoreNonFateInFate)}, Forlorn={OnOff(settings.ForlornPriority)}";

	private static bool TryWrite(RotationSolverGrinderSettings settings)
		=> RotationSolverReborn.Config.Set(HostileTypePath, settings.HostileType)
			&& RotationSolverReborn.Config.Set(IgnoreNonFatePath, settings.IgnoreNonFateInFate ? "true" : "false")
			&& RotationSolverReborn.Config.Set(ForlornPriorityPath, settings.ForlornPriority ? "true" : "false");

	private static bool MatchesApplied(RotationSolverGrinderSettings current, FateGrinderRsrSettingsBackup backup)
		=> string.Equals(current.HostileType, backup.AppliedHostileType, StringComparison.OrdinalIgnoreCase)
			&& current.IgnoreNonFateInFate == backup.AppliedIgnoreNonFateInFate
			&& (!backup.HasForlornPrioritySnapshot || current.ForlornPriority == backup.AppliedForlornPriority);

	private static bool Matches(RotationSolverGrinderSettings left, RotationSolverGrinderSettings right)
		=> string.Equals(left.HostileType, right.HostileType, StringComparison.OrdinalIgnoreCase)
			&& left.IgnoreNonFateInFate == right.IgnoreNonFateInFate
			&& left.ForlornPriority == right.ForlornPriority;

	private static string OnOff(bool value) => value ? "On" : "Off";
}
