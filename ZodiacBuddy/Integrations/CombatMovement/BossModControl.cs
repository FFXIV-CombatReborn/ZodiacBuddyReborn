namespace ZodiacBuddy.Integrations.CombatMovement;

internal static class BossModControl
{
	private static readonly BossModRebornBackend Reborn = new();
	private static readonly BossModBackend Original = new();

	internal static IBossModBackend? Active
	{
		get
		{
			var backend = Resolve(Service.Configuration?.BossModPlugin ?? BossModPlugin.BossModReborn);
			return backend.Enabled ? backend : null;
		}
	}

	internal static bool IsAvailable(BossModPlugin plugin)
		=> Resolve(plugin).Enabled;

	internal static bool NeedsUpdate(BossModPlugin plugin)
		=> plugin == BossModPlugin.BossModReborn && BossModReborn.Loaded && !BossModReborn.Enabled;

	internal static bool TryGetNavigationState(out BossModNavigationState state)
	{
		state = default;
		return Active?.TryGetNavigationState(out state) ?? false;
	}

	private static IBossModBackend Resolve(BossModPlugin plugin)
		=> plugin == BossModPlugin.BossMod ? Original : Reborn;
}
