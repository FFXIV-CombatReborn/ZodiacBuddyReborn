using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using ECommons;
using ECommons.DalamudServices;
using RebornMaterial;
using ZodiacBuddy.Commands;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.Integrations.BonusLight;
using ZodiacBuddy.Stages.Animus;
using ZodiacBuddy.Stages.Brave;
using ZodiacBuddy.Stages.Novus;
using ZodiacBuddy.UI;
using ZodiacBuddy.UI.Windows;

namespace ZodiacBuddy;

/// <summary>
/// Main plugin implementation.
/// </summary>
public sealed class ZodiacBuddyPlugin : IDalamudPlugin
{
	internal const string Name = "ZodiacBuddy Reborn";
	private const string LogoResource = "ZodiacBuddyReborn.Resources.ZBR_Icon.png";
	private const float LogoCornerFraction = 0.04f;

	private readonly NovusManager novusManager;
	private readonly BraveManager braveManager;
	private readonly WindowSystem windowSystem;
	private readonly ConfigHost configHost;
	private readonly MainWindow mainWindow;
	private readonly TargetInfoWindow targetWindow;
	private readonly AnimusManager animus;
	private readonly AnimusAutomationFacade automation;
#if DEBUG
	private readonly FateDebugWindow fateDebugWindow;
	private readonly FateGrinderWindow fateGrinderWindow;
	private readonly FateGrinderMultiPullWindow fateGrinderMultiPullWindow;
	private readonly LeveDebugWindow leveDebugWindow;
#endif
	/// <summary>
	/// Initializes a new instance of the <see cref="ZodiacBuddyPlugin"/> class.
	/// </summary>
	/// <param name="pluginInterface">Dalamud plugin interface.</param>
	public ZodiacBuddyPlugin(IDalamudPluginInterface pluginInterface)
	{
		pluginInterface.Create<Service>();

		ECommons.ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector);
		Service.Plugin = this;
		ConfigStore store = ConfigStore.Load(pluginInterface.ConfigFile.FullName);
		Service.Configuration = store.Config;

		M3.ElementBaseline = M3Appearance.StandardElementBaseline;
		M3.Initialize(pluginInterface, Service.Configuration);
		M3Brand.Name = Name;
		M3Brand.Version = typeof(ZodiacBuddyPlugin).Assembly.GetName().Version?.ToString() ?? string.Empty;
		M3Brand.FallbackIcon = FontAwesomeIcon.Star;
		M3Brand.LogoCornerFraction = LogoCornerFraction;
		M3Brand.SetLogoResource(typeof(ZodiacBuddyPlugin).Assembly, LogoResource);

		this.windowSystem = new WindowSystem("ZodiacBuddy");

		Service.BonusLightManager = new BonusLightManager();
		this.novusManager = new NovusManager();
		this.braveManager = new BraveManager();
		this.animus = new AnimusManager();
		this.automation = new AnimusAutomationFacade(animus);
		targetWindow = new TargetInfoWindow(automation);
		this.windowSystem.AddWindow(this.mainWindow = new MainWindow([this.novusManager.Window, this.braveManager.Window]));
		windowSystem.AddWindow(targetWindow);
		this.windowSystem.AddWindow(this.novusManager.Window);
		this.windowSystem.AddWindow(this.braveManager.Window);
#if DEBUG
		this.windowSystem.AddWindow(this.fateDebugWindow = new FateDebugWindow(automation));
		this.windowSystem.AddWindow(this.fateGrinderMultiPullWindow = new FateGrinderMultiPullWindow());
		this.windowSystem.AddWindow(this.fateGrinderWindow = new FateGrinderWindow(automation, fateGrinderMultiPullWindow));
		this.windowSystem.AddWindow(this.leveDebugWindow = new LeveDebugWindow(automation));
#endif
		AutoDutyIpc.Init();
		RotationControl.Init();
		this.configHost = new ConfigHost(pluginInterface, Svc.Framework, Svc.NotificationManager, store, this.windowSystem);
		ZodiacCommands.Enable();
		Service.Interface.UiBuilder.Draw += this.OnDraw;
		Service.Interface.UiBuilder.OpenMainUi += this.OpenMainWindow;
		Service.Interface.UiBuilder.OpenConfigUi += this.OpenMainWindow;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Service.Interface.UiBuilder.Draw -= this.OnDraw;
		Service.Interface.UiBuilder.OpenMainUi -= this.OpenMainWindow;
		Service.Interface.UiBuilder.OpenConfigUi -= this.OpenMainWindow;
		ZodiacCommands.Disable();
		Svc.Framework.Update -= animus.WaitForBetweenAreasAndExecute;
		animus.Dispose();
		RotationControl.Dispose();
		targetWindow.Dispose();
		this.novusManager.Dispose();
		this.braveManager.Dispose();
		Service.BonusLightManager.Dispose();
		this.configHost.Dispose();
		this.windowSystem.RemoveAllWindows();
		M3.Dispose();
		ECommons.ECommonsMain.Dispose();
	}
#if DEBUG
	internal void OpenFateGrinderWindow()
		=> fateGrinderWindow.OpenAndRestore();

	internal void OpenFateDebugWindow()
		=> fateDebugWindow.OpenAndRestore();

	internal void OpenLeveDebugWindow()
		=> leveDebugWindow.OpenAndRestore();

	internal void SelectDebugLeve(uint leveId)
		=> leveDebugWindow.SelectLeve(leveId);
#endif

	internal void OpenMainWindow()
		=> this.mainWindow.OpenAndRestore();

	internal void OpenTargetWindow()
		=> targetWindow.OpenAndRestore();

	private void OnDraw()
	{
		M3Appearance.ApplyDensity();
		M3.BeginFrame();
		this.configHost.BeforeDraw();
		this.windowSystem.Draw();
		this.configHost.AfterDraw();
	}

	/// <summary>
	/// Print a message.
	/// </summary>
	/// <param name="message">Message to send.</param>
	public void PrintMessage(SeString message)
	{
		var sb = new SeStringBuilder()
			.AddUiForeground("[ZodiacBuddyReborn] ", 45)
			.Append(message);

		Service.ChatGui.Print(new XivChatEntry
		{
			Type = Service.Configuration.ChatType,
			Message = sb.BuiltString,
		});
	}

	public void PrintStepProgress(string message)
	{
		if (Service.Configuration.BraveEchoTarget)
		{
			PrintMessage(message);
		}
	}

	public void PrintStepProgress(SeString message)
	{
		if (Service.Configuration.BraveEchoTarget)
		{
			PrintMessage(message);
		}
	}

	/// <summary>
	/// Print an error message.
	/// </summary>
	/// <param name="message">Message to send.</param>
	public static void PrintError(string message)
		=> Service.ChatGui.PrintError($"[ZodiacBuddyReborn] {message}");
}
