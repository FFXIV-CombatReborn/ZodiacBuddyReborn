using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using FFXIVClientStructs.FFXIV.Client.UI;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.UI.Windows;

namespace ZodiacBuddy.UI;

/// <summary>
/// Plugin configuration window.
/// </summary>
internal sealed class MainWindow : M3ShellWindow
{
	private const string GeneralPageId = "general";
	private const string RelicsPageId = "relics";
	private const string BonusLightPageId = "bonus_light";
	private const string DeveloperPageId = "developer";
	private const string SettingsSection = "Settings";
	private const string ToolsSection = "Tools";

	private static readonly Vector2 DefaultSize = new(860f, 600f);

	private static readonly WindowSizeConstraints DefaultLimits = new()
	{
		MinimumSize = new Vector2(460f, 380f),
		MaximumSize = new Vector2(4000f, 4000f),
	};

	private static readonly M3WindowAction[] Actions =
	[
		M3Support.DiscordAction,
		new("##zbr_target_info", FontAwesomeIcon.Crosshairs, "Open target info"),
	];

	private static readonly NavigationPlugin[] NavigationPlugins = [NavigationPlugin.Auto, NavigationPlugin.NavReborn, NavigationPlugin.MappingTheRealm, NavigationPlugin.VNavmesh];

	private static readonly M3Segment[] NavigationSegments =
	[
		new("Auto", FontAwesomeIcon.Magic, "Use the first one loaded: NavReborn, MappingTheRealm, then vnavmesh."),
		new("NavReborn", FontAwesomeIcon.Route),
		new("MappingTheRealm", FontAwesomeIcon.MapMarkedAlt),
		new("vnavmesh", FontAwesomeIcon.ProjectDiagram),
	];

	private static readonly RotationPlugin[] RotationPlugins = [RotationPlugin.RotationSolverReborn, RotationPlugin.WrathCombo];

	private static readonly M3Segment[] RotationSegments =
	[
		new("Rotation Solver Reborn", FontAwesomeIcon.Sync),
		new("WrathCombo", FontAwesomeIcon.Bolt),
	];

	private static readonly BossModPlugin[] BossModPlugins = [BossModPlugin.BossModReborn, BossModPlugin.BossMod];

	private static readonly M3Segment[] BossModSegments =
	[
		new("BossMod Reborn", FontAwesomeIcon.Dragon),
		new("BossMod", FontAwesomeIcon.Skull),
	];

	private static readonly ConfigSetting<XivChatType> ChatTypeSetting = ConfigSchema.Get<XivChatType>(ConfigNodes.General, nameof(PluginConfiguration.ChatType));
	private static readonly ConfigSetting<NavigationPlugin> NavigationPluginSetting = ConfigSchema.Get<NavigationPlugin>(ConfigNodes.General, nameof(PluginConfiguration.NavigationPlugin));
	private static readonly ConfigSetting<RotationPlugin> RotationPluginSetting = ConfigSchema.Get<RotationPlugin>(ConfigNodes.General, nameof(PluginConfiguration.RotationPlugin));
	private static readonly ConfigSetting<BossModPlugin> BossModPluginSetting = ConfigSchema.Get<BossModPlugin>(ConfigNodes.General, nameof(PluginConfiguration.BossModPlugin));
	private static readonly ConfigSetting<int> NotificationSoundSetting = ConfigSchema.Get<int>(ConfigNodes.BonusLight, nameof(BonusLightConfiguration.LightBonusNotificationSound));
	private static readonly ConfigSetting<int> ProgressSizeSetting = ConfigSchema.Get<int>(ConfigNodes.RelicWindows, nameof(InformationWindowConfiguration.ProgressSize));
	private static readonly ConfigSetting<Vector4> ProgressColorSetting = ConfigSchema.Get<Vector4>(ConfigNodes.RelicWindows, nameof(InformationWindowConfiguration.ProgressColor));

	private readonly InformationWindow[] relicWindows;
	private readonly M3SettingsPage[] settingsPages;
	private readonly M3SettingsPage appearancePage;
	private readonly M3SettingsPage relicWindowsPage;
	private readonly List<M3SettingsSearchResult> searchResults = [];
	private string navigationPluginName = string.Empty;
	private string navigationDescription = NavigationPluginSetting.Description;

	/// <summary>
	/// Initializes a new instance of the <see cref="MainWindow"/> class.
	/// </summary>
	public MainWindow(InformationWindow[] relicWindows)
		: base($"{ZodiacBuddyPlugin.Name}###ZodiacBuddyMain", "zbr", ZodiacBuddyPlugin.Name, "ZBR - Main", DefaultSize, DefaultLimits)
	{
		this.relicWindows = relicWindows;
		this.AllowPinning = true;
		this.AllowClickthrough = true;

		var generalPage = this.BuildGeneralPage();
		var relicsPage = BuildRelicsPage();
		var bonusLightPage = BuildBonusLightPage();
		this.appearancePage = AppearanceSettings.CreatePage(M3Appearance.PageId, PluginConfiguration.DefaultAccentName, PluginConfiguration.DefaultAccent);
		this.relicWindowsPage = this.BuildRelicWindowsPage();
		this.settingsPages = [generalPage, relicsPage, bonusLightPage, this.appearancePage, this.relicWindowsPage];

		this.AddPage(new M3Page(generalPage.Id, generalPage.Label, generalPage.Icon, SettingsSection, generalPage.Description, generalPage.Draw));
		this.AddPage(new M3Page(relicsPage.Id, relicsPage.Label, relicsPage.Icon, SettingsSection, relicsPage.Description, relicsPage.Draw));
		this.AddPage(new M3Page(bonusLightPage.Id, bonusLightPage.Label, bonusLightPage.Icon, SettingsSection, bonusLightPage.Description, bonusLightPage.Draw));
		this.AddPage(new M3Page(this.appearancePage.Id, this.appearancePage.Label, this.appearancePage.Icon, SettingsSection, this.appearancePage.Description, this.DrawAppearancePage));
#if DEBUG
		this.AddPage(new M3Page(DeveloperPageId, "Developer", FontAwesomeIcon.Wrench, ToolsSection, "Test harnesses and data checks", DrawDeveloperPage, tool: true));
#else
		this.AddPage(new M3Page(DeveloperPageId, "Developer", FontAwesomeIcon.Wrench, ToolsSection, "Data checks", DrawDeveloperPage,
			visible: static () => Service.Interface.IsDevMenuOpen, tool: true));
#endif
	}

	protected override M3WindowAction[] WindowActions => Actions;

	protected override bool SupportsSearch => true;

	protected override string SearchHint => "Search settings";

	protected override void OnWindowAction(int index)
	{
		if (!M3Support.HandleWindowAction(Actions[index]))
		{
			Service.Plugin.OpenTargetWindow();
		}
	}

	protected override void OnSearchChanged(string text)
		=> M3SettingsSearch.Find(this.settingsPages, text, this.searchResults);

	protected override void DrawSearchResults(string text)
	{
		if (M3SettingsSearch.Draw(this.searchResults, text) is { } page)
		{
			_ = this.ShowPage(page.Id);
		}
	}

	private M3SettingsPage BuildGeneralPage()
		=> new(GeneralPageId, "General", FontAwesomeIcon.Cog, "Chat messages, travel and combat",
			new M3SettingsGroup("chat", "Chat", FontAwesomeIcon.Comments, null,
				SettingRows.Entry(ChatTypeSetting, static () => SettingRows.Combo(ChatTypeSetting, search: true))),
			new M3SettingsGroup("travel", "Travel", FontAwesomeIcon.Route, null,
				SettingRows.SwitchEntry(ConfigNodes.General, nameof(PluginConfiguration.DisableTeleport)),
				SettingRows.Entry(NavigationPluginSetting, this.DrawNavigationPlugin)),
			new M3SettingsGroup("combat", "Combat", FontAwesomeIcon.FistRaised, null,
				SettingRows.Entry(RotationPluginSetting, DrawRotationPlugin),
				SettingRows.Entry(BossModPluginSetting, DrawBossModPlugin)));

	private static M3SettingsPage BuildRelicsPage()
		=> new(RelicsPageId, "Relic steps", FontAwesomeIcon.Star, "Atma, Novus and Zodiac Brave options",
			new M3SettingsGroup("atma", "Atma", FontAwesomeIcon.BookOpen, "The Sonar plugin can track FATE uptime across your whole data center.",
				SettingRows.SwitchEntry(ConfigNodes.Atma, nameof(PluginConfiguration.IsAtmaManagerEnabled)),
				SettingRows.SwitchEntry(ConfigNodes.Atma, nameof(PluginConfiguration.BraveEchoTarget)),
				SettingRows.SwitchEntry(ConfigNodes.Atma, nameof(PluginConfiguration.BraveCopyTarget))),
			new M3SettingsGroup("novus", "Novus", FontAwesomeIcon.Gem, null,
				SettingRows.SwitchEntry(ConfigNodes.Novus, nameof(NovusConfiguration.DisplayRelicInfo)),
				SettingRows.SwitchEntry(ConfigNodes.Novus, nameof(NovusConfiguration.DontPlayRelicGlassAnimation)),
				SettingRows.SwitchEntry(ConfigNodes.Novus, nameof(NovusConfiguration.ShowNumbersInRelicGlass))),
			new M3SettingsGroup("brave", "Zodiac Brave", FontAwesomeIcon.ShieldAlt, null,
				SettingRows.SwitchEntry(ConfigNodes.Brave, nameof(BraveConfiguration.DisplayRelicInfo)),
				SettingRows.SwitchEntry(ConfigNodes.Brave, nameof(BraveConfiguration.DontPlayRelicMagiciteAnimation)),
				SettingRows.SwitchEntry(ConfigNodes.Brave, nameof(BraveConfiguration.ShowNumbersInRelicMagicite))));

	private static M3SettingsPage BuildBonusLightPage()
		=> new(BonusLightPageId, "Bonus light", FontAwesomeIcon.Lightbulb, "Duties with a light bonus, and alerts about them",
			new M3SettingsGroup("status", "Server", FontAwesomeIcon.Server, "The bonus light is crowdsourced from everyone using the plugin.",
				new M3SettingsEntry("Server status", DrawBonusLightStatus)),
			new M3SettingsGroup("alerts", "Display and alerts", FontAwesomeIcon.Bell, null,
				SettingRows.SwitchEntry(ConfigNodes.BonusLight, nameof(BonusLightConfiguration.DisplayBonusDuty)),
				SettingRows.SwitchEntry(ConfigNodes.BonusLight, nameof(BonusLightConfiguration.NotifyLightBonusOnlyWhenEquipped)),
				SettingRows.SwitchEntry(ConfigNodes.BonusLight, nameof(BonusLightConfiguration.PlaySoundOnLightBonusNotification)),
				SettingRows.Entry(NotificationSoundSetting, DrawNotificationSound)));

	private M3SettingsPage BuildRelicWindowsPage()
		=> new(M3Appearance.PageId, M3Appearance.PageLabel, M3Appearance.PageIcon, M3Appearance.PageDescription,
			new M3SettingsGroup("relic_windows", "Relic information windows", FontAwesomeIcon.WindowRestore, "Applies to the Novus and Zodiac Brave windows.",
				SettingRows.SwitchEntry(ConfigNodes.RelicWindows, nameof(InformationWindowConfiguration.ClickThrough)),
				new M3SettingsEntry("Window opacity transparency", this.DrawRelicWindowOpacity),
				SettingRows.SwitchEntry(ConfigNodes.RelicWindows, nameof(InformationWindowConfiguration.ManualSize)),
				SettingRows.SwitchEntry(ConfigNodes.RelicWindows, nameof(InformationWindowConfiguration.ProgressAutoSize)),
				SettingRows.Entry(ProgressSizeSetting, static () => SettingRows.Slider(ProgressSizeSetting, !Service.Configuration.InformationWindow.ProgressAutoSize)),
				SettingRows.Entry(ProgressColorSetting, static () => SettingRows.Color(ProgressColorSetting))));

	private void DrawNavigationPlugin()
	{
		var enabled = Navigation.Enabled;
		var name = enabled ? Navigation.ActivePluginName : string.Empty;
		if (!ReferenceEquals(name, this.navigationPluginName))
		{
			this.navigationPluginName = name;
			this.navigationDescription = enabled ? $"{NavigationPluginSetting.Description} Currently using {name}." : NavigationPluginSetting.Description;
		}

		_ = SettingRows.Segmented(NavigationPluginSetting, NavigationPlugins, NavigationSegments, Navigation.IsAvailable, this.navigationDescription);
		if (enabled)
		{
			return;
		}

		using var group = M3SubGroup.Begin();
		if (Navigation.IsAvailable(NavigationPlugin.Auto))
		{
			_ = M3Widgets.Banner("##navigation_missing", $"{NavigationSegments[Math.Max(0, Array.IndexOf(NavigationPlugins, Service.Configuration.NavigationPlugin))].Label} isn't loaded. Load it, or pick another navigation plugin.",
				M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
		}
		else
		{
			_ = M3Widgets.Banner("##navigation_missing", "No navigation plugin is loaded. Install NavReborn, MappingTheRealm or vnavmesh.",
				M3Severity.Error, FontAwesomeIcon.ExclamationCircle);
		}
	}

	private static void DrawRotationPlugin()
		=> DrawPluginChoice("##rotation_missing", RotationPluginSetting, RotationPlugins, RotationSegments, Service.Configuration.RotationPlugin, RotationControl.IsAvailable, RotationControl.NeedsUpdate,
			"No rotation plugin is loaded, so nothing will attack for you. Install Rotation Solver Reborn or WrathCombo.", M3Severity.Error);

	private static void DrawBossModPlugin()
		=> DrawPluginChoice("##bossmod_missing", BossModPluginSetting, BossModPlugins, BossModSegments, Service.Configuration.BossModPlugin, BossModControl.IsAvailable, BossModControl.NeedsUpdate,
			"No BossMod plugin is loaded. FATE combat uses your navigation plugin instead.", M3Severity.Info);

	private static void DrawPluginChoice<T>(string bannerId, ConfigSetting<T> setting, T[] plugins, M3Segment[] segments, T selected, Func<T, bool> available, Func<T, bool> needsUpdate,
		string noneLoaded, M3Severity noneLoadedSeverity) where T : struct, Enum
	{
		_ = SettingRows.Segmented(setting, plugins, segments, available);
		if (available(selected))
		{
			return;
		}

		using var group = M3SubGroup.Begin();
		var name = segments[Array.IndexOf(plugins, selected)].Label;
		if (needsUpdate(selected))
		{
			_ = M3Widgets.Banner(bannerId, $"Your version of {name} is too old to use here. Update it.", M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
			return;
		}

		var alternative = Array.FindIndex(plugins, plugin => available(plugin));
		if (alternative >= 0)
		{
			_ = M3Widgets.Banner(bannerId, $"{name} isn't loaded. Load it, or pick {segments[alternative].Label}.", M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
		}
		else
		{
			_ = M3Widgets.Banner(bannerId, noneLoaded, noneLoadedSeverity, noneLoadedSeverity == M3Severity.Error ? FontAwesomeIcon.ExclamationCircle : FontAwesomeIcon.InfoCircle);
		}
	}

	private static void DrawBonusLightStatus()
	{
		if (Service.BonusLightManager.LastRequestIsSuccess)
		{
			M3Widgets.RowValue("Server status", "OK", color: M3.Scheme.Success);
		}
		else
		{
			M3Widgets.RowValue("Server status", "Error", "The last request to the server failed.", M3.Scheme.Error);
		}
	}

	private static void DrawNotificationSound()
	{
		_ = SettingRows.Slider(NotificationSoundSetting);
		if (M3Widgets.RowButton("Preview", "Play sound", icon: FontAwesomeIcon.Play))
		{
			UIGlobals.PlayChatSoundEffect((uint)Service.Configuration.BonusLight.LightBonusNotificationSound);
		}
	}

	private void DrawAppearancePage()
	{
		this.appearancePage.Draw();
		_ = M3Appearance.WindowCard(this);
		this.relicWindowsPage.Draw();
	}

	private void DrawRelicWindowOpacity()
	{
		var opacity = (this.relicWindows[0].WindowOpacity ?? 1f) * 100f;
		if (!M3Widgets.RowDragFloat("Window opacity##relic_windows", ref opacity, M3Appearance.MinWindowOpacity * 100f, 100f, "%.0f%%",
			"Fades these windows. Text stays solid so it remains readable.", step: M3Appearance.WindowStepPercent))
		{
			return;
		}

		foreach (var window in this.relicWindows)
		{
			window.WindowOpacity = M3Appearance.NormalizeOpacity(MathF.Round(opacity) / 100f);
		}
	}

	private static void DrawDeveloperPage()
	{
#if DEBUG
		using (M3Card.Begin("developer_windows", "Windows", FontAwesomeIcon.WindowRestore, M3.Scheme.Tertiary))
		{
			if (M3Widgets.RowButton("FATE grinder", "Open", "You can also open it with /zgrind."))
			{
				Service.Plugin.OpenFateGrinderWindow();
			}

			if (M3Widgets.RowButton("FATE test harness", "Open", "You can also open it with /zfate."))
			{
				Service.Plugin.OpenFateDebugWindow();
			}

			if (M3Widgets.RowButton("Leve test harness", "Open", "You can also open it with /zleve."))
			{
				Service.Plugin.OpenLeveDebugWindow();
			}
		}
#endif
		using (M3Card.Begin("developer_data", "Data", FontAwesomeIcon.Database, M3.Scheme.Tertiary))
		{
			if (M3Widgets.RowButton("Bonus light duties", "Check territories", "Prints any territory without a duty name to echo chat."))
			{
				DebugTools.CheckBonusLightDutyTerritories();
			}
		}
	}
}
