using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private const int TravelTeleportRetrySeconds = 5;
	private const int TravelTeleportPostCastGraceSeconds = 5;
	private const int TravelTeleportMaxAttempts = 3;
	private const int TravelTeleportArrivalTimeoutSeconds = 75;
	private DateTime _travelNextTeleportRetryAt = DateTime.MinValue;
	private DateTime _travelTeleportCastEndedAt = DateTime.MinValue;
	private DateTime _travelTeleportDeadline = DateTime.MinValue;
	private bool _travelTeleportCastObserved;
	private uint _travelTeleportAetheryteId;
	private uint _travelTeleportTerritoryId;
	private string _travelTeleportZoneName = string.Empty;
	private string _travelTeleportObjective = string.Empty;
	private int _travelTeleportAttempts;
	private bool _teleportAggroCleanupActive;
	private PathingContext _teleportAggroCleanupContext = PathingContext.None;
	private static Dictionary<uint, (int X, int Y)>? _aetheryteMapMarkers;

	private static Dictionary<uint, (int X, int Y)> GetAetheryteMapMarkers()
	{
		if (_aetheryteMapMarkers != null)
		{
			return _aetheryteMapMarkers;
		}

		Dictionary<uint, (int X, int Y)> result = new Dictionary<uint, (int X, int Y)>();
		foreach (var markers in Service.DataManager.GetSubrowExcelSheet<MapMarker>())
		{
			foreach (var marker in markers)
			{
				if (marker.DataType == 3 && marker.RowId != 0)
				{
					result.TryAdd(marker.DataKey.RowId, (marker.X, marker.Y));
				}
			}
		}

		return _aetheryteMapMarkers = result;
	}

	private static uint GetNearestAetheryte(MapLinkPayload mapLink)
	{
		var closestAetheryteId = 0u;
		var closestDistance = double.MaxValue;

		static float ConvertRawPositionToMapCoordinate(int pos, float scale)
		{
			var c = scale / 100.0f;
			var scaledPos = pos * c / 1000.0f;

			return (41.0f / c * ((scaledPos + 1024.0f) / 2048.0f)) + 1.0f;
		}

		var aetherytes = Service.DataManager.GetExcelSheet<Aetheryte>();
		var mapMarkers = GetAetheryteMapMarkers();
		HashSet<uint> attunedAetherytes = [];
		foreach (var attuned in Svc.AetheryteList)
		{
			attunedAetherytes.Add(attuned.AetheryteId);
		}

		foreach (var aetheryte in aetherytes)
		{
			if (!aetheryte.IsAetheryte)
			{
				continue;
			}

			if (aetheryte.Territory.RowId != mapLink.TerritoryType.RowId)
			{
				continue;
			}

			if (attunedAetherytes.Count > 0 && !attunedAetherytes.Contains(aetheryte.RowId))
			{
				continue;
			}

			var map = aetheryte.Map.Value;
			var scale = map.SizeFactor;

			if (!mapMarkers.TryGetValue(aetheryte.RowId, out var mapMarker))
			{
				Service.PluginLog.Verbose($"[ZodiacBuddy/NAV] Aetheryte {aetheryte.RowId} in {map.PlaceName.Value.Name.ExtractText()} has no map marker; skipping it.");
				continue;
			}

			var aetherX = ConvertRawPositionToMapCoordinate(mapMarker.X, scale);
			var aetherY = ConvertRawPositionToMapCoordinate(mapMarker.Y, scale);

			var distance = Math.Pow(aetherX - mapLink.XCoord, 2) + Math.Pow(aetherY - mapLink.YCoord, 2);
			if (distance < closestDistance)
			{
				closestDistance = distance;
				closestAetheryteId = aetheryte.RowId;
			}
		}
		return closestAetheryteId;
	}
	private void StartTeleportWaiter()
	{
		_teleportWaitRunId = _automationRun.ActiveRunId;
		if (_teleportWaitRunId == 0)
		{
			return;
		}

		_teleportWaiterActive = true;
		Svc.Framework.Update -= WaitForBetweenAreasAndExecute;
		Svc.Framework.Update += WaitForBetweenAreasAndExecute;
	}
	private void StopTeleportWaiter()
	{
		StopTeleportAggroCleanup("teleport waiter stopped");
		_teleportWaiterActive = false;
		_teleportWaitRunId = 0;
		Svc.Framework.Update -= WaitForBetweenAreasAndExecute;
	}
	private void ResetTeleportCycleFlags()
	{
		StopTeleportAggroCleanup("teleport cycle reset");
		_enteredBetweenAreas = false;
		_mountTasksQueued = false;
		_teleportWaiterActive = false;
		_travelNextTeleportRetryAt = DateTime.MinValue;
		_travelTeleportCastEndedAt = DateTime.MinValue;
		_travelTeleportDeadline = DateTime.MinValue;
		_travelTeleportCastObserved = false;
		_travelTeleportAetheryteId = 0;
		_travelTeleportTerritoryId = 0;
		_travelTeleportZoneName = string.Empty;
		_travelTeleportObjective = string.Empty;
		_travelTeleportAttempts = 0;
	}
	private unsafe void Teleport(uint aetheryteId)
	{
		if (Player.Object == null)
		{
			return;
		}

		if (Service.Configuration.DisableTeleport)
		{
			return;
		}

		Telepo.Instance()->Teleport(aetheryteId, 0);
	}
	private bool TryBeginTravelTeleport(MapLinkPayload destination, string zoneName, string objective)
	{
		var teleportDisabled = Service.Configuration.DisableTeleport;
		var aetheryteId = teleportDisabled ? 0u : GetNearestAetheryte(destination);
		if (!teleportDisabled && aetheryteId == 0)
		{
			var message = $"No attuned aetheryte was found in {zoneName} for {objective}.";
			Service.PluginLog.Warning($"{GetTeleportLogPrefix()} {message}");
			ZodiacBuddyPlugin.PrintError(message);
			return false;
		}

		_travelTeleportAetheryteId = aetheryteId;
		_travelTeleportTerritoryId = destination.TerritoryType.RowId;
		_travelTeleportZoneName = zoneName;
		_travelTeleportObjective = objective;
		_travelTeleportAttempts = teleportDisabled ? 0 : 1;
		_travelNextTeleportRetryAt = DateTime.Now.AddSeconds(TravelTeleportRetrySeconds);
		_travelTeleportDeadline = DateTime.Now.AddSeconds(TravelTeleportArrivalTimeoutSeconds);
		_travelTeleportCastObserved = false;
		_travelTeleportCastEndedAt = DateTime.MinValue;
		if (teleportDisabled)
		{
			Service.Plugin.PrintMessage($"Teleport is disabled. Travel to {zoneName} within {TravelTeleportArrivalTimeoutSeconds}s to continue with {objective}.");
		}
		else
		{
			Teleport(aetheryteId);
			Service.PluginLog.Verbose($"{GetTeleportLogPrefix()} Teleporting via aetheryte {aetheryteId} attempt=1/{TravelTeleportMaxAttempts}.");
			Service.Plugin.PrintStepProgress($"Teleporting to {zoneName} for {objective}.");
		}

		StartTeleportWaiter();
		return true;
	}
	private void TickTravelTeleportRetry()
	{
		if (_pathingContext is not (PathingContext.Enemy or PathingContext.Leve) || _enteredBetweenAreas)
		{
			return;
		}

		if (TickTeleportAggroCleanup())
		{
			_travelTeleportDeadline = DateTime.Now.AddSeconds(TravelTeleportArrivalTimeoutSeconds);
			return;
		}

		var teleportCasting = Svc.Condition[ConditionFlag.Casting] || Svc.Condition[ConditionFlag.Casting87];
		if (teleportCasting)
		{
			if (!_travelTeleportCastObserved)
			{
				Service.PluginLog.Verbose($"{GetTeleportLogPrefix()} Teleport cast observed attempt={_travelTeleportAttempts}/{TravelTeleportMaxAttempts}; suppressing retry while the accepted teleport resolves.");
			}

			_travelTeleportCastObserved = true;
			_travelTeleportCastEndedAt = DateTime.MinValue;
		}
		else if (_travelTeleportCastObserved && _travelTeleportCastEndedAt == DateTime.MinValue)
		{
			_travelTeleportCastEndedAt = DateTime.Now;
			_travelNextTeleportRetryAt = _travelTeleportCastEndedAt.AddSeconds(TravelTeleportPostCastGraceSeconds);
			Service.PluginLog.Verbose($"{GetTeleportLogPrefix()} Teleport cast ended attempt={_travelTeleportAttempts}/{TravelTeleportMaxAttempts}; waiting {TravelTeleportPostCastGraceSeconds}s for the zone transition before allowing another request.");
		}

		if (_travelTeleportAetheryteId == 0
			|| _travelTeleportAttempts >= TravelTeleportMaxAttempts
			|| DateTime.Now < _travelNextTeleportRetryAt
			|| Svc.Condition[ConditionFlag.BetweenAreas]
			|| Svc.Condition[ConditionFlag.BetweenAreas51]
			|| Svc.Condition[ConditionFlag.Mounted]
			|| !GenericHelpers.IsScreenReady()
			|| !CanAct)
		{
			return;
		}

		var previousCastObserved = _travelTeleportCastObserved;
		var previousCastEndedAt = _travelTeleportCastEndedAt;
		_travelTeleportAttempts++;
		_travelNextTeleportRetryAt = DateTime.Now.AddSeconds(TravelTeleportRetrySeconds);
		_travelTeleportCastObserved = false;
		_travelTeleportCastEndedAt = DateTime.MinValue;
		Teleport(_travelTeleportAetheryteId);
		var reason = previousCastObserved && previousCastEndedAt != DateTime.MinValue
			? $"prior cast completed {(DateTime.Now - previousCastEndedAt).TotalSeconds:F1}s ago without a zone transition"
			: "no teleport cast or zone transition was observed";
		Service.PluginLog.Verbose($"{GetTeleportLogPrefix()} Retrying teleport via aetheryte {_travelTeleportAetheryteId} attempt={_travelTeleportAttempts}/{TravelTeleportMaxAttempts}; reason={reason}.");
	}
	private bool TickTeleportAggroCleanup()
	{
		if (!Svc.Condition[ConditionFlag.InCombat])
		{
			if (_teleportAggroCleanupActive)
			{
				StopTeleportAggroCleanup("combat cleared");
			}

			return false;
		}

		if (!_teleportAggroCleanupActive)
		{
			_teleportAggroCleanupActive = true;
			_teleportAggroCleanupContext = _pathingContext;
			Service.PluginLog.Verbose($"{GetTeleportLogPrefix(_teleportAggroCleanupContext)} Teleport is blocked or interrupted by combat; clearing the new attacker before retrying teleport.");
		}

		TargetingHelper.PromoteAggroingEnemy();
		StartTeleportAggroCleanupRotation(_teleportAggroCleanupContext);
		return true;
	}
	private void StopTeleportAggroCleanup(string reason)
	{
		if (!_teleportAggroCleanupActive)
		{
			return;
		}

		var context = _teleportAggroCleanupContext;
		_teleportAggroCleanupActive = false;
		_teleportAggroCleanupContext = PathingContext.None;
		StopTeleportAggroCleanupRotation(context);
		var suffix = reason == "combat cleared" ? "; resuming the teleport lifecycle." : ".";
		Service.PluginLog.Verbose($"{GetTeleportLogPrefix(context)} Teleport-interrupt aggro cleanup ended because {reason}{suffix}");
	}
	private void StartTeleportAggroCleanupRotation(PathingContext context)
	{
		switch (context)
		{
			case PathingContext.Enemy:
			_enemyAutomation.StartTeleportAggroCleanupRotation();
			break;
			case PathingContext.Fate:
			StartFateRotation();
			break;
			case PathingContext.Leve:
			StartLeveRotation();
			break;
		}
	}
	private void StopTeleportAggroCleanupRotation(PathingContext context)
	{
		switch (context)
		{
			case PathingContext.Enemy:
			_enemyAutomation.StopTeleportAggroCleanupRotation();
			break;
			case PathingContext.Fate:
			RequestFateRotationStop("teleport-interrupt aggro cleared");
			break;
			case PathingContext.Leve:
			StopLeveRotation("teleport-interrupt aggro cleared");
			break;
		}
	}
	private string GetTeleportLogPrefix()
		=> GetTeleportLogPrefix(_pathingContext);
	private static string GetTeleportLogPrefix(PathingContext context)
		=> context switch
		{
			PathingContext.Enemy => "[ZodiacBuddy/ENEMY]",
			PathingContext.Fate => "[ZodiacBuddy/FATE]",
			PathingContext.Leve => "[ZodiacBuddy/LEVE]",
			_ => "[ZodiacBuddy/NAV]",
		};
	internal void WaitForBetweenAreasAndExecute(IFramework framework)
	{
		if (!_automationRun.IsActive(_teleportWaitRunId))
		{
			StopTeleportWaiter();
			return;
		}
		if (!Service.Configuration.IsAtmaManagerEnabled || !_teleportWaiterActive)
		{
			return;
		}

		if (Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
		{
			_enteredBetweenAreas = true;
			return;
		}

		if (!GenericHelpers.IsScreenReady())
		{
			return;
		}

		if (Service.ClientState.TerritoryType != _travelTeleportTerritoryId)
		{
			if (_enteredBetweenAreas)
			{
				_enteredBetweenAreas = false;
				_travelTeleportCastObserved = false;
				_travelTeleportCastEndedAt = DateTime.MinValue;
				_travelNextTeleportRetryAt = DateTime.Now.AddSeconds(TravelTeleportRetrySeconds);
				_travelTeleportDeadline = DateTime.Now.AddSeconds(TravelTeleportArrivalTimeoutSeconds);
				Service.PluginLog.Verbose($"{GetTeleportLogPrefix()} Zone change ended in territory {Service.ClientState.TerritoryType} instead of {_travelTeleportTerritoryId}; still waiting for {_travelTeleportZoneName}.");
			}

			TickTravelTeleportRetry();
			if (DateTime.Now >= _travelTeleportDeadline)
			{
				FailTravelTeleport();
			}

			return;
		}

		if (_mountTasksQueued)
		{
			return;
		}

		_mountTasksQueued = true;

		EnqueueMountUp();
		StopTeleportWaiter();
	}
	private void FailTravelTeleport()
	{
		var context = _pathingContext;
		var message = $"Timed out waiting to arrive in {_travelTeleportZoneName} for {_travelTeleportObjective}.";
		Service.PluginLog.Warning($"{GetTeleportLogPrefix()} {message} attempts={_travelTeleportAttempts}/{TravelTeleportMaxAttempts} currentTerritory={Service.ClientState.TerritoryType} canAct={CanAct} inCombat={Svc.Condition[ConditionFlag.InCombat]}");
		if (context == PathingContext.Leve)
		{
			FailLeveAutomation(message);
			StopTeleportWaiter();
			return;
		}

		CancelActiveRun();
		_enemyAutomationFailed = true;
		ZodiacBuddyPlugin.PrintError(message);
	}
	private void EnqueueMountUp()
		=> _automationRun.WaitForNavmeshReadiness(
			EnqueueMountUpWhenReady,
			HandleTravelNavigationResult);
	private unsafe void EnqueueMountUpWhenReady()
	{
		_automationRun.Enqueue(() =>
		{
			if (Svc.Condition[ConditionFlag.Mounted])
			{
				return true;
			}
			if (_advancedUnstuck.IsRunning)
			{
				Service.PluginLog.Verbose("[ZodiacBuddy/NAV] Skipping wait for mounted because AdvancedUnstuck active.");
				return true;
			}
			if (!CanAct || !EzThrottler.Throttle("ZBR_TravelMountRetry", 1000))
			{
				return false;
			}

			var am = ActionManager.Instance();
			const uint rouletteId = 9;
			if (am->GetActionStatus(ActionType.GeneralAction, rouletteId) == 0)
			{
				var accepted = am->UseAction(ActionType.GeneralAction, rouletteId);
				Service.PluginLog.Verbose($"[ZodiacBuddy/NAV] Mount roulette request accepted={accepted}.");
			}
			return false;
		}, "Mount for travel");
		_automationRun.Enqueue(() =>
		{
			var mounted = Svc.Condition[ConditionFlag.Mounted];
			if (!mounted)
			{
				Service.PluginLog.Verbose("[ZodiacBuddy/NAV] Mount was unavailable; using ground travel.");
			}

			TryStartMapFlagNavigation(mounted, HandleTravelNavigationResult);
			_enteredBetweenAreas = false;
			_teleportWaiterActive = false;
			_mountTasksQueued = false;
			return true;
		});
	}
}
