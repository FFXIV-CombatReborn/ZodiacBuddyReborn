using System;
using System.Globalization;
using System.Numerics;
using System.Threading.Tasks;

namespace ZodiacBuddy.Integrations.CombatMovement;

internal sealed class BossModRebornBackend : IBossModBackend
{
	private const string Owner = "ZodiacBuddyReborn";
	private const string DistanceSetting = "ai.DistanceThresholds";
	private const string PauseSetting = "ai.ForbidMovement";

	private static readonly (string Path, string Value)[] RequiredSettings =
	[
		("ai.FollowSlot", "0"),
		("ai.MovementMode", "Full"),
		(PauseSetting, "false"),
		("ai.AllowActions", "false"),
		("ai.FollowDuringCombat", "true"),
		("ai.FollowDuringActiveBossModule", "true"),
		("ai.FollowOutOfCombat", "true"),
		("ai.FollowTarget", "true"),
		("ai.UseObstacleMaps", "true"),
		("ai.MoveDelay", "0"),
	];

	private static readonly (string Path, string Value)[] OptionalSettings =
	[
		("ai.DesiredPositional", "Any"),
		("ai.FollowRSRDesiredPositional", "false"),
		("ai.AlwaysGoToPositional", "false"),
		("ai.PreferredDistance", "0"),
		("ai.StayNearTarget", "false"),
		("ai.StayNearRole", "None"),
		("ai.StayInLeylines", "false"),
		("ai.LooseFollow", "false"),
		("ai.MoveToFixedSpot", "false"),
		("ai.UptimeRange", "Any"),
		("ai.AutoTarget", "false"),
		("ai.FateHelper", "false"),
		("ai.AutoAFK", "false"),
	];

	private string? lastRejectedSetting;

	public string Name => "BossMod Reborn";

	public bool Enabled => BossModReborn.Enabled;

	public bool TryAcquire(float range)
	{
		if (!Enabled)
		{
			return false;
		}

		if (ApplySettings(range) is { } rejected)
		{
			BossModReborn.Config.ClearTemporary(Owner);
			if (!string.Equals(lastRejectedSetting, rejected, StringComparison.Ordinal))
			{
				lastRejectedSetting = rejected;
				Service.PluginLog.Warning($"[ZodiacBuddy/IPC] BossMod Reborn rejected the temporary setting {rejected}.");
			}

			return false;
		}

		BossModReborn.AI.SetEnabled(true);
		if (BossModReborn.AI.IsEnabled())
		{
			return true;
		}

		BossModReborn.Config.ClearTemporary(Owner);
		return false;
	}

	public bool TrySetRange(float range)
		=> BossModReborn.Config.SetTemporary(Owner, DistanceSetting, FormatDistanceThresholds(range));

	public bool TrySetMovementPaused(bool paused)
		=> BossModReborn.Config.SetTemporary(Owner, PauseSetting, paused ? "true" : "false");

	public void Release()
	{
		BossModReborn.AI.SetEnabled(false);
		BossModReborn.Config.ClearTemporary(Owner);
	}

	public bool TryGetNavigationState(out BossModNavigationState state)
	{
		state = default;
		if (!Enabled)
		{
			return false;
		}

		var navigating = BossModReborn.AI.IsNavigating();
		state = new BossModNavigationState(navigating, BossModReborn.Movement.IsMoving(), navigating ? BossModReborn.AI.NaviTargetPos() : null);
		return true;
	}

	public bool TryGenerateObstacleMap(Vector3 center, float radius)
		=> BossModReborn.ObstacleMap.Generate(center, radius, false);

	public bool TryGetObstacleMapStatus(out TaskStatus status)
	{
		status = Enabled ? BossModReborn.ObstacleMap.GetGenerationStatus() : TaskStatus.RanToCompletion;
		return Enabled;
	}

	public bool HasObstacleMap()
		=> BossModReborn.ObstacleMap.HasTempMap();

	public bool TryClearObstacleMap()
		=> BossModReborn.ObstacleMap.ClearTempMap();

	private string? ApplySettings(float range)
	{
		foreach (var (path, value) in RequiredSettings)
		{
			if (!BossModReborn.Config.SetTemporary(Owner, path, value))
			{
				return path;
			}
		}

		if (!TrySetRange(range))
		{
			return DistanceSetting;
		}

		foreach (var (path, value) in OptionalSettings)
		{
			BossModReborn.Config.SetTemporary(Owner, path, value);
		}

		return null;
	}

	private static string FormatDistanceThresholds(float maximum)
	{
		var range = $"{{\"Minimum\":0,\"Maximum\":{maximum.ToString(CultureInfo.InvariantCulture)}}}";
		return $"{{\"Tank\":{range},\"Healer\":{range},\"Melee\":{range},\"Ranged\":{range}}}";
	}
}
