using ECommons.DalamudServices;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace ZodiacBuddy.Integrations.Pathfinding;

internal static class Navigation
{
	internal enum NavBackend
	{
		None,
		NavReborn,
		MappingTheRealm,
		VNavmesh,
	}

	private const long BackendCacheTtlMs = 1000;
	private static int _cachedBackend;
	private static int _cachedPreference;
	private static int _movingBackend;
	private static long _backendCacheTicks;

	internal static NavBackend ActiveBackend
	{
		get
		{
			var now = Environment.TickCount64;
			var preference = Service.Configuration?.NavigationPlugin ?? NavigationPlugin.Auto;
			var lastCheck = Volatile.Read(ref _backendCacheTicks);
			if (lastCheck != 0 && now - lastCheck < BackendCacheTtlMs && Volatile.Read(ref _cachedPreference) == (int)preference)
			{
				return (NavBackend)Volatile.Read(ref _cachedBackend);
			}

			var backend = Resolve(preference);
			Volatile.Write(ref _cachedBackend, (int)backend);
			Volatile.Write(ref _cachedPreference, (int)preference);
			Volatile.Write(ref _backendCacheTicks, now);
			StopReplacedBackend(backend);
			return backend;
		}
	}

	internal static bool Enabled
		=> ActiveBackend != NavBackend.None;

	internal static string ActivePluginName
		=> ActiveBackend switch
		{
			NavBackend.NavReborn => "NavReborn",
			NavBackend.MappingTheRealm => "MappingTheRealm",
			NavBackend.VNavmesh => "vnavmesh",
			_ => "None",
		};

	internal static bool IsAvailable(NavigationPlugin plugin)
		=> Resolve(plugin) != NavBackend.None;

	internal static bool IsReady()
		=> ActiveBackend switch
		{
			NavBackend.NavReborn => NavReborn.Mesh.IsReady(),
			NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsReady(),
			NavBackend.VNavmesh => VNavmesh.Nav.IsReady(),
			_ => false,
		};

	internal static float BuildProgress()
		=> ActiveBackend switch
		{
			NavBackend.NavReborn => NavReborn.Mesh.BuildProgress(),
			NavBackend.MappingTheRealm => MappingTheRealmNavigation.BuildProgress(),
			NavBackend.VNavmesh => VNavmesh.Nav.BuildProgress(),
			_ => -1f,
		};

	internal static Task<List<Vector3>> PathfindCancelable(Vector3 from, Vector3 to, bool fly, CancellationToken cancel)
		=> ActiveBackend switch
		{
			NavBackend.NavReborn => NavReborn.Pathfind.ComputeCancelable(from, to, fly, cancel),
			NavBackend.MappingTheRealm => MappingTheRealmNavigation.Pathfind(from, to, fly, cancel),
			NavBackend.VNavmesh => VNavmesh.Nav.PathfindCancelable(from, to, fly, cancel),
			_ => null,
		} ?? Task.FromResult(new List<Vector3>());

	internal static Task<List<Vector3>> PathfindNearCancelable(Vector3 from, Vector3 to, bool fly, CancellationToken cancel)
		=> ActiveBackend == NavBackend.MappingTheRealm
			? MappingTheRealmNavigation.PathfindNear(from, to, fly, cancel)
			: PathfindCancelable(from, to, fly, cancel);

	internal static bool PathfindInProgress()
		=> ActiveBackend switch
		{
			NavBackend.NavReborn => NavReborn.Pathfind.IsInProgress(),
			NavBackend.MappingTheRealm => MappingTheRealm.IsPathfinding(),
			NavBackend.VNavmesh => VNavmesh.Nav.PathfindInProgress(),
			_ => false,
		};

	private static NavBackend Resolve(NavigationPlugin preference)
		=> preference switch
		{
			NavigationPlugin.NavReborn => NavReborn.Enabled ? NavBackend.NavReborn : NavBackend.None,
			NavigationPlugin.MappingTheRealm => MappingTheRealm.Enabled ? NavBackend.MappingTheRealm : NavBackend.None,
			NavigationPlugin.VNavmesh => VNavmesh.Enabled ? NavBackend.VNavmesh : NavBackend.None,
			_ => NavReborn.Enabled ? NavBackend.NavReborn
				: MappingTheRealm.Enabled ? NavBackend.MappingTheRealm
				: VNavmesh.Enabled ? NavBackend.VNavmesh
				: NavBackend.None,
		};

	private static void StopReplacedBackend(NavBackend backend)
	{
		var moving = Volatile.Read(ref _movingBackend);
		if (moving != (int)NavBackend.None
			&& moving != (int)backend
			&& Interlocked.CompareExchange(ref _movingBackend, (int)NavBackend.None, moving) == moving)
		{
			_ = Svc.Framework.RunOnFrameworkThread(() => StopBackend((NavBackend)moving));
		}
	}

	private static void StopBackend(NavBackend backend)
	{
		switch (backend)
		{
			case NavBackend.NavReborn when NavReborn.Enabled:
			NavReborn.Move.Stop();
			break;
			case NavBackend.MappingTheRealm when MappingTheRealm.Enabled:
			MappingTheRealmNavigation.Stop();
			break;
			case NavBackend.VNavmesh when VNavmesh.Enabled:
			VNavmesh.Path.Stop();
			break;
		}
	}

	internal static class Query
	{
		internal static class Mesh
		{
			internal static Vector3? NearestPointReachable(Vector3 point, float halfExtentXZ, float halfExtentY)
				=> ActiveBackend switch
				{
					NavBackend.NavReborn => NavReborn.Query.Mesh.FindNearestPoint(point, halfExtentXZ, halfExtentY, false),
					NavBackend.MappingTheRealm => MappingTheRealmNavigation.NearestPointReachable(point, halfExtentXZ, halfExtentY),
					NavBackend.VNavmesh => VNavmesh.Query.Mesh.NearestPointReachable(point, halfExtentXZ, halfExtentY),
					_ => null,
				};

			internal static Vector3? PointOnFloor(Vector3 point, bool allowUnreachable, float halfExtentXZ)
				=> ActiveBackend switch
				{
					NavBackend.NavReborn => NavReborn.Query.Mesh.FindPointOnFloor(point, halfExtentXZ, allowUnreachable),
					NavBackend.MappingTheRealm => MappingTheRealm.GetFloor(point, allowUnreachable, halfExtentXZ),
					NavBackend.VNavmesh => VNavmesh.Query.Mesh.PointOnFloor(point, allowUnreachable, halfExtentXZ),
					_ => null,
				};

			internal static Vector3? FlagToPoint()
				=> ActiveBackend switch
				{
					NavBackend.NavReborn => NavReborn.Query.Mesh.FindMapFlagPoint(),
					NavBackend.MappingTheRealm => MappingTheRealm.GetMapFlagPosition(),
					NavBackend.VNavmesh => VNavmesh.Query.Mesh.FlagToPoint(),
					_ => null,
				};
		}
	}

	internal static class Path
	{
		internal static void MoveTo(List<Vector3> waypoints, bool fly)
		{
			var backend = ActiveBackend;
			Volatile.Write(ref _movingBackend, (int)backend);
			switch (backend)
			{
				case NavBackend.NavReborn:
				NavReborn.Move.FollowWaypoints(waypoints, fly);
				break;
				case NavBackend.MappingTheRealm:
				MappingTheRealmNavigation.MoveAlong(waypoints, fly);
				break;
				case NavBackend.VNavmesh:
				VNavmesh.Path.MoveTo(waypoints, fly);
				break;
			}
		}

		internal static void Stop()
		{
			var backend = ActiveBackend;
			Volatile.Write(ref _movingBackend, (int)NavBackend.None);
			StopBackend(backend);
		}

		internal static bool IsRunning()
			=> ActiveBackend switch
			{
				NavBackend.NavReborn => NavReborn.Move.IsFollowing(),
				NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsRunning(),
				NavBackend.VNavmesh => VNavmesh.Path.IsRunning(),
				_ => false,
			};

		internal static bool IsPlanning()
			=> ActiveBackend == NavBackend.MappingTheRealm && MappingTheRealmNavigation.IsPlanning();

		internal static int NumWaypoints()
			=> ActiveBackend switch
			{
				NavBackend.NavReborn => NavReborn.Move.WaypointCount(),
				NavBackend.MappingTheRealm => MappingTheRealmNavigation.NumWaypoints(),
				NavBackend.VNavmesh => VNavmesh.Path.NumWaypoints(),
				_ => 0,
			};
	}

	internal static class SimpleMove
	{
		internal static bool PathfindInProgress()
			=> ActiveBackend switch
			{
				NavBackend.NavReborn => NavReborn.Move.IsPathfinding(),
				NavBackend.MappingTheRealm => MappingTheRealmNavigation.IsPlanning(),
				NavBackend.VNavmesh => VNavmesh.SimpleMove.PathfindInProgress(),
				_ => false,
			};
	}
}
