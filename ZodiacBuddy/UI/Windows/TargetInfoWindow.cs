using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RebornMaterial;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.Engine.Leves;
using ZodiacBuddy.Stages.Animus;
using ZodiacBuddy.Stages.Animus.Book;
using ZodiacBuddy.Stages.Animus.Enemies;

namespace ZodiacBuddy.UI.Windows;

internal sealed class TargetInfoWindow : M3PanelWindow
{
	private const byte MonsterObjectiveRequiredProgress = 3;
	private const float ContentWidth = 420f;

	private static readonly Vector2 DefaultSize = new(340f, 240f);

	private static readonly WindowSizeConstraints DefaultLimits = new()
	{
		MinimumSize = new Vector2(260f, 80f),
		MaximumSize = new Vector2(1200f, 1200f),
	};

	private static readonly M3WindowAction[] StartActions = [new("##book_toggle", FontAwesomeIcon.Play, "Start book")];
	private static readonly M3WindowAction[] StopActions = [new("##book_toggle", FontAwesomeIcon.Pause, "Stop book")];

	private static readonly ConfigSetting<bool> AtmaManagerSetting = ConfigSchema.Get<bool>(ConfigNodes.Atma, nameof(PluginConfiguration.IsAtmaManagerEnabled));

	private readonly AnimusAutomationFacade automation;
	private BookAutomationSnapshot bookAutomation;

	internal TargetInfoWindow(AnimusAutomationFacade automation) : base("ZodiacBuddy Target Info", "ZBR - Target Info", DefaultSize, DefaultLimits)
	{
		this.automation = automation;
		AllowPinning = true;
		AllowClickthrough = true;
		BlocksGameInput = false;
		IsOpen = Service.Configuration.TargetInfoWindowWasOpen;
	}

	protected override bool AutoSizeToContent => true;

	protected override M3WindowAction[] FoldedActions => BookRunning ? StopActions : StartActions;

	private bool BookRunning => bookAutomation.State == BookAutomationState.Running;

	public override void OnOpen()
	{
		base.OnOpen();
		Service.Configuration.TargetInfoWindowWasOpen = true;
		Service.Configuration.Save();
	}

	public override void OnClose()
	{
		base.OnClose();
		Service.Configuration.TargetInfoWindowWasOpen = false;
		Service.Configuration.Save();
	}

	public void Dispose()
	{
		Service.Configuration.TargetInfoWindowWasOpen = IsOpen;
		Service.Configuration.Save();
	}

	public override void Update()
		=> bookAutomation = automation.GetBookAutomationSnapshot();

	protected override void OnFoldedAction(int index)
		=> ToggleBook();

	protected override void DrawContents()
	{
		SetAutoSizeContentWidth(ContentWidth * M3.Scale);

		_ = SettingRows.Switch(AtmaManagerSetting);

		var width = ImGui.GetContentRegionAvail().X;
		if (BookRunning
			? M3Widgets.Button("##stop_book", "Stop book", M3ButtonStyle.Danger, FontAwesomeIcon.Stop, width)
			: M3Widgets.Button("##start_book", "Start book", M3ButtonStyle.Filled, FontAwesomeIcon.Play, width))
		{
			ToggleBook();
		}

		ImGui.Dummy(new Vector2(0f, M3.Space1));

		var enemyAutomation = automation.GetEnemyAutomationSnapshot();
		if (bookAutomation.State != BookAutomationState.Idle)
		{
			DrawBookAutomationSummary(bookAutomation, enemyAutomation);
			return;
		}

		var leveAutomation = automation.GetLeveAutomationSnapshot();
		if (IsLeveAutomationActive(leveAutomation.State))
		{
			var leveLabel = !string.IsNullOrWhiteSpace(leveAutomation.TargetName)
				? leveAutomation.TargetName
				: $"LeveId={leveAutomation.LeveId}";
			using (M3Card.Begin("target_objective", "Leve", FontAwesomeIcon.Scroll, subtitle: leveLabel))
			{
				DrawActivity(leveAutomation.Status);
			}

			return;
		}

		if (enemyAutomation.State == EnemyAutomationState.Idle || string.IsNullOrWhiteSpace(enemyAutomation.TargetName))
		{
			M3Text.Draw("No objective selected.", M3TextStyle.Muted, true);
			return;
		}

		using (M3Card.Begin("target_objective", "Enemy", FontAwesomeIcon.Crosshairs, subtitle: enemyAutomation.TargetName))
		{
			DrawMonsterProgress(enemyAutomation);
			DrawNavigationStatus(enemyAutomation.NavigationState);
		}
	}

	private void ToggleBook()
	{
		if (BookRunning)
		{
			automation.CancelBookAutomation();
		}
		else
		{
			_ = automation.StartBookAutomation();
		}
	}

	private static void DrawBookAutomationSummary(BookAutomationSnapshot bookAutomation, EnemyAutomationSnapshot enemyAutomation)
	{
		using var card = M3Card.Begin("target_book", bookAutomation.BookName, FontAwesomeIcon.BookOpen);

		if (bookAutomation.TotalObjectives > 0)
		{
			M3Widgets.RowValue("Overall", $"{bookAutomation.CompletedObjectives} / {bookAutomation.TotalObjectives}");
			Vector2 barSize = new Vector2(ImGui.GetContentRegionAvail().X - M3Card.RightInset, 4f * M3.Scale);
			M3Widgets.LinearProgress(barSize, (float)bookAutomation.CompletedObjectives / bookAutomation.TotalObjectives);
			ImGui.Dummy(new Vector2(0f, M3.Space1));
		}
		else
		{
			M3Widgets.RowValue("Overall", "Unknown");
		}

		if (string.IsNullOrWhiteSpace(bookAutomation.CurrentObjective))
		{
			DrawActivity(bookAutomation.Status);
			return;
		}

		M3Widgets.RowValue("Objective", FormatBookObjective(bookAutomation.CurrentObjective));

		if (bookAutomation.CurrentObjectiveKind == BookObjectiveKind.Enemy)
		{
			DrawMonsterProgress(enemyAutomation);
			DrawNavigationStatus(enemyAutomation.NavigationState);
		}
		else if (bookAutomation.State == BookAutomationState.Running)
		{
			DrawActivity(bookAutomation.Status);
		}
	}

	private static void DrawActivity(string status)
	{
		if (!string.IsNullOrWhiteSpace(status))
		{
			M3Text.Draw(status, M3TextStyle.Muted, true);
		}
	}

	private static void DrawMonsterProgress(EnemyAutomationSnapshot enemyAutomation)
	{
		if (enemyAutomation.BookProgress is not byte bookProgress)
		{
			return;
		}

		if (bookProgress >= MonsterObjectiveRequiredProgress)
		{
			M3Widgets.RowValue("Progress", "Complete", color: M3.Scheme.Success);
		}
		else
		{
			M3Widgets.RowValue("Progress", $"{bookProgress} / {MonsterObjectiveRequiredProgress}");
		}

		if (enemyAutomation.PendingCredits > 0 && enemyAutomation.WaitingForBookCredit)
		{
			M3Widgets.RowValue("Waiting for book credit", $"{enemyAutomation.PendingCredits}");
		}
	}

	private static bool IsLeveAutomationActive(LeveAutomationState state)
		=> state is not (LeveAutomationState.Idle
			or LeveAutomationState.Complete
			or LeveAutomationState.Unavailable
			or LeveAutomationState.Failed);

	private static string FormatBookObjective(string objective)
	{
		var separator = objective.IndexOf(':');
		if (separator <= 0 || separator >= objective.Length - 1)
		{
			return objective;
		}

		return $"{objective[..separator]} - {objective[(separator + 1)..].TrimStart()}";
	}

	private static void DrawNavigationStatus(EnemyNavigationDisplayState navigationState)
	{
		var (status, color) = navigationState switch
		{
			EnemyNavigationDisplayState.NavmeshNotReady => ("Navmesh not ready", M3.Scheme.Error),
			EnemyNavigationDisplayState.GeneratingPath => ("Generating path...", M3.Scheme.Warning),
			EnemyNavigationDisplayState.Pathing => ("Pathing", M3.Scheme.Success),
			_ => (null, default(Vector4)),
		};

		if (status != null)
		{
			M3Widgets.RowValue("Navigation", status, color: color);
		}
	}
}
