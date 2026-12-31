using ECommons.EzIpcManager;
using System;
using System.Diagnostics;

#pragma warning disable CS0649
namespace ZodiacBuddy.Integrations.IPC;

internal static class WrathCombo
{
	static WrathCombo()
	{
		EzIPC.Init(typeof(WrathCombo), "WrathCombo", SafeWrapper.AnyException);
		Debug.Assert(IPCReady != null);
		Debug.Assert(RegisterForLeaseWithCallback != null);
		Debug.Assert(GetAutoRotationState != null);
		Debug.Assert(SetAutoRotationState != null);
		Debug.Assert(SetCurrentJobAutoRotationReady != null);
		Debug.Assert(SetAutoRotationConfigState != null);
		Debug.Assert(ReleaseControl != null);
	}

	internal static bool Enabled
		=> IPCSubscriber.IsReady("WrathCombo");

	[EzIPC("WrathCombo.IPCReady", applyPrefix: false)]
	internal static readonly Func<bool> IPCReady;

	[EzIPC("WrathCombo.RegisterForLeaseWithCallback", applyPrefix: false)]
	internal static readonly Func<string, string, string?, Guid?> RegisterForLeaseWithCallback;

	[EzIPC("WrathCombo.GetAutoRotationState", applyPrefix: false)]
	internal static readonly Func<bool> GetAutoRotationState;

	[EzIPC("WrathCombo.SetAutoRotationState", applyPrefix: false)]
	internal static readonly Func<Guid, bool, WrathSetResult?> SetAutoRotationState;

	[EzIPC("WrathCombo.SetCurrentJobAutoRotationReady", applyPrefix: false)]
	internal static readonly Func<Guid, WrathSetResult?> SetCurrentJobAutoRotationReady;

	[EzIPC("WrathCombo.SetAutoRotationConfigState", applyPrefix: false)]
	internal static readonly Func<Guid, object, object, WrathSetResult?> SetAutoRotationConfigState;

	[EzIPC("WrathCombo.ReleaseControl", applyPrefix: false)]
	internal static readonly Action<Guid> ReleaseControl;
}
