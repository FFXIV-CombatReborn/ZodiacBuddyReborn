using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using System.Collections.Generic;

namespace ZodiacBuddy.Integrations.IPC;

internal static class AutoDutyIpc
{
	private static ICallGateSubscriber<uint, bool>? _contentHasPath;
	private static ICallGateSubscriber<object, bool>? _pushConfigOverrides;
	private static ICallGateSubscriber<bool>? _popConfigOverrides;
	private static ICallGateSubscriber<uint, int, bool, object>? _run;
	private static ICallGateSubscriber<bool>? _isStopped;
	private static ICallGateSubscriber<object>? _stop;

	public static bool Enabled { get; private set; }

	public enum DutyMode
	{
		Support = 1,
		UnsyncRegular = 2,
	}

	public static void Init()
	{
		try
		{
			_contentHasPath = Service.Interface.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath");
			_pushConfigOverrides = Service.Interface.GetIpcSubscriber<object, bool>("AutoDuty.PushConfigOverrides");
			_popConfigOverrides = Service.Interface.GetIpcSubscriber<bool>("AutoDuty.PopConfigOverrides");
			_run = Service.Interface.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run");
			_isStopped = Service.Interface.GetIpcSubscriber<bool>("AutoDuty.IsStopped");
			_stop = Service.Interface.GetIpcSubscriber<object>("AutoDuty.Stop");
			Enabled = true;
		}
		catch
		{
			Enabled = false;
		}
	}

	public static bool HasPath(uint territoryId)
	{
		try
		{ return _contentHasPath?.InvokeFunc(territoryId) ?? false; }
		catch (IpcError) { return false; }
	}

	public static bool IsStopped()
	{
		try
		{ return _isStopped?.InvokeFunc() ?? true; }
		catch (IpcError) { return true; }
	}

	public static void Stop()
	{
		try
		{ _stop?.InvokeAction(); }
		catch (IpcError) { /* swallow */ }
	}

	public static bool StartInstance(uint territoryId, DutyMode dutyMode, bool useBareMode = true)
	{
		if (!Enabled || _pushConfigOverrides is null || _run is null)
		{
			return false;
		}

		var overridesApplied = false;
		try
		{
			var isUnsynced = dutyMode == DutyMode.UnsyncRegular;
			Dictionary<string, string> configOverrides = new Dictionary<string, string>
			{
				["Meta.DutyModeEnum"] = isUnsynced ? "Regular" : "Support",
				["Meta.Unsynced"] = isUnsynced.ToString(),
			};
			overridesApplied = _pushConfigOverrides.InvokeFunc(configOverrides);
			if (!overridesApplied)
			{
				return false;
			}

			_run.InvokeAction(territoryId, 1, useBareMode);
			return true;
		}
		catch (IpcError)
		{
			if (overridesApplied)
			{
				RestoreConfigOverrides();
			}

			return false;
		}
	}

	private static void RestoreConfigOverrides()
	{
		try
		{ _popConfigOverrides?.InvokeFunc(); }
		catch (IpcError) { }
	}
}
