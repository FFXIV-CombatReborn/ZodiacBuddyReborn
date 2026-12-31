using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading.Tasks;

namespace ZodiacBuddy.Integrations.CombatMovement;

internal sealed class BossModBackend : IBossModBackend
{
	private const string PresetName = "ZodiacBuddyReborn";
	private const string RangeModule = "BossMod.Autorotation.MiscAI.StayCloseToTarget";
	private const string MovementModule = "BossMod.Autorotation.MiscAI.NormalMovement";
	private const string PresetDefinition =
		$$$"""
		{"Name":"{{{PresetName}}}","Modules":{"{{{RangeModule}}}":[{"Track":"range","Option":"2.6"}],"{{{MovementModule}}}":[{"Track":"Destination","Option":"Pathfind"}]}}
		""";
	private const float HitboxRange = 1f;
	private const float MinimumRange = 1.1f;
	private const float MaximumRange = 30f;
	private const float RangeTolerance = 0.75f;
	private const float MotionDistance = 0.1f;
	private const long MotionSampleMs = 100;
	private const long MotionStaleMs = 500;

	private List<string> previousPresets = [];
	private bool previousForceDisabled;
	private bool previousAiEnabled;
	private bool rejectionLogged;
	private bool acquired;
	private float range;
	private long motionSampledAt;
	private Vector3 motionPosition;
	private bool moving;

	public string Name => "BossMod";

	public bool Enabled => BossMod.Enabled;

	public bool TryAcquire(float range)
	{
		if (!Enabled)
		{
			return false;
		}

		if (!ConfigurePreset(range)
			&& !(BossMod.Presets.Create(PresetDefinition, true) && ConfigurePreset(range)))
		{
			if (!rejectionLogged)
			{
				rejectionLogged = true;
				Service.PluginLog.Warning($"[ZodiacBuddy/IPC] BossMod rejected the {PresetName} movement preset.");
			}

			return false;
		}

		var forceDisabled = BossMod.Presets.GetForceDisabled();
		var presets = BossMod.Presets.GetActiveList() ?? [];
		if (!BossMod.Presets.SetActiveList([PresetName]))
		{
			return false;
		}

		presets.RemoveAll(static preset => preset == PresetName);
		previousPresets = presets;
		previousForceDisabled = forceDisabled;
		previousAiEnabled = BossMod.AI.IsEnabled() && TrySetAiEnabled(false);
		acquired = true;
		return true;
	}

	public bool TrySetRange(float range)
	{
		var onHitbox = range < MinimumRange;
		var option = onHitbox ? "OnHitbox" : MathF.Round(MathF.Min(range, MaximumRange), 1).ToString(CultureInfo.InvariantCulture);
		if (!BossMod.Presets.AddTransientStrategy(PresetName, RangeModule, "range", option))
		{
			return false;
		}

		this.range = onHitbox ? HitboxRange : range;
		return true;
	}

	public bool TrySetMovementPaused(bool paused)
		=> BossMod.Presets.AddTransientStrategy(PresetName, MovementModule, "Destination", paused ? "None" : "Pathfind");

	public void Release()
	{
		acquired = false;
		var active = BossMod.Presets.GetActiveList() ?? [];
		if (active.Count > 1)
		{
			BossMod.Presets.Deactivate(PresetName);
		}
		else if (active.Contains(PresetName))
		{
			if (previousForceDisabled)
			{
				BossMod.Presets.SetForceDisabled();
			}
			else if (previousPresets.Count == 0 || !BossMod.Presets.SetActiveList(previousPresets))
			{
				BossMod.Presets.ClearActive();
			}
		}

		BossMod.Presets.ClearTransientPresetStrategies(PresetName);
		if (previousAiEnabled)
		{
			TrySetAiEnabled(true);
			previousAiEnabled = false;
		}

		previousPresets = [];
		previousForceDisabled = false;
	}

	public bool TryGetNavigationState(out BossModNavigationState state)
	{
		state = default;
		if (!Enabled)
		{
			return false;
		}

		if (Player.Object is not { } player)
		{
			return true;
		}

		SampleMotion(player.Position);
		Vector3? destination = null;
		if (acquired && Svc.Targets.Target is { } target)
		{
			var x = target.Position.X - player.Position.X;
			var z = target.Position.Z - player.Position.Z;
			var reach = range + target.HitboxRadius + RangeTolerance;
			if ((x * x) + (z * z) > reach * reach)
			{
				destination = target.Position;
			}
		}

		state = new BossModNavigationState(moving || destination != null, moving, destination);
		return true;
	}

	public bool TryGenerateObstacleMap(Vector3 center, float radius)
		=> BossMod.ObstacleMap.Generate(center, radius, false);

	public bool TryGetObstacleMapStatus(out TaskStatus status)
	{
		status = Enabled ? BossMod.ObstacleMap.GetGenerationStatus() : TaskStatus.RanToCompletion;
		return Enabled;
	}

	public bool HasObstacleMap()
		=> BossMod.ObstacleMap.HasTempMap();

	public bool TryClearObstacleMap()
		=> BossMod.ObstacleMap.ClearTempMap();

	private bool ConfigurePreset(float range)
		=> TrySetRange(range) && TrySetMovementPaused(false);

	private static bool TrySetAiEnabled(bool enabled)
		=> BossMod.Configuration(["AIConfig", "Enabled", enabled ? "true" : "false"], false) is { Count: 0 };

	private void SampleMotion(Vector3 position)
	{
		var now = Environment.TickCount64;
		var elapsed = now - motionSampledAt;
		if (elapsed < MotionSampleMs)
		{
			return;
		}

		moving = elapsed <= MotionStaleMs && Vector3.DistanceSquared(position, motionPosition) >= MotionDistance * MotionDistance;
		motionPosition = position;
		motionSampledAt = now;
	}
}
