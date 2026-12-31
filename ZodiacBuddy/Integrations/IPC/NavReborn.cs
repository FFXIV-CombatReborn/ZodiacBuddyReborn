using ECommons.EzIpcManager;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class NavReborn
{
	internal static bool Enabled
		=> IPCSubscriber.IsReady("NavReborn");

	internal static class Mesh
	{
		static Mesh()
		{
			EzIPC.Init(typeof(Mesh), "NavReborn", SafeWrapper.IPCException);
			Debug.Assert(IsReady != null);
			Debug.Assert(BuildProgress != null);
		}

		[EzIPC("NavReborn.Mesh.IsReady", applyPrefix: false)]
		internal static readonly Func<bool> IsReady;

		[EzIPC("NavReborn.Mesh.BuildProgress", applyPrefix: false)]
		internal static readonly Func<float> BuildProgress;
	}

	internal static class Pathfind
	{
		static Pathfind()
		{
			EzIPC.Init(typeof(Pathfind), "NavReborn", SafeWrapper.IPCException);
			Debug.Assert(ComputeCancelable != null);
			Debug.Assert(IsInProgress != null);
		}

		[EzIPC("NavReborn.Pathfind.ComputeCancelable", applyPrefix: false)]
		internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>?> ComputeCancelable;

		[EzIPC("NavReborn.Pathfind.IsInProgress", applyPrefix: false)]
		internal static readonly Func<bool> IsInProgress;
	}

	internal static class Query
	{
		internal static class Mesh
		{
			static Mesh()
			{
				EzIPC.Init(typeof(Mesh), "NavReborn", SafeWrapper.IPCException);
				Debug.Assert(FindNearestPoint != null);
				Debug.Assert(FindPointOnFloor != null);
				Debug.Assert(FindMapFlagPoint != null);
			}

			[EzIPC("NavReborn.Query.Mesh.FindNearestPoint", applyPrefix: false)]
			internal static readonly Func<Vector3, float, float, bool, Vector3?> FindNearestPoint;

			[EzIPC("NavReborn.Query.Mesh.FindPointOnFloor", applyPrefix: false)]
			internal static readonly Func<Vector3, float, bool, Vector3?> FindPointOnFloor;

			[EzIPC("NavReborn.Query.Mesh.FindMapFlagPoint", applyPrefix: false)]
			internal static readonly Func<Vector3?> FindMapFlagPoint;
		}
	}

	internal static class Move
	{
		static Move()
		{
			EzIPC.Init(typeof(Move), "NavReborn", SafeWrapper.IPCException);
			Debug.Assert(FollowWaypoints != null);
			Debug.Assert(Stop != null);
			Debug.Assert(IsFollowing != null);
			Debug.Assert(IsPathfinding != null);
			Debug.Assert(WaypointCount != null);
		}

		[EzIPC("NavReborn.Move.FollowWaypoints", applyPrefix: false)]
		internal static readonly Action<List<Vector3>, bool> FollowWaypoints;

		[EzIPC("NavReborn.Move.Stop", applyPrefix: false)]
		internal static readonly Action Stop;

		[EzIPC("NavReborn.Move.IsFollowing", applyPrefix: false)]
		internal static readonly Func<bool> IsFollowing;

		[EzIPC("NavReborn.Move.IsPathfinding", applyPrefix: false)]
		internal static readonly Func<bool> IsPathfinding;

		[EzIPC("NavReborn.Move.WaypointCount", applyPrefix: false)]
		internal static readonly Func<int> WaypointCount;
	}
}
