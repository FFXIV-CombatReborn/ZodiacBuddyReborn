using ECommons.EzIpcManager;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class BossMod
{
	static BossMod()
	{
		EzIPC.Init(typeof(BossMod), "BossMod", SafeWrapper.AnyException);
		Debug.Assert(Configuration != null);
	}

	internal static bool Enabled
		=> IPCSubscriber.IsReady("BossMod");

	[EzIPC("BossMod.Configuration", applyPrefix: false)]
	internal static readonly Func<IReadOnlyList<string>, bool, List<string>?> Configuration;

	internal static class AI
	{
		static AI()
		{
			EzIPC.Init(typeof(AI), "BossMod", SafeWrapper.AnyException);
			Debug.Assert(IsEnabled != null);
		}

		[EzIPC("BossMod.AI.IsEnabled", applyPrefix: false)]
		internal static readonly Func<bool> IsEnabled;
	}

	internal static class Presets
	{
		static Presets()
		{
			EzIPC.Init(typeof(Presets), "BossMod", SafeWrapper.AnyException);
			Debug.Assert(Create != null);
			Debug.Assert(Deactivate != null);
			Debug.Assert(GetActiveList != null);
			Debug.Assert(SetActiveList != null);
			Debug.Assert(ClearActive != null);
			Debug.Assert(GetForceDisabled != null);
			Debug.Assert(SetForceDisabled != null);
			Debug.Assert(AddTransientStrategy != null);
			Debug.Assert(ClearTransientPresetStrategies != null);
		}

		[EzIPC("BossMod.Presets.Create", applyPrefix: false)]
		internal static readonly Func<string, bool, bool> Create;

		[EzIPC("BossMod.Presets.Deactivate", applyPrefix: false)]
		internal static readonly Func<string, bool> Deactivate;

		[EzIPC("BossMod.Presets.GetActiveList", applyPrefix: false)]
		internal static readonly Func<List<string>?> GetActiveList;

		[EzIPC("BossMod.Presets.SetActiveList", applyPrefix: false)]
		internal static readonly Func<List<string>, bool> SetActiveList;

		[EzIPC("BossMod.Presets.ClearActive", applyPrefix: false)]
		internal static readonly Func<bool> ClearActive;

		[EzIPC("BossMod.Presets.GetForceDisabled", applyPrefix: false)]
		internal static readonly Func<bool> GetForceDisabled;

		[EzIPC("BossMod.Presets.SetForceDisabled", applyPrefix: false)]
		internal static readonly Func<bool> SetForceDisabled;

		[EzIPC("BossMod.Presets.AddTransientStrategy", applyPrefix: false)]
		internal static readonly Func<string, string, string, string, bool> AddTransientStrategy;

		[EzIPC("BossMod.Presets.ClearTransientPresetStrategies", applyPrefix: false)]
		internal static readonly Func<string, bool> ClearTransientPresetStrategies;
	}

	internal static class ObstacleMap
	{
		static ObstacleMap()
		{
			EzIPC.Init(typeof(ObstacleMap), "BossMod", SafeWrapper.AnyException);
			Debug.Assert(Generate != null);
			Debug.Assert(GetGenerationStatus != null);
			Debug.Assert(HasTempMap != null);
			Debug.Assert(ClearTempMap != null);
		}

		[EzIPC("BossMod.ObstacleMap.Generate", applyPrefix: false)]
		internal static readonly Func<Vector3, float, bool, bool> Generate;

		[EzIPC("BossMod.ObstacleMap.GetGenerationStatus", applyPrefix: false)]
		internal static readonly Func<TaskStatus> GetGenerationStatus;

		[EzIPC("BossMod.ObstacleMap.HasTempMap", applyPrefix: false)]
		internal static readonly Func<bool> HasTempMap;

		[EzIPC("BossMod.ObstacleMap.ClearTempMap", applyPrefix: false)]
		internal static readonly Func<bool> ClearTempMap;
	}
}
