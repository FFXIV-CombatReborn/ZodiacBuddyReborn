using Dalamud.Plugin.Ipc;
using ECommons.EzIpcManager;
using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class BossModReborn
{
	private static readonly ICallGateSubscriber<(int Major, int Minor)> ApiVersion = Service.Interface.GetIpcSubscriber<(int Major, int Minor)>("BossModReborn.ApiVersion");

	internal static bool Loaded
		=> IPCSubscriber.IsReady("BossModReborn");

	internal static bool Enabled
		=> Loaded && ApiVersion.HasFunction;

	internal static class Config
	{
		static Config()
		{
			EzIPC.Init(typeof(Config), "BossModReborn", SafeWrapper.AnyException);
			Debug.Assert(SetTemporary != null);
			Debug.Assert(ClearTemporary != null);
		}

		[EzIPC("BossModReborn.Config.SetTemporary", applyPrefix: false)]
		internal static readonly Func<string, string, string, bool> SetTemporary;

		[EzIPC("BossModReborn.Config.ClearTemporary", applyPrefix: false)]
		internal static readonly Func<string, int> ClearTemporary;
	}

	internal static class AI
	{
		static AI()
		{
			EzIPC.Init(typeof(AI), "BossModReborn", SafeWrapper.AnyException);
			Debug.Assert(IsEnabled != null);
			Debug.Assert(SetEnabled != null);
			Debug.Assert(IsNavigating != null);
			Debug.Assert(NaviTargetPos != null);
		}

		[EzIPC("BossModReborn.AI.IsEnabled", applyPrefix: false)]
		internal static readonly Func<bool> IsEnabled;

		[EzIPC("BossModReborn.AI.SetEnabled", applyPrefix: false)]
		internal static readonly Func<bool, bool> SetEnabled;

		[EzIPC("BossModReborn.AI.IsNavigating", applyPrefix: false)]
		internal static readonly Func<bool> IsNavigating;

		[EzIPC("BossModReborn.AI.NaviTargetPos", applyPrefix: false)]
		internal static readonly Func<Vector3?> NaviTargetPos;
	}

	internal static class Movement
	{
		static Movement()
		{
			EzIPC.Init(typeof(Movement), "BossModReborn", SafeWrapper.AnyException);
			Debug.Assert(IsMoving != null);
		}

		[EzIPC("BossModReborn.Movement.IsMoving", applyPrefix: false)]
		internal static readonly Func<bool> IsMoving;
	}

	internal static class ObstacleMap
	{
		static ObstacleMap()
		{
			EzIPC.Init(typeof(ObstacleMap), "BossModReborn", SafeWrapper.AnyException);
			Debug.Assert(Generate != null);
			Debug.Assert(GetGenerationStatus != null);
			Debug.Assert(HasTempMap != null);
			Debug.Assert(ClearTempMap != null);
		}

		[EzIPC("BossModReborn.ObstacleMap.Generate", applyPrefix: false)]
		internal static readonly Func<Vector3, float, bool, bool> Generate;

		[EzIPC("BossModReborn.ObstacleMap.GetGenerationStatus", applyPrefix: false)]
		internal static readonly Func<TaskStatus> GetGenerationStatus;

		[EzIPC("BossModReborn.ObstacleMap.HasTempMap", applyPrefix: false)]
		internal static readonly Func<bool> HasTempMap;

		[EzIPC("BossModReborn.ObstacleMap.ClearTempMap", applyPrefix: false)]
		internal static readonly Func<bool> ClearTempMap;
	}
}
