using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RebornMaterial;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.Engine.Fates;

namespace ZodiacBuddy.UI.Windows;

internal sealed class FateGrinderMultiPullWindow : M3PanelWindow
{
	private static readonly Vector2 DefaultSize = new(430f, 520f);

	private static readonly WindowSizeConstraints DefaultLimits = new()
	{
		MinimumSize = new Vector2(320f, 280f),
		MaximumSize = new Vector2(4000f, 4000f),
	};

	private static readonly (FateGrinderCombatRole Role, string CardId, string Title, FontAwesomeIcon Icon)[] Roles =
	[
		(FateGrinderCombatRole.Tank, "pull_tank", "Tank pack size", FontAwesomeIcon.ShieldAlt),
		(FateGrinderCombatRole.Healer, "pull_healer", "Healer pack size", FontAwesomeIcon.Heartbeat),
		(FateGrinderCombatRole.Melee, "pull_melee", "Melee pack size", FontAwesomeIcon.FistRaised),
		(FateGrinderCombatRole.PhysicalRanged, "pull_ranged", "Physical ranged pack size", FontAwesomeIcon.Crosshairs),
		(FateGrinderCombatRole.Caster, "pull_caster", "Caster pack size", FontAwesomeIcon.HatWizard),
		(FateGrinderCombatRole.Limited, "pull_limited", "Limited job pack size", FontAwesomeIcon.Star),
	];

	private static readonly ConfigSetting<int> RadiusSetting = ConfigSchema.Get<int>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MultiPullRadius));
	private static readonly ConfigSetting<int> HpFloorSetting = ConfigSchema.Get<int>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MultiPullHpFloorPercent));

	private static readonly ConfigSetting[] PullSettings =
	[
		RadiusSetting,
		HpFloorSetting,
		ConfigSchema.Get<Dictionary<uint, int>>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MultiPullPackSizeByJob)),
	];

	internal FateGrinderMultiPullWindow() : base("ZodiacBuddy Multi-Pull Configuration", "ZBR - Multi-Pull", DefaultSize, DefaultLimits)
	{
		AllowPinning = true;
		AllowClickthrough = true;
	}

	protected override void DrawContents()
	{
		var config = Service.Configuration.FateGrinder;

		using (M3Card.Begin("pull_tuning", "Local pull tuning", FontAwesomeIcon.SlidersH,
			subtitle: "Rotation Solver Reborn still picks targets and actions. ZodiacBuddy only makes short pull movements."))
		{
			_ = SettingRows.Number(RadiusSetting, "y");
			_ = SettingRows.Number(HpFloorSetting, "% HP");
		}

		foreach (var role in Roles)
		{
			using var card = M3Card.Begin(role.CardId, role.Title, role.Icon, M3.Scheme.Secondary);
			foreach (var job in FateGrinderMultiPullProfiles.Jobs)
			{
				if (job.Role != role.Role)
				{
					continue;
				}

				var pack = FateGrinderMultiPullProfiles.GetPackSize(config, job.ClassJobId);
				if (M3Widgets.RowNumber(job.Abbreviation, ref pack, 1, FateGrinderMultiPullProfiles.MinimumPackSize, FateGrinderMultiPullProfiles.MaximumPackSize,
					supporting: $"Default {job.DefaultPackSize}"))
				{
					FateGrinderMultiPullProfiles.SetPackSize(config, job.ClassJobId, pack);
					Service.Configuration.Save();
				}
			}
		}

		if (M3Widgets.Button("##reset_pull", "Reset pull settings", M3ButtonStyle.Text, FontAwesomeIcon.Undo))
		{
			SettingRows.ResetWithUndo(PullSettings, "Pull settings reset to their defaults.");
		}
	}
}
