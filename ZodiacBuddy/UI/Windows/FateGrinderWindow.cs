using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons.GameHelpers;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;
using ZodiacBuddy.Engine.Fates;
using ZodiacBuddy.Stages.Animus;
using ZodiacBuddy.Stages.Animus.Data;

namespace ZodiacBuddy.UI.Windows;

internal sealed class FateGrinderWindow : M3PanelWindow
{
	private const int RsrRefreshMs = 1000;

	private static readonly Vector2 DefaultSize = new(720f, 620f);

	private static readonly WindowSizeConstraints DefaultLimits = new()
	{
		MinimumSize = new Vector2(380f, 320f),
		MaximumSize = new Vector2(4000f, 4000f),
	};

	private static readonly M3WindowAction[] StartActions = [new("##grinder_toggle", FontAwesomeIcon.Play, "Start grinder")];
	private static readonly M3WindowAction[] StopActions = [new("##grinder_toggle", FontAwesomeIcon.Pause, "Stop grinder")];

	private static readonly ConfigSetting<int> MinimumTimeSetting = ConfigSchema.Get<int>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MinimumTimeRemainingSeconds));
	private static readonly ConfigSetting<int> MaximumProgressSetting = ConfigSchema.Get<int>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MaximumProgressPercent));
	private static readonly ConfigSetting<bool> PreferBonusSetting = ConfigSchema.Get<bool>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.PreferBonusFates));
	private static readonly ConfigSetting<bool> UseTeleportsSetting = ConfigSchema.Get<bool>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.UseTeleportsWhenBeneficial));
	private static readonly ConfigSetting<bool> ExperimentalCombatSetting = ConfigSchema.Get<bool>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.ExperimentalCombat));
	private static readonly ConfigSetting<bool> MultiPullSetting = ConfigSchema.Get<bool>(ConfigNodes.FateGrinder, nameof(FateGrinderConfiguration.MultiPullEnabled));
	private static readonly ConfigSetting[] SelectionSettings = [MinimumTimeSetting, MaximumProgressSetting, PreferBonusSetting];

	private readonly AnimusAutomationFacade automation;
	private readonly FateGrinderMultiPullWindow multiPullWindow;
	private readonly List<ushort> sortedBlacklist = [];
	private FateGrindingSnapshot grinder;
	private bool generalActive;
	private bool canStart;
	private bool selectionOpen = true;
	private bool travelOpen = true;
	private bool combatOpen = true;
	private bool liveFatesOpen = true;
	private bool blacklistOpen;
	private HashSet<ushort>? sortedSource;
	private bool blacklistDirty = true;
	private int manualFateId;
	private bool rsrRestoreConflict;
	private string rsrRestoreMessage = string.Empty;
	private long nextRsrRefreshAt;
	private string rsrCurrentText = string.Empty;
	private bool rsrCurrentAvailable;

	internal FateGrinderWindow(AnimusAutomationFacade automation, FateGrinderMultiPullWindow multiPullWindow)
		: base("ZodiacBuddy FATE Grinder", "ZBR - FATE Grinder", DefaultSize, DefaultLimits)
	{
		this.automation = automation;
		this.multiPullWindow = multiPullWindow;
		AllowPinning = true;
		AllowClickthrough = true;
	}

	protected override M3WindowAction[] FoldedActions => generalActive ? StopActions : canStart ? StartActions : [];

	public override void Update()
	{
		grinder = automation.GetFateGrindingSnapshot();
		generalActive = grinder.Active && grinder.Mode == FateGrindingMode.General;
		canStart = !grinder.Active && IsExecutorTerminal(automation.GetFateDebugSnapshot().State);
	}

	protected override void OnFoldedAction(int index)
		=> ToggleGrinder();

	protected override void DrawContents()
	{
		DrawControls();
		DrawSelectionPolicy();
		DrawTravelPolicy();
		DrawCombatPolicy();
		DrawLiveFates();
		DrawBlacklist();
	}

	private void ToggleGrinder()
	{
		if (generalActive)
		{
			automation.StopGeneralFateGrinding();
		}
		else if (canStart)
		{
			_ = automation.StartGeneralFateGrinding();
		}
	}

	private void DrawControls()
	{
		using var card = M3Card.Begin("grinder_controls", "Grinder", FontAwesomeIcon.Fire, style: M3CardStyle.Elevated,
			subtitle: "Runs FATEs in the current territory.");

		M3Widgets.RowValue("State", grinder.Active ? grinder.Mode.ToString() : "Inactive");
		M3Widgets.RowValue("Territory", $"{Service.ClientState.TerritoryType}");
		M3Widgets.RowValue("Attempts", $"{grinder.FillerAttempts}");

		if (grinder.ActiveFillerFateId != 0)
		{
			M3Widgets.RowValue("Current FATE", $"{FateMetadata.GetName(grinder.ActiveFillerFateId)} [{grinder.ActiveFillerFateId}]");
		}

		if (!string.IsNullOrWhiteSpace(grinder.Status))
		{
			M3Widgets.RowValue("Status", grinder.Status);
		}

		if (grinder.LastResult.Kind != FateExecutionResultKind.None)
		{
			M3Widgets.RowValue("Last result", $"{grinder.LastResult.Kind} - {grinder.LastResult.Status}");
		}

		ImGui.Dummy(new Vector2(0f, M3.Space1));
		if (generalActive)
		{
			if (M3Widgets.Button("##stop_grinder", "Stop grinder", M3ButtonStyle.Danger, FontAwesomeIcon.Stop))
			{
				ToggleGrinder();
			}
		}
		else if (canStart)
		{
			if (M3Widgets.Button("##start_grinder", "Start grinder", M3ButtonStyle.Filled, FontAwesomeIcon.Play))
			{
				ToggleGrinder();
			}
		}
		else
		{
			M3Text.Draw(grinder.Active ? "Another FATE mode is active." : "The FATE executor is busy.", M3TextStyle.Muted, true);
		}
	}

	private void DrawSelectionPolicy()
	{
		using var card = M3ExpandableCard.Begin("##grinder_selection", "Selection", ref selectionOpen, FontAwesomeIcon.Filter);
		if (!card.Expanded)
		{
			return;
		}

		_ = SettingRows.Number(MinimumTimeSetting, "s");
		_ = SettingRows.Number(MaximumProgressSetting, "%");
		_ = SettingRows.Switch(PreferBonusSetting);

		if (M3Widgets.Button("##reset_selection", "Reset selection", M3ButtonStyle.Text, FontAwesomeIcon.Undo))
		{
			SettingRows.ResetWithUndo(SelectionSettings, "FATE selection reset to its defaults.");
		}
	}

	private void DrawTravelPolicy()
	{
		using var card = M3ExpandableCard.Begin("##grinder_travel", "Travel", ref travelOpen, FontAwesomeIcon.Route);
		if (!card.Expanded)
		{
			return;
		}

		var teleportDisabled = Service.Configuration.DisableTeleport;
		_ = SettingRows.Switch(UseTeleportsSetting, !teleportDisabled,
			teleportDisabled ? "Off because Disable teleport is on in the main window's General page." : null);
	}

	private void DrawCombatPolicy()
	{
		using var card = M3ExpandableCard.Begin("##grinder_combat", "Experimental combat", ref combatOpen, FontAwesomeIcon.Flask);
		if (!card.Expanded)
		{
			return;
		}

		var config = Service.Configuration.FateGrinder;
		_ = SettingRows.Switch(ExperimentalCombatSetting);

		if (RotationControl.Active == null)
		{
			_ = M3Widgets.Banner("##no_rotation", "Your rotation plugin isn't available. Check it on the main window's General page.", M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
		}

		var classJobId = Player.Object?.ClassJob.RowId ?? 0;
		_ = SettingRows.Switch(MultiPullSetting, description:
			$"{FateGrinderMultiPullProfiles.GetAbbreviation(classJobId)}: up to {FateGrinderMultiPullProfiles.GetPackSize(config, classJobId)} enemies within {config.EffectiveMultiPullRadius:F0}y.");

		if (M3SettingRow.NavigationRow("##configure_jobs", "Configure jobs", null, FontAwesomeIcon.SlidersH, FontAwesomeIcon.ChevronRight))
		{
			multiPullWindow.OpenAndRestore();
		}

		DrawRsrRestorePoint();
	}

	private void DrawRsrRestorePoint()
	{
		var backup = Service.Configuration.FateGrinder.RsrSettingsBackup;
		if (!backup.IsValid)
		{
			if (rsrRestoreMessage.Length > 0)
			{
				M3Text.Draw(rsrRestoreMessage, M3TextStyle.Muted, true);
			}

			return;
		}

		RefreshRsrStatus();
		M3Widgets.SectionLabel("Rotation Solver Reborn restore point");
		M3Text.Draw("An older version changed these settings in Rotation Solver Reborn. The grinder no longer needs that, so you can put yours back.", M3TextStyle.Muted, true);
		M3Widgets.RowValue("Current", rsrCurrentText, color: rsrCurrentAvailable ? M3.Scheme.OnSurface : M3.Scheme.OnSurfaceVariant);
		var forlorn = backup.HasForlornPrioritySnapshot
			? OnOff(backup.OriginalForlornPriority)
			: "unchanged";
		M3Widgets.RowValue("Yours",
			$"Hostile={backup.OriginalHostileType} | " +
			$"Ignore non-FATE={OnOff(backup.OriginalIgnoreNonFateInFate)} | Forlorn={forlorn}");

		if (generalActive)
		{
			M3Text.Draw("Stop the grinder to restore them.", M3TextStyle.Muted, true);
		}

		ImGui.Dummy(new Vector2(0f, M3.Space1));
		if (!rsrRestoreConflict)
		{
			if (M3Widgets.Button("##restore_rsr", "Restore RSR settings", icon: FontAwesomeIcon.Undo, enabled: !generalActive))
			{
				RestoreRsrSettings(false);
			}

			if (rsrRestoreMessage.Length > 0)
			{
				M3Text.Draw(rsrRestoreMessage, M3TextStyle.Muted, true);
			}

			return;
		}

		_ = M3Widgets.Banner("##restore_conflict", rsrRestoreMessage, M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
		if (M3Widgets.Button("##restore_anyway", "Restore anyway", M3ButtonStyle.Danger, enabled: !generalActive))
		{
			RestoreRsrSettings(true);
		}

		ImGui.SameLine(0f, M3.Space2);
		if (M3Widgets.Button("##keep_current", "Keep current", enabled: !generalActive))
		{
			FateGrinderRsrRestorePoint.KeepCurrentAndClearBackup();
			rsrRestoreConflict = false;
			rsrRestoreMessage = "Current RSR settings kept; restore point cleared.";
		}
	}

	private void RestoreRsrSettings(bool force)
	{
		var result = FateGrinderRsrRestorePoint.TryRestore(force, out rsrRestoreMessage);
		rsrRestoreConflict = result == FateGrinderRsrRestoreResult.Conflict;
		nextRsrRefreshAt = 0;
	}

	private void RefreshRsrStatus()
	{
		var now = Environment.TickCount64;
		if (now < nextRsrRefreshAt)
		{
			return;
		}

		nextRsrRefreshAt = now + RsrRefreshMs;
		rsrCurrentAvailable = FateGrinderRsrRestorePoint.TryReadCurrent(out var current, out var readError);
		rsrCurrentText = rsrCurrentAvailable
			? FateGrinderRsrRestorePoint.Format(current)
			: $"Unavailable ({readError})";
	}

	private void DrawLiveFates()
	{
		var live = automation.GetLiveFateDiagnostics();
		using var card = M3ExpandableCard.Begin("##grinder_live", "Live FATEs", ref liveFatesOpen, FontAwesomeIcon.MapMarkedAlt, badge: $"{live.Count}");
		if (!card.Expanded)
		{
			return;
		}

		if (live.Count == 0)
		{
			M3Text.Draw("No FATEs are up in this territory.", M3TextStyle.Muted, true);
			return;
		}

		foreach (var fate in live)
		{
			DrawLiveFate(fate);
			ImGui.Dummy(new Vector2(0f, M3.Space1));
		}
	}

	private void DrawLiveFate(in FateRuntimeDiagnostic fate)
	{
		using var id = ImRaii.PushId(fate.FateId);
		var blacklisted = Service.Configuration.FateGrinderBlacklist.Contains(fate.FateId);
		if (M3Widgets.IconToggle("##blacklist", FontAwesomeIcon.Ban, ref blacklisted, blacklisted ? "Allow this FATE again" : "Blacklist this FATE"))
		{
			SetBlacklisted(fate.FateId, blacklisted);
		}

		ImGui.SameLine(0f, M3.Space2);
		using var group = ImRaii.Group();
		var active = grinder.ActiveFillerFateId == fate.FateId;
		var distance = fate.Distance == float.MaxValue ? "?" : $"{fate.Distance:F1}y";
		var flags = fate.IsRequiredTarget
			? " | Book"
			: fate.IsKnownPrerequisite
				? " | Prerequisite"
				: string.Empty;
		M3Text.Draw($"{fate.Name} [{fate.FateId}]", active ? M3TextStyle.Accent : M3TextStyle.Body);
		M3Text.Draw($"{fate.State} {fate.Progress}% | {FormatRemainingTime(fate.TimeRemainingSeconds)} | {distance}{flags}{(active ? " | Active" : string.Empty)}", M3TextStyle.Muted);
	}

	private void DrawBlacklist()
	{
		RefreshSortedBlacklist();
		using var card = M3ExpandableCard.Begin("##grinder_blacklist", "Blacklist", ref blacklistOpen, FontAwesomeIcon.Ban, badge: $"{sortedBlacklist.Count}");
		if (!card.Expanded)
		{
			return;
		}

		M3Text.Draw("Only applies to optional and general FATEs. Required book work ignores this list.", M3TextStyle.Muted, true);
		_ = M3Widgets.NumberField("##manual_fate_id", ref manualFateId, M3Widgets.NumberFieldWidth(unit: "FATE ID"), min: 0, max: ushort.MaxValue, unit: "FATE ID");
		ImGui.SameLine(0f, M3.Space2);
		if (M3Widgets.Button("##add_fate", "Add", icon: FontAwesomeIcon.Plus, enabled: manualFateId > 0))
		{
			SetBlacklisted((ushort)manualFateId, true);
			manualFateId = 0;
		}

		if (sortedBlacklist.Count == 0)
		{
			M3Text.Draw("No FATEs are blacklisted.", M3TextStyle.Muted, true);
			return;
		}

		foreach (var fateId in sortedBlacklist)
		{
			if (M3Widgets.RowIconButton($"{FateMetadata.GetName(fateId)} [{fateId}]##blacklisted_{fateId}", FontAwesomeIcon.Trash, tooltip: "Remove from the blacklist"))
			{
				SetBlacklisted(fateId, false);
				break;
			}
		}
	}

	private void RefreshSortedBlacklist()
	{
		var blacklist = Service.Configuration.FateGrinderBlacklist;
		if (!blacklistDirty && ReferenceEquals(sortedSource, blacklist) && sortedBlacklist.Count == blacklist.Count)
		{
			return;
		}

		sortedSource = blacklist;
		sortedBlacklist.Clear();
		sortedBlacklist.AddRange(blacklist);
		sortedBlacklist.Sort(static (left, right) =>
		{
			var comparison = string.Compare(FateMetadata.GetName(left), FateMetadata.GetName(right), StringComparison.OrdinalIgnoreCase);
			return comparison != 0 ? comparison : left.CompareTo(right);
		});
		blacklistDirty = false;
	}

	private void SetBlacklisted(ushort fateId, bool blacklisted)
	{
		var changed = blacklisted
			? Service.Configuration.FateGrinderBlacklist.Add(fateId)
			: Service.Configuration.FateGrinderBlacklist.Remove(fateId);
		if (!changed)
		{
			return;
		}

		blacklistDirty = true;
		Service.Configuration.Save();
		Service.PluginLog.Verbose($"[ZodiacBuddy/FATE-GRINDER] FateId={fateId} '{FateMetadata.GetName(fateId)}' user blacklist={(blacklisted ? "enabled" : "disabled")}.");
	}

	private static string FormatRemainingTime(long seconds)
	{
		if (seconds < 0)
		{
			return "?";
		}

		TimeSpan remaining = TimeSpan.FromSeconds(seconds);
		return remaining.TotalHours >= 1
			? $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}"
			: $"{(int)remaining.TotalMinutes}:{remaining.Seconds:00}";
	}

	private static string OnOff(bool value) => value ? "On" : "Off";

	private static bool IsExecutorTerminal(FateAutomationState state)
		=> state is FateAutomationState.Idle
			or FateAutomationState.Completed
			or FateAutomationState.Unavailable
			or FateAutomationState.RetryLater
			or FateAutomationState.Failed
			or FateAutomationState.Preempted
			or FateAutomationState.Cancelled;
}
