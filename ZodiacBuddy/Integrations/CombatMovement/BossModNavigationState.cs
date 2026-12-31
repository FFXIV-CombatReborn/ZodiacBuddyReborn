using System.Numerics;

namespace ZodiacBuddy.Integrations.CombatMovement;

internal readonly record struct BossModNavigationState(bool IsNavigating, bool MovementActive, Vector3? Destination);
