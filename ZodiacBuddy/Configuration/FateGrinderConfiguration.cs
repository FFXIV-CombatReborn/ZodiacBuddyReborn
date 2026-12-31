using System;
using System.Collections.Generic;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.Engine.Fates;

namespace ZodiacBuddy.Configuration;

[Node(ConfigNodes.FateGrinder)]
public sealed class FateGrinderConfiguration
{
	private const int MaximumConfigurableTimeRemainingSeconds = 3600;

	[SettingRange(0, MaximumConfigurableTimeRemainingSeconds, 15)]
	[Setting("Minimum time remaining", "Skips FATEs that end sooner. 0 turns this off.")]
	public int MinimumTimeRemainingSeconds { get; set; } = 120;

	[SettingRange(0, 100, 1)]
	[Setting("Maximum progress", "Skips FATEs that are further along. 100 turns this off.")]
	public int MaximumProgressPercent { get; set; } = 90;

	[Setting("Teleport when it's faster", "Uses an aetheryte when that beats travelling directly.")]
	public bool UseTeleportsWhenBeneficial { get; set; } = true;

	[Setting("Prefer bonus FATEs", "Picks FATEs with a bonus first.")]
	public bool PreferBonusFates { get; set; } = true;

	[Setting("Experimental grinder combat", "Targets the nearest enemy, or the one with the most HP in boss FATEs. FATEs with special handling keep the legacy combat.")]
	public bool ExperimentalCombat { get; set; }

	[Setting("Job-aware multi-pull", "Pulls several enemies at once, up to your job's pack size.")]
	public bool MultiPullEnabled { get; set; }

	[SettingRange(FateGrinderMultiPullProfiles.MinimumPullRadius, FateGrinderMultiPullProfiles.MaximumPullRadius, 1)]
	[Setting("Pull radius", "How far away enemies can be pulled from.")]
	public int MultiPullRadius { get; set; } = FateGrinderMultiPullProfiles.DefaultPullRadius;

	[SettingRange(FateGrinderMultiPullProfiles.MinimumHpFloorPercent, FateGrinderMultiPullProfiles.MaximumHpFloorPercent, 5)]
	[Setting("Stop pulling below", "Doesn't pull more enemies while your HP is lower than this.")]
	public int MultiPullHpFloorPercent { get; set; } = FateGrinderMultiPullProfiles.DefaultHpFloorPercent;

	public Dictionary<uint, int> MultiPullPackSizeByJob { get; set; } = [];

	[Node(ConfigNodes.FateGrinderRestore)]
	public FateGrinderRsrSettingsBackup RsrSettingsBackup { get; set; } = new();

	internal int EffectiveMinimumTimeRemainingSeconds
		=> Math.Clamp(MinimumTimeRemainingSeconds, 0, MaximumConfigurableTimeRemainingSeconds);

	internal int EffectiveMaximumProgressPercent
		=> Math.Clamp(MaximumProgressPercent, 0, 100);

	internal float EffectiveMultiPullRadius
		=> Math.Clamp(MultiPullRadius, FateGrinderMultiPullProfiles.MinimumPullRadius, FateGrinderMultiPullProfiles.MaximumPullRadius);

	internal int EffectiveMultiPullHpFloorPercent
		=> Math.Clamp(MultiPullHpFloorPercent, FateGrinderMultiPullProfiles.MinimumHpFloorPercent, FateGrinderMultiPullProfiles.MaximumHpFloorPercent);
}
