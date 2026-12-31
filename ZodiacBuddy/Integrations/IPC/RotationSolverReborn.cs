using Dalamud.Plugin.Ipc;
using ECommons.EzIpcManager;
using System;
using System.Diagnostics;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class RotationSolverReborn
{
	private static readonly ICallGateSubscriber<object> OverridesGate = Service.Interface.GetIpcSubscriber<object>("RotationSolverReborn.ChangeOperatingModeWithOverrides");

	static RotationSolverReborn()
	{
		EzIPC.Init(typeof(RotationSolverReborn), "RotationSolverReborn", SafeWrapper.AnyException);
		Debug.Assert(ChangeOperatingMode != null);
		Debug.Assert(ChangeOperatingModeWithOverrides != null);
		Debug.Assert(AutodutyChangeOperatingModeWithOverrides != null);
		Debug.Assert(AutorotationActive != null);
	}

	internal static bool Loaded
		=> IPCSubscriber.IsReady("RotationSolver");

	internal static bool Enabled
		=> Loaded && OverridesGate.HasAction;

	[EzIPC("RotationSolverReborn.ChangeOperatingMode", applyPrefix: false)]
	internal static readonly Action<RotationSolverOperatingMode> ChangeOperatingMode;

	[EzIPC("RotationSolverReborn.ChangeOperatingModeWithOverrides", applyPrefix: false)]
	internal static readonly Action<RotationSolverOperatingMode, RotationSolverHostileType, RotationSolverSettingOverride, RotationSolverSettingOverride, RotationSolverSettingOverride> ChangeOperatingModeWithOverrides;

	[EzIPC("RotationSolverReborn.AutodutyChangeOperatingModeWithOverrides", applyPrefix: false)]
	internal static readonly Action<RotationSolverOperatingMode, RotationSolverTargetingType, RotationSolverHostileType, RotationSolverSettingOverride, RotationSolverSettingOverride, RotationSolverSettingOverride> AutodutyChangeOperatingModeWithOverrides;

	[EzIPC("RotationSolverReborn.AutorotationActive", applyPrefix: false)]
	internal static readonly Func<bool> AutorotationActive;

	internal static class Config
	{
		static Config()
		{
			EzIPC.Init(typeof(Config), "RotationSolverReborn", SafeWrapper.AnyException);
			Debug.Assert(Get != null);
			Debug.Assert(Set != null);
			Debug.Assert(SetTemporary != null);
			Debug.Assert(ClearTemporary != null);
		}

		[EzIPC("RotationSolverReborn.Config.Get", applyPrefix: false)]
		internal static readonly Func<string, string?> Get;

		[EzIPC("RotationSolverReborn.Config.Set", applyPrefix: false)]
		internal static readonly Func<string, string, bool> Set;

		[EzIPC("RotationSolverReborn.Config.SetTemporary", applyPrefix: false)]
		internal static readonly Func<string, string, string, bool> SetTemporary;

		[EzIPC("RotationSolverReborn.Config.ClearTemporary", applyPrefix: false)]
		internal static readonly Func<string, int> ClearTemporary;
	}
}
