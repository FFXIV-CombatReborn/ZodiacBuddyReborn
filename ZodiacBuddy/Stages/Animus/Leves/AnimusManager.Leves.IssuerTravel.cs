using ECommons.DalamudServices;
using ECommons.GameHelpers;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Stages.Animus.Data;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	internal IReadOnlyList<LeveObjectiveDefinition> GetDebugLeveTargets()
		=> BraveBook.GetAllLeveTargets();
	internal bool StartDebugLeveTravel(uint leveId)
	{
		if (!BraveBook.TryGetLeveTarget(leveId, out var target))
		{
			return false;
		}

		Service.PluginLog.Verbose($"[ZodiacBuddy/LEVE] Debug travel selected LeveId={target.LeveId}, name='{target.Name}', issuer='{target.Issuer}'.");
		StartLeveTravel(target);
		return true;
	}
	private void StartLeveTravel(LeveObjectiveDefinition target)
	{
		ResetRunStateForNewCycle();

		if (Svc.ClientState.TerritoryType == target.ZoneId)
		{
			StartAutomationRun();
			_pathingContext = PathingContext.Leve;
			ResetTeleportCycleFlags();

			var issuer = FindLeveIssuer(target);
			var player = Player.Object;
			if (issuer != null && player != null)
			{
				var distance = Vector3.Distance(player.Position, issuer.Position);
				if (distance <= LeveInteractDistance)
				{
					Service.PluginLog.Verbose($"[ZodiacBuddy/LEVE] Already in {target.ZoneName} and {distance:F1}y from issuer '{issuer.Name.TextValue}'; skipping teleport and beginning local acquisition.");
					CompleteTravelNavigation();
					return;
				}

				if (distance <= LeveStartFlightDistance)
				{
					Service.PluginLog.Verbose($"[ZodiacBuddy/LEVE] Already in {target.ZoneName}; skipping teleport and ground-pathing {distance:F1}y directly to issuer '{issuer.Name.TextValue}'.");
					_automationRun.WaitForNavmeshReadiness(
						() => StartSimpleMove(issuer.Position, false, HandleTravelNavigationResult, NavigationPurpose.LeveMapFlagTravel, NavigationRestartPolicy.WalkAfterUnstuck),
						HandleTravelNavigationResult);
					return;
				}
			}

			Service.PluginLog.Verbose($"[ZodiacBuddy/LEVE] Already in {target.ZoneName}; skipping teleport and navigating locally to {GetLeveIssuerName(target.Issuer)}.");
			Service.GameGui.OpenMapWithMapLink(target.Position);
			EnqueueMountUp();
			return;
		}

		Service.GameGui.OpenMapWithMapLink(target.Position);
		StartAutomationRun();
		_pathingContext = PathingContext.Leve;
		ResetTeleportCycleFlags();
		if (!TryBeginTravelTeleport(target.Position, target.ZoneName, $"Leve: {target.Name}"))
		{
			CancelActiveRun();
		}
	}
}
