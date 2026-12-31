using Dalamud.Game.Text;
using RebornMaterial;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Configuration;

[ConfigNode(ConfigNodes.General)]
[ConfigNode(ConfigNodes.Atma)]
[ConfigNode(ConfigNodes.Novus)]
[ConfigNode(ConfigNodes.Brave)]
[ConfigNode(ConfigNodes.BonusLight)]
[ConfigNode(ConfigNodes.RelicWindows)]
[ConfigNode(ConfigNodes.FateGrinder)]
[ConfigNode(ConfigNodes.FateGrinderRestore)]
[ConfigNode(ConfigNodes.Interface)]
public class PluginConfiguration : IM3Settings
{
	internal const string DefaultAccentName = "Steel";
	internal static readonly Vector4 DefaultAccent = M3ColorMath.FromRgb(0x5F7690);

	[Node(ConfigNodes.General)]
	[Setting("Chat channel", "The channel ZodiacBuddy's messages appear in. Only you can see them.", Keywords = "echo message")]
	public XivChatType ChatType { get; set; } = XivChatType.Echo;

	[Node(ConfigNodes.General)]
	[Setting("Disable teleport", "Never teleport to an aetheryte while travelling to an objective.", Keywords = "travel")]
	public bool DisableTeleport { get; set; }

	[Node(ConfigNodes.General)]
	[Setting("Navigation plugin", "Moves your character. Auto uses the first one loaded: NavReborn, MappingTheRealm, then vnavmesh.", Keywords = "pathfinding travel")]
	public NavigationPlugin NavigationPlugin { get; set; } = NavigationPlugin.Auto;

	[Node(ConfigNodes.General)]
	[Setting("Rotation plugin", "Uses your combat actions while automation is fighting.", Keywords = "rsr rotation solver reborn wrath combo combat fate")]
	public RotationPlugin RotationPlugin { get; set; } = RotationPlugin.RotationSolverReborn;

	[Node(ConfigNodes.General)]
	[Setting("BossMod plugin", "Positions your character in FATE combat. Without it, your navigation plugin is used instead.", Keywords = "bmr vbm bossmod reborn movement fate")]
	public BossModPlugin BossModPlugin { get; set; } = BossModPlugin.BossModReborn;

	[Node(ConfigNodes.Atma)]
	[Setting("Atma Manager", "Needed for travel and automation from your relic book.", Keywords = "book")]
	public bool IsAtmaManagerEnabled { get; set; }

	[Node(ConfigNodes.Atma)]
	[Setting("Step progress in chat", "Prints each step's progress to the chat channel set on the General page.", Keywords = "echo message notification")]
	public bool BraveEchoTarget { get; set; } = true;

	[Node(ConfigNodes.Atma)]
	[Setting("Copy the target's name", "Copies the name of the objective you pick in your relic book to the clipboard.")]
	public bool BraveCopyTarget { get; set; } = true;

	public NovusConfiguration Novus { get; } = new();

	public BraveConfiguration Brave { get; } = new();

	public BonusLightConfiguration BonusLight { get; } = new();

	public InformationWindowConfiguration InformationWindow { get; } = new();

	public FateGrinderConfiguration FateGrinder { get; } = new();

	[Node(ConfigNodes.FateGrinder)]
	public HashSet<ushort> FateGrinderBlacklist { get; set; } = [];

	[Node(ConfigNodes.Interface)]
	public bool TargetInfoWindowWasOpen { get; set; }

	[Node(ConfigNodes.Interface)]
	[Setting("Accent color", "The whole color scheme is built from this one color. Pick a preset, or the last swatch for your own color.", Keywords = "theme colour")]
	public Vector4 UiAccentColor { get; set; } = DefaultAccent;

	[Node(ConfigNodes.Interface)]
	[SettingRange(M3Appearance.MinTextScale, M3Appearance.MaxTextScale, 0.05, Format = "%.2fx")]
	[Setting("Text size", "Scales the text, on top of Dalamud's own font size.", Keywords = "font scale")]
	public float UiTextScale { get; set; } = 1f;

	[Node(ConfigNodes.Interface)]
	[SettingRange(M3.MinTextContrast, M3.MaxTextContrast, 0.05, Format = "%.0f%%", DisplayFactor = 100f)]
	[Setting("Text contrast", "Brightens text and descriptions against the background. 0% is the standard look.")]
	public float UiTextContrast { get; set; }

	[Node(ConfigNodes.Interface)]
	[SettingRange(M3Appearance.MinElementScale, M3Appearance.MaxElementScale, 0.05, Format = "%.2fx")]
	[Setting("Control size", "Scales buttons, switches, fields and the other controls.")]
	public float UiElementScale { get; set; } = 1f;

	[Node(ConfigNodes.Interface)]
	[SettingRange(M3Appearance.MinPaddingScale, M3Appearance.MaxPaddingScale, 0.05, Format = "%.2fx")]
	[Setting("Spacing", "Scales the space around and between things, without resizing them.", Keywords = "padding")]
	public float UiPaddingScale { get; set; } = 1f;

	[Node(ConfigNodes.Interface)]
	[SettingRange(M3Appearance.MinMotionScale, M3Appearance.MaxMotionScale, 0.05, Format = "%.0f%%", DisplayFactor = 100f)]
	[Setting("Animation length", "How long animations take, such as folding a window or opening a card. 0% turns them off.", Keywords = "motion")]
	public float UiMotionScale { get; set; } = 1f;

	[Node(ConfigNodes.Interface)]
	[Setting("Compact layout", "Tighter padding and shorter rows, so more fits on screen.")]
	public bool UiCompactLayout { get; set; }

	[Node(ConfigNodes.Interface)]
	[Setting("Inline descriptions", "Show each setting's description under its name. Turn it off to show descriptions on hover instead.")]
	public bool UiInlineDescriptions { get; set; } = true;

	[Node(ConfigNodes.Interface)]
	[Setting("Icons-only sidebar", "Turn the sidebar into a narrow strip of icons. Hover an icon to see its name.")]
	public bool UiIconSidebar { get; set; }

	[Node(ConfigNodes.Interface)]
	public Dictionary<string, float> WindowOpacities
	{
		get;
		set => field = M3WindowAppearanceStore.NormalizeOpacities(value);
	} = [];

	[Node(ConfigNodes.Interface)]
	public Dictionary<string, float> WindowBlurs
	{
		get;
		set => field = M3WindowAppearanceStore.NormalizeBlurs(value);
	} = [];

	bool IM3Settings.UiDescriptionTooltips => !UiInlineDescriptions;

	public void Save()
		=> ConfigStore.Instance?.MarkChanged();
}
