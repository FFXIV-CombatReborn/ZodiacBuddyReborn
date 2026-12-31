using Dalamud.Game.ClientState.Conditions;
using ECommons.DalamudServices;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace ZodiacBuddy.Integrations.Pathfinding;

internal static class MappingTheRealmNavigation
{
	private const float LandingProbeHeight = 2f;
	private const float LandingProbeExtent = 0.25f;
	private const float MaxLandingDistance = 2.75f;
	private const float ReachableProbeHeight = 0.5f;
	private const int LandingAttemptTimeoutMs = 1000;
	private const int LandingSearchTimeoutMs = 6000;

	private static readonly float[] LandingRadii = [2f, 1f];
	private static readonly float[] LandingTurns = [0f, 0.5f, 0.25f, 0.75f, 0.125f, 0.625f, 0.875f, 0.375f];

	private sealed record Route(int WaypointCount, bool Planned);

	private static Route? _route;
	private static Vector3[] _lastGroundPath = [];

	internal static bool IsReady()
	{
		if (!MappingTheRealm.IsReady())
		{
			return false;
		}

		var status = MappingTheRealm.GetMeshStatus();
		return status.GroundReady || (!status.IsBuilding && (status.FlightReady || status.Progress >= 1f));
	}

	internal static float BuildProgress()
	{
		var status = MappingTheRealm.GetMeshStatus();
		return status.IsBuilding ? status.Progress : -1f;
	}

	internal static Vector3? NearestPointReachable(Vector3 point, float halfExtentXZ, float halfExtentY)
	{
		if (MappingTheRealm.GetNearestPointOnMesh(point, halfExtentXZ, halfExtentY) is not { } nearest)
		{
			return null;
		}

		if (MappingTheRealm.GetMeshStatus().FlightReady)
		{
			return nearest;
		}

		if (MappingTheRealm.GetFloor(nearest with { Y = nearest.Y + ReachableProbeHeight }, false, LandingProbeExtent) is { } reachable
			&& MathF.Abs(reachable.Y - nearest.Y) <= ReachableProbeHeight)
		{
			return reachable;
		}

		return MappingTheRealm.GetFloor(point with { Y = point.Y + halfExtentY }, false, halfExtentXZ) is { } floor
			&& MathF.Abs(floor.Y - point.Y) <= halfExtentY
				? floor
				: null;
	}

	internal static async Task<List<Vector3>> Pathfind(Vector3 from, Vector3 to, bool fly, CancellationToken token)
	{
		if (MappingTheRealm.CalculatePath(from, to, fly, token) is not { } request)
		{
			return [];
		}

		var path = await request.ConfigureAwait(false);
		if (path.Length == 1)
		{
			path = [from, path[0]];
		}

		if (!fly)
		{
			Volatile.Write(ref _lastGroundPath, path);
		}

		return [.. path];
	}

	internal static async Task<List<Vector3>> PathfindNear(Vector3 from, Vector3 to, bool fly, CancellationToken token)
	{
		var path = await Pathfind(from, to, fly, token).ConfigureAwait(false);
		if (path.Count > 0 || !fly)
		{
			return path;
		}

		var deadline = Environment.TickCount64 + LandingSearchTimeoutMs;
		var heading = MathF.Atan2(from.Z - to.Z, from.X - to.X);
		foreach (var radius in LandingRadii)
		{
			foreach (var turn in LandingTurns)
			{
				token.ThrowIfCancellationRequested();
				if (Environment.TickCount64 >= deadline)
				{
					return [];
				}

				var candidate = await Svc.Framework.RunOnFrameworkThread(() => FindLanding(to, radius, heading + (turn * MathF.Tau))).ConfigureAwait(false);
				if (candidate is not { } landing)
				{
					continue;
				}

				path = await TryFlyTo(from, landing, token).ConfigureAwait(false);
				if (path.Count > 0)
				{
					Service.PluginLog.Verbose($"[ZodiacBuddy/NAV] MappingTheRealm can't land at {to}; landing at {landing} instead.");
					return path;
				}
			}
		}

		return [];
	}

	internal static bool IsRunning()
		=> Volatile.Read(ref _route) != null;

	internal static bool IsPlanning()
		=> Volatile.Read(ref _route) is { Planned: true } && !MappingTheRealm.IsMoving();

	internal static int NumWaypoints()
		=> Volatile.Read(ref _route)?.WaypointCount ?? 0;

	internal static void MoveAlong(List<Vector3> waypoints, bool fly)
	{
		if (waypoints.Count == 0)
		{
			Stop();
			return;
		}

		Vector3[] points = [.. waypoints];
		if (!fly && ShouldReplanWithJumps(points))
		{
			Start(new Route(points.Length, true), () => MappingTheRealm.MoveTo(points[^1], false));
			return;
		}

		Start(new Route(points.Length, false), () => MappingTheRealm.MoveAlongPath(points, fly));
	}

	internal static void Stop()
	{
		Volatile.Write(ref _route, null);
		MappingTheRealm.Stop();
	}

	private static Vector3? FindLanding(Vector3 to, float radius, float angle)
	{
		var (sin, cos) = MathF.SinCos(angle);
		var probe = to + new Vector3(cos * radius, LandingProbeHeight, sin * radius);
		return MappingTheRealm.GetFloor(probe, false, LandingProbeExtent) is { } floor
			&& Vector3.DistanceSquared(floor, to) <= MaxLandingDistance * MaxLandingDistance
				? floor
				: null;
	}

	private static async Task<List<Vector3>> TryFlyTo(Vector3 from, Vector3 landing, CancellationToken token)
	{
		using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
		attempt.CancelAfter(LandingAttemptTimeoutMs);
		try
		{
			return await Pathfind(from, landing, true, attempt.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!token.IsCancellationRequested)
		{
			return [];
		}
	}

	private static void Start(Route route, Func<Task?> begin)
	{
		Volatile.Write(ref _route, route);
		_ = Svc.Framework.Run(() => RunAsync(route, begin));
	}

	private static async Task RunAsync(Route route, Func<Task?> begin)
	{
		try
		{
			if (Volatile.Read(ref _route) != route)
			{
				return;
			}

			if (MappingTheRealm.StopAsync() is { } stopping)
			{
				await stopping;
			}

			if (Volatile.Read(ref _route) == route && begin() is { } movement)
			{
				await movement;
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception exception)
		{
			if (Volatile.Read(ref _route) == route)
			{
				Service.PluginLog.Warning($"[ZodiacBuddy/NAV] MappingTheRealm movement ended early: {exception.Message}");
			}
		}
		finally
		{
			Interlocked.CompareExchange(ref _route, null, route);
		}
	}

	private static bool ShouldReplanWithJumps(Vector3[] waypoints)
		=> !Svc.Condition[ConditionFlag.InFlight]
			&& !Svc.Condition[ConditionFlag.Diving]
			&& Volatile.Read(ref _lastGroundPath).AsSpan().EndsWith(waypoints)
			&& MappingTheRealm.GetJumpsEnabled();
}
