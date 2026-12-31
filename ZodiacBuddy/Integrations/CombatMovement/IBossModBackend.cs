using System.Numerics;
using System.Threading.Tasks;

namespace ZodiacBuddy.Integrations.CombatMovement;

internal interface IBossModBackend
{
	string Name { get; }

	bool Enabled { get; }

	bool TryAcquire(float range);

	bool TrySetRange(float range);

	bool TrySetMovementPaused(bool paused);

	void Release();

	bool TryGetNavigationState(out BossModNavigationState state);

	bool TryGenerateObstacleMap(Vector3 center, float radius);

	bool TryGetObstacleMapStatus(out TaskStatus status);

	bool HasObstacleMap();

	bool TryClearObstacleMap();
}
