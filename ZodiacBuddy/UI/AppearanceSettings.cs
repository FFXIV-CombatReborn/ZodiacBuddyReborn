using Dalamud.Interface;
using RebornMaterial;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.UI;

internal static class AppearanceSettings
{
	private static readonly ConfigSetting[] Sizes =
	[
		ConfigSchema.Get<float>(ConfigNodes.Interface, nameof(PluginConfiguration.UiTextScale)),
		ConfigSchema.Get<float>(ConfigNodes.Interface, nameof(PluginConfiguration.UiElementScale)),
		ConfigSchema.Get<float>(ConfigNodes.Interface, nameof(PluginConfiguration.UiPaddingScale)),
		ConfigSchema.Get<float>(ConfigNodes.Interface, nameof(PluginConfiguration.UiMotionScale)),
	];

	public static M3SettingsPage CreatePage(string pageId, string accentName, Vector4 defaultAccent)
	{
		var accent = ConfigSchema.Get<Vector4>(ConfigNodes.Interface, nameof(PluginConfiguration.UiAccentColor));
		var presets = M3Appearance.AccentPresets(accentName, defaultAccent);
		var motion = ConfigSchema.Get<float>(ConfigNodes.Interface, nameof(PluginConfiguration.UiMotionScale));
		return new M3SettingsPage(pageId, M3Appearance.PageLabel, M3Appearance.PageIcon, M3Appearance.PageDescription,
			new M3SettingsGroup("theme", "Theme", FontAwesomeIcon.Palette, $"Applies to every {ZodiacBuddyPlugin.Name} window.",
				SettingRows.Entry(accent, () => SettingRows.ColorChoices(accent, presets)),
				SettingRows.SliderEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiTextScale)),
				SettingRows.SliderEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiTextContrast)),
				SettingRows.SliderEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiElementScale)),
				SettingRows.SliderEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiPaddingScale)),
				SettingRows.Entry(motion, () => DrawAnimationLength(motion)),
				SettingRows.SwitchEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiCompactLayout)),
				SettingRows.SwitchEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiInlineDescriptions)),
				SettingRows.SwitchEntry(ConfigNodes.Interface, nameof(PluginConfiguration.UiIconSidebar)),
				new M3SettingsEntry("Reset sizes", DrawResetSizes)));
	}

	private static void DrawAnimationLength(ConfigSetting<float> motion)
	{
		var reduced = Service.Interface.UiBuilder.ShouldUseReducedMotion;
		SettingRows.Slider(motion, !reduced, reduced ? "Dalamud's Reduced Motion setting is active, so animations are currently off." : null);
	}

	private static void DrawResetSizes()
	{
		var config = ConfigStore.Instance.Config;
		var isDefault = config is { UiTextScale: 1f, UiElementScale: 1f, UiPaddingScale: 1f, UiMotionScale: 1f };
		if (M3Widgets.Button("##appearance_reset_sizes", "Reset sizes", M3ButtonStyle.Text, FontAwesomeIcon.Undo, enabled: !isDefault))
		{
			SettingRows.ResetWithUndo(Sizes, "Sizes reset to their defaults.");
		}
	}
}
