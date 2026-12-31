using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Utility;
using LuminaSupplemental.Excel.Model;
using LuminaSupplemental.Excel.Services;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Stages.Animus.Travel;

namespace ZodiacBuddy.Stages.Animus.Data;

internal sealed class MobSpawnResolver
{
	internal const float MinimumRelocationDistance = 12f;
	private const float CandidateMergeDistance = 4f;
	private const float ProjectionProbeY = 1024f;
	private const float FloorSearchHalfExtent = 6f;
	private const float ReachableSearchHalfExtent = 8f;
	private const float ReachableSearchHalfExtentY = 2048f;
	private const float MaximumProjectionDistance = 12f;
	private static readonly List<MobSpawnPosition> NoSpawns = [];
	private readonly Dictionary<(uint BNpcNameId, uint TerritoryTypeId), List<MobSpawnPosition>> spawnsByTarget = [];

	public MobSpawnResolver()
	{
		try
		{
			var spawns = CsvLoader.LoadResource<MobSpawnPosition>(
				CsvLoader.MobSpawnResourceName,
				true,
				out var failedLines,
				out var exceptions);

			foreach (var spawn in spawns)
			{
				if (spawn.BNpcNameId == 0 || spawn.TerritoryTypeId == 0)
				{
					continue;
				}

				var key = (spawn.BNpcNameId, spawn.TerritoryTypeId);
				if (!spawnsByTarget.TryGetValue(key, out var targetSpawns))
				{
					targetSpawns = [];
					spawnsByTarget[key] = targetSpawns;
				}

				targetSpawns.Add(spawn);
			}

			Service.PluginLog.Verbose($"[ZodiacBuddy/ENEMY] Loaded {spawns.Count} LuminaSupplemental mob spawns across {spawnsByTarget.Count} target/territory pairs.");
			if (failedLines.Count > 0 || exceptions.Count > 0)
			{
				Service.PluginLog.Warning($"[ZodiacBuddy/ENEMY] LuminaSupplemental mob-spawn load skipped {failedLines.Count} rows with {exceptions.Count} parse errors.");
			}
		}
		catch (Exception exception)
		{
			Service.PluginLog.Error(exception, "[ZodiacBuddy/ENEMY] Failed to load LuminaSupplemental mob spawns.");
		}
	}

	public MapLinkPayload? GetPreferredMapLink(EnemyObjectiveDefinition target)
	{
		Vector2? best = null;
		var bestDistance = float.MaxValue;
		foreach (var spawn in GetSpawns(target))
		{
			if (!TryGetMapCoordinates(target, spawn, out var mapPoint))
			{
				continue;
			}

			var distance = DistanceSquared(target.Position.XCoord, target.Position.YCoord, mapPoint.X, mapPoint.Y);
			if (best.HasValue && distance >= bestDistance)
			{
				continue;
			}

			best = mapPoint;
			bestDistance = distance;
		}

		return best is { } point ? CreateMapLink(target, point.X, point.Y) : null;
	}

	public bool TryResolvePreferredWorldDestination(
		EnemyObjectiveDefinition target,
		MapLinkPayload preferredMapLink,
		out Vector3 destination,
		out int candidateCount)
	{
		var candidates = ResolveCandidates(target);
		candidateCount = candidates.Count;
		Vector3 preferredPoint = new Vector3(preferredMapLink.RawX / 1000f, 0f, preferredMapLink.RawY / 1000f);
		return NavigationGeometry.TryGetNearestHorizontal(candidates, preferredPoint, out destination);
	}

	public bool TryResolveWorldDestination(
		EnemyObjectiveDefinition target,
		Vector3 origin,
		List<Vector3>? excludedDestinations,
		out Vector3 destination,
		out int candidateCount)
	{
		var candidates = ResolveCandidates(target);
		candidateCount = candidates.Count;
		if (excludedDestinations is { Count: > 0 })
		{
			candidates.RemoveAll(candidate => NavigationGeometry.HasHorizontalNeighbor(excludedDestinations, candidate, MinimumRelocationDistance));
		}

		return NavigationGeometry.TryGetNearestHorizontal(candidates, origin, out destination);
	}

	public bool TryResolveBookFallback(EnemyObjectiveDefinition target, out Vector3 destination)
	{
		destination = default;
		var mapLink = target.Position;
		Vector3 horizontalPoint = new Vector3(mapLink.RawX / 1000f, ProjectionProbeY, mapLink.RawY / 1000f);
		var meshPoint = ResolveReachableMeshPoint(horizontalPoint);
		if (!meshPoint.HasValue)
		{
			return false;
		}

		destination = meshPoint.Value;
		return true;
	}

	private List<Vector3> ResolveCandidates(EnemyObjectiveDefinition target)
	{
		List<Vector3> candidates = new List<Vector3>();
		foreach (var spawn in GetSpawns(target))
		{
			if (!TryGetMapCoordinates(target, spawn, out var mapPoint))
			{
				continue;
			}

			var mapLink = CreateMapLink(target, mapPoint.X, mapPoint.Y);
			Vector3 horizontalPoint = new Vector3(mapLink.RawX / 1000f, ProjectionProbeY, mapLink.RawY / 1000f);
			var meshPoint = ResolveReachableMeshPoint(horizontalPoint);
			if (!meshPoint.HasValue)
			{
				Service.PluginLog.Verbose($"[ZodiacBuddy/ENEMY] Rejected LuminaSupplemental spawn for objective {target.MonsterNoteTargetId} at map ({mapPoint.X:F1},{mapPoint.Y:F1}); no reachable navmesh geometry was found nearby.");
				continue;
			}

			NavigationGeometry.TryAddDistinctHorizontal(candidates, meshPoint.Value, CandidateMergeDistance);
		}

		return candidates;
	}

	private List<MobSpawnPosition> GetSpawns(EnemyObjectiveDefinition target)
		=> spawnsByTarget.TryGetValue((target.BNpcNameId, target.Position.TerritoryType.RowId), out var spawns)
			? spawns
			: NoSpawns;

	private static bool TryGetMapCoordinates(EnemyObjectiveDefinition target, MobSpawnPosition spawn, out Vector2 mapPoint)
	{
		var position = spawn.Position;
		if (IsMapCoordinate(position.X) && IsMapCoordinate(position.Y))
		{
			mapPoint = new Vector2(position.X, position.Y);
			return true;
		}

		if (!float.IsFinite(position.X) || !float.IsFinite(position.Z))
		{
			mapPoint = default;
			return false;
		}

		var map = target.Position.Map.Value;
		var mapX = MapUtil.ConvertWorldCoordXZToMapCoord(position.X, map.SizeFactor, map.OffsetX);
		var mapY = MapUtil.ConvertWorldCoordXZToMapCoord(position.Z, map.SizeFactor, map.OffsetY);
		mapPoint = new Vector2(mapX, mapY);
		return IsMapCoordinate(mapX) && IsMapCoordinate(mapY);
	}

	private static MapLinkPayload CreateMapLink(EnemyObjectiveDefinition target, float mapX, float mapY)
		=> new(target.Position.TerritoryType.RowId, target.Position.Map.RowId, mapX, mapY, 0f);

	private static Vector3? ResolveReachableMeshPoint(Vector3 horizontalPoint)
	{
		var resolved = NavigationGeometry.ProjectReachableGround(
			horizontalPoint,
			FloorSearchHalfExtent,
			horizontalPoint,
			ReachableSearchHalfExtent,
			ReachableSearchHalfExtentY,
			out var error,
			horizontalOrigin: horizontalPoint,
			maxHorizontalDistance: MaximumProjectionDistance);
		if (error != null)
		{
			Service.PluginLog.Verbose($"[ZodiacBuddy/ENEMY] Could not project a LuminaSupplemental mob spawn onto reachable navmesh: {error.Message}");
		}

		return resolved;
	}

	private static bool IsMapCoordinate(float coordinate)
		=> float.IsFinite(coordinate) && coordinate is >= 0f and <= 100f;

	private static float DistanceSquared(float x1, float y1, float x2, float y2)
	{
		var x = x1 - x2;
		var y = y1 - y2;
		return (x * x) + (y * y);
	}

}
