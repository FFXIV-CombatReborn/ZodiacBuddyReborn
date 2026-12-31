using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using System;

namespace ZodiacBuddy.Integrations.Rotation;

internal static class RotationControl
{
	private const long RelinquishDelayMs = 15000;

	private static readonly WrathComboBackend Wrath = new();
	private static readonly Slot RotationSolverSlot = new(new RotationSolverBackend());
	private static readonly Slot WrathSlot = new(Wrath);
	private static ICallGateProvider<int, string, object>? wrathCallback;

	internal static IRotationBackend? Active
	{
		get
		{
			var backend = Resolve(Service.Configuration?.RotationPlugin ?? RotationPlugin.RotationSolverReborn).Backend;
			return backend.Enabled ? backend : null;
		}
	}

	internal static bool IsAvailable(RotationPlugin plugin)
		=> Resolve(plugin).Backend.Enabled;

	internal static bool NeedsUpdate(RotationPlugin plugin)
		=> plugin == RotationPlugin.RotationSolverReborn && RotationSolverReborn.Loaded && !RotationSolverReborn.Enabled;

	internal static bool TryRelinquishRotationSolver()
		=> RotationSolverSlot.TryRelinquish();

	internal static void Init()
	{
		wrathCallback = Service.Interface.GetIpcProvider<int, string, object>($"{WrathComboBackend.PluginName}.WrathComboCallback");
		wrathCallback.RegisterAction(Wrath.OnLeaseCancelled);
		Svc.Framework.Update += OnUpdate;
	}

	internal static void Dispose()
	{
		Svc.Framework.Update -= OnUpdate;
		RotationSolverSlot.Close();
		WrathSlot.Close();
		wrathCallback?.UnregisterAction();
		wrathCallback = null;
	}

	internal static void Hold(IRotationBackend backend)
		=> Find(backend).Hold();

	internal static void Drop(IRotationBackend backend)
		=> Find(backend).Drop();

	private static void OnUpdate(IFramework framework)
	{
		RotationSolverSlot.Update();
		WrathSlot.Update();
	}

	private static Slot Resolve(RotationPlugin plugin)
		=> plugin == RotationPlugin.WrathCombo ? WrathSlot : RotationSolverSlot;

	private static Slot Find(IRotationBackend backend)
		=> ReferenceEquals(backend, Wrath) ? WrathSlot : RotationSolverSlot;

	private sealed class Slot(IRotationBackend backend)
	{
		private int owners;
		private long relinquishAt;

		internal IRotationBackend Backend => backend;

		internal void Hold()
		{
			owners++;
			relinquishAt = 0;
		}

		internal void Drop()
		{
			owners = Math.Max(0, owners - 1);
			if (owners == 0)
			{
				relinquishAt = Environment.TickCount64 + RelinquishDelayMs;
			}
		}

		internal void Update()
		{
			if (owners == 0 && relinquishAt != 0 && Environment.TickCount64 >= relinquishAt)
			{
				relinquishAt = 0;
				backend.Relinquish();
			}
		}

		internal bool TryRelinquish()
		{
			if (owners > 0)
			{
				return false;
			}

			relinquishAt = 0;
			backend.Relinquish();
			return true;
		}

		internal void Close()
		{
			if (owners > 0)
			{
				backend.Stop();
			}

			if (owners > 0 || relinquishAt != 0)
			{
				backend.Relinquish();
			}

			owners = 0;
			relinquishAt = 0;
		}
	}
}
