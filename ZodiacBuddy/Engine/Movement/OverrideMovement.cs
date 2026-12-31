using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Config;
using Dalamud.Hooking;
using Dalamud.Utility.Signatures;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using ECommons.MathHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using System;
using System.Numerics;

namespace ZodiacBuddy.Engine.Movement;

public unsafe class OverrideMovement : IDisposable
{
	public bool Enabled
	{
		get => _rmiWalkHook.IsEnabled;
		set
		{
			if (value)
			{
				_rmiWalkHook.Enable();
				_rmiFlyHook.Enable();
			}
			else
			{
				_rmiWalkHook.Disable();
				_rmiFlyHook.Disable();
			}
		}
	}
	public bool IgnoreUserInput; // if true - override even if user tries to change camera orientation, otherwise override only if user does nothing
	public Vector3 DesiredPosition;
	public float Precision = 0.01f;

	private bool _legacyMode;

	private delegate void RMIWalkDelegate(void* self, float* sumLeft, float* sumForward, float* sumTurnLeft, byte* haveBackwardOrStrafe, byte* a6, byte bAdditiveUnk);
	[Signature("E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D")]
	private readonly Hook<RMIWalkDelegate> _rmiWalkHook = null!;

	private delegate void RMIFlyDelegate(void* self, PlayerMoveControllerFlyInput* result);
	[Signature("E8 ?? ?? ?? ?? 0F B6 0D ?? ?? ?? ?? B8")]
	private readonly Hook<RMIFlyDelegate> _rmiFlyHook = null!;

	public OverrideMovement()
	{
		Svc.Hook.InitializeFromAttributes(this);
		LogInformation($"RMIWalk address: 0x{_rmiWalkHook.Address:X}");
		LogInformation($"RMIFly address: 0x{_rmiFlyHook.Address:X}");
		Svc.GameConfig.UiControlChanged += OnConfigChanged;
		UpdateLegacyMode();
	}

	public void Dispose()
	{
		Svc.GameConfig.UiControlChanged -= OnConfigChanged;
		_rmiWalkHook.Dispose();
		_rmiFlyHook.Dispose();
		GC.SuppressFinalize(this);
	}

	private void RMIWalkDetour(void* self, float* sumLeft, float* sumForward, float* sumTurnLeft, byte* haveBackwardOrStrafe, byte* a6, byte bAdditiveUnk)
	{
		_rmiWalkHook.Original(self, sumLeft, sumForward, sumTurnLeft, haveBackwardOrStrafe, a6, bAdditiveUnk);
		var movementAllowed = bAdditiveUnk == 0 && !Svc.Condition[ConditionFlag.BeingMoved];
		if (movementAllowed && (IgnoreUserInput || (*sumLeft == 0 && *sumForward == 0)) && DirectionToDestination(false) is var relDir && relDir != null)
		{
			var dir = relDir.Value.h.ToDirection();
			*sumLeft = dir.X;
			*sumForward = dir.Y;
		}
	}

	private void RMIFlyDetour(void* self, PlayerMoveControllerFlyInput* result)
	{
		_rmiFlyHook.Original(self, result);
		if (Player.Object == null)
		{
			return;
		}

		result->Forward = 2f;
		result->Left = 0f;
		result->Up = -1f;
	}

	private (Angle h, Angle v)? DirectionToDestination(bool allowVertical)
	{
		var playerObject = Player.Object;
		if (playerObject == null)
		{
			return null;
		}

		var dist = DesiredPosition - playerObject.Position;
		if (dist.LengthSquared() <= Precision * Precision)
		{
			return null;
		}

		Angle dirH = Angle.FromDirectionXZ(dist);
		var dirV = allowVertical ? Angle.FromDirection(new(dist.Y, new Vector2(dist.X, dist.Z).Length())) : default;

		var refDir = _legacyMode
			? ((CameraEx*)CameraManager.Instance()->GetActiveCamera())->DirH.Radians() + 180.Degrees()
			: playerObject.Rotation.Radians();
		return (dirH - refDir, dirV);
	}

	private void OnConfigChanged(object? sender, ConfigChangeEvent evt) => UpdateLegacyMode();

	private void UpdateLegacyMode()
	{
		_legacyMode = Svc.GameConfig.UiControl.TryGetUInt("MoveMode", out var mode) && mode == 1;
		LogInformation($"Legacy mode is now {(_legacyMode ? "enabled" : "disabled")}");
	}

	private void LogInformation(string message)
	{
		// Replace this with your preferred logging system or Dalamud.Logger.Log
		PluginLog.Verbose(message);
	}
}
