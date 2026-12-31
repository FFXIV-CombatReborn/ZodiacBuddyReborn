using ECommons.EzIpcManager;
using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class MappingTheRealm
{
	static MappingTheRealm()
	{
		EzIPC.Init(typeof(MappingTheRealm), "MappingTheRealm", SafeWrapper.IPCException);
		Debug.Assert(IsReady != null);
		Debug.Assert(IsMoving != null);
		Debug.Assert(IsPathfinding != null);
		Debug.Assert(GetMeshStatus != null);
		Debug.Assert(GetJumpsEnabled != null);
		Debug.Assert(GetMapFlagPosition != null);
		Debug.Assert(GetNearestPointOnMesh != null);
		Debug.Assert(GetFloor != null);
		Debug.Assert(CalculatePath != null);
		Debug.Assert(MoveTo != null);
		Debug.Assert(MoveAlongPath != null);
		Debug.Assert(StopAsync != null);
		Debug.Assert(Stop != null);
	}

	internal static bool Enabled
		=> IPCSubscriber.IsReady("MappingTheRealm");

	[EzIPC("MappingTheRealm.IsReady", applyPrefix: false)]
	internal static readonly Func<bool> IsReady;

	[EzIPC("MappingTheRealm.IsMoving", applyPrefix: false)]
	internal static readonly Func<bool> IsMoving;

	[EzIPC("MappingTheRealm.IsPathfinding", applyPrefix: false)]
	internal static readonly Func<bool> IsPathfinding;

	[EzIPC("MappingTheRealm.GetMeshStatus", applyPrefix: false)]
	internal static readonly Func<(uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress)> GetMeshStatus;

	[EzIPC("MappingTheRealm.GetJumpsEnabled", applyPrefix: false)]
	internal static readonly Func<bool> GetJumpsEnabled;

	[EzIPC("MappingTheRealm.GetMapFlagPosition", applyPrefix: false)]
	internal static readonly Func<Vector3?> GetMapFlagPosition;

	[EzIPC("MappingTheRealm.GetNearestPointOnMesh", applyPrefix: false)]
	internal static readonly Func<Vector3, float, float, Vector3?> GetNearestPointOnMesh;

	[EzIPC("MappingTheRealm.GetFloor", applyPrefix: false)]
	internal static readonly Func<Vector3, bool, float, Vector3?> GetFloor;

	[EzIPC("MappingTheRealm.CalculatePath", applyPrefix: false)]
	internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>?> CalculatePath;

	[EzIPC("MappingTheRealm.MoveTo", applyPrefix: false)]
	internal static readonly Func<Vector3, bool, Task?> MoveTo;

	[EzIPC("MappingTheRealm.MoveAlongPath", applyPrefix: false)]
	internal static readonly Func<Vector3[], bool, Task?> MoveAlongPath;

	[EzIPC("MappingTheRealm.StopAsync", applyPrefix: false)]
	internal static readonly Func<Task?> StopAsync;

	[EzIPC("MappingTheRealm.Stop", applyPrefix: false)]
	internal static readonly Action Stop;
}
