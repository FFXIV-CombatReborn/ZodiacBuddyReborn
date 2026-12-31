using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Engine.Fates;
using ZodiacBuddy.Stages.Animus.Data;
using DalamudFateState = Dalamud.Game.ClientState.Fates.FateState;

namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private const int FateDiagnosticsRefreshMs = 250;
	private const uint InvalidFateObjectId = 0xE0000000;

	private long _nextFateDiagnosticsAt;
	private IReadOnlyList<FateRuntimeDiagnostic> _fateDiagnostics = [];

	private sealed class LiveFateActorTally
	{
		internal int Enemies;
		internal int Friendlies;
		internal int EventObjects;
		internal int Others;
		internal string? MotivationNpcSummary;
		internal string? ObjectiveNpcSummary;
		internal List<string> Actors { get; } = [];
	}

	internal IReadOnlyList<FateRuntimeDiagnostic> GetLiveFateDiagnostics()
	{
		var now = Environment.TickCount64;
		if (now >= _nextFateDiagnosticsAt)
		{
			_nextFateDiagnosticsAt = now + FateDiagnosticsRefreshMs;
			_fateDiagnostics = BuildLiveFateDiagnostics();
		}

		return _fateDiagnostics;
	}

	private unsafe List<FateRuntimeDiagnostic> BuildLiveFateDiagnostics()
	{
		var player = Player.Object;
		var currentFateId = GetCurrentFateId();
		HashSet<ushort> bookTargetIds = [];
		HashSet<ushort> prerequisiteIds = [];
		foreach (var target in BraveBook.GetAllFateTargets())
		{
			var targetId = checked((ushort)target.FateId);
			bookTargetIds.Add(targetId);
			var prerequisite = FateMetadata.GetPrerequisite(targetId);
			if (prerequisite != 0)
			{
				prerequisiteIds.Add(prerequisite);
			}
		}

		var manager = FateManager.Instance();
		List<IFate> liveFates = [];
		Dictionary<ushort, LiveFateActorTally> tallies = [];
		Dictionary<uint, ushort> motivationOwners = [];
		Dictionary<uint, ushort> objectiveOwners = [];
		foreach (var fate in Svc.Fates)
		{
			if (fate.FateId == 0 || !tallies.TryAdd(fate.FateId, new LiveFateActorTally()))
			{
				continue;
			}

			liveFates.Add(fate);
			var context = manager == null ? null : manager->GetFateById(fate.FateId);
			if (context == null)
			{
				continue;
			}

			if (context->MotivationNpc is not (0 or InvalidFateObjectId))
			{
				motivationOwners[context->MotivationNpc] = fate.FateId;
			}

			if (context->ObjectiveNpc is not (0 or InvalidFateObjectId))
			{
				objectiveOwners[context->ObjectiveNpc] = fate.FateId;
			}
		}

		if (liveFates.Count == 0)
		{
			return [];
		}

		TallyLiveFateActors(tallies, motivationOwners, objectiveOwners);

		List<FateRuntimeDiagnostic> result = new(liveFates.Count);
		foreach (var fate in liveFates)
		{
			var tally = tallies[fate.FateId];
			var context = manager == null ? null : manager->GetFateById(fate.FateId);
			var rule = context == null ? (byte)0 : context->Rule;
			var motivationNpcId = context == null ? 0u : context->MotivationNpc;
			var objectiveNpcId = context == null ? 0u : context->ObjectiveNpc;
			var sheetEventItemId = GetSheetFateEventItemId(fate.FateId);
			var eventItemId = context == null ? 0u : context->EventItem;
			var requiredEventItemId = context == null ? 0u : context->ReqEventItem;
			var turnInEventItemId = context == null ? 0u : context->TurnInEventItem;
			var markerCount = 0;
			var markerSummary = context == null ? "unavailable" : GetFateObjectiveMarkerSummary(context, out markerCount);
			var hasKnownSpecialHandling = rule is FateRuleCollect or FateRuleEscort or FateRuleDefend
				|| FateMetadata.IsEscort(fate.FateId)
				|| FateMetadata.GetPrimaryCombatTargetName(fate.FateId) != null
				|| FateMetadata.PrefersEventObjects(fate.FateId)
				|| FateMetadata.GetFallbackSpawnerName(fate.FateId) != null;
			result.Add(new FateRuntimeDiagnostic(
				fate.FateId,
				string.IsNullOrWhiteSpace(fate.Name.TextValue) ? FateMetadata.GetName(fate.FateId) : fate.Name.TextValue,
				fate.Description.TextValue,
				fate.Objective.TextValue,
				fate.State.ToString(),
				(int)fate.Progress,
				(int)fate.HandInCount,
				fate.StartTimeEpoch,
				fate.Duration,
				fate.TimeRemaining,
				fate.HasBonus,
				fate.Level,
				fate.MaxLevel,
				fate.IconId,
				fate.MapIconId,
				fate.TerritoryType.RowId,
				fate.Position,
				fate.Radius,
				player == null || fate.Position == Vector3.Zero ? float.MaxValue : Vector3.Distance(player.Position, fate.Position),
				currentFateId == fate.FateId,
				bookTargetIds.Contains(fate.FateId),
				prerequisiteIds.Contains(fate.FateId),
				hasKnownSpecialHandling,
				tally.Enemies,
				tally.Friendlies,
				tally.EventObjects,
				tally.Others,
				tally.Actors.Count == 0 ? "none currently loaded" : string.Join(" | ", tally.Actors),
				rule,
				GetFateRuleName(rule),
				context == null ? (ushort)0 : context->FateRuleEx,
				motivationNpcId,
				tally.MotivationNpcSummary ?? DescribeUnloadedFateObject(motivationNpcId),
				objectiveNpcId,
				tally.ObjectiveNpcSummary ?? DescribeUnloadedFateObject(objectiveNpcId),
				sheetEventItemId,
				GetFateEventItemCount(sheetEventItemId),
				eventItemId,
				GetFateEventItemCount(eventItemId),
				requiredEventItemId,
				GetFateEventItemCount(requiredEventItemId),
				turnInEventItemId,
				GetFateEventItemCount(turnInEventItemId),
				markerCount,
				markerSummary));
		}

		result.Sort(CompareFateDiagnostics);
		return result;
	}

	private static void TallyLiveFateActors(
		Dictionary<ushort, LiveFateActorTally> tallies,
		Dictionary<uint, ushort> motivationOwners,
		Dictionary<uint, ushort> objectiveOwners)
	{
		foreach (var obj in Svc.Objects)
		{
			if (motivationOwners.TryGetValue(obj.EntityId, out var motivationFateId))
			{
				tallies[motivationFateId].MotivationNpcSummary = DescribeLoadedFateObject(obj);
			}

			if (objectiveOwners.TryGetValue(obj.EntityId, out var objectiveFateId))
			{
				tallies[objectiveFateId].ObjectiveNpcSummary = DescribeLoadedFateObject(obj);
			}

			if (!tallies.TryGetValue(FateTargeting.GetFateId(obj), out var tally))
			{
				continue;
			}

			var name = string.IsNullOrWhiteSpace(obj.Name.TextValue) ? "<unnamed>" : obj.Name.TextValue;
			var icon = FateTargeting.GetNameplateIconId(obj);
			if (obj.ObjectKind == ObjectKind.EventObj)
			{
				tally.EventObjects++;
				tally.Actors.Add($"EventObj '{name}' entity={obj.EntityId} game={obj.GameObjectId} icon={icon} targetable={obj.IsTargetable} pos={FormatVector(obj.Position)}");
				continue;
			}

			if (obj is IBattleNpc npc)
			{
				var hostile = FateTargeting.IsAttackableEnemy(npc);
				if (hostile)
				{
					tally.Enemies++;
				}
				else
				{
					tally.Friendlies++;
				}

				tally.Actors.Add($"BattleNpc '{name}' entity={obj.EntityId} game={obj.GameObjectId} base={npc.BaseId} nameId={npc.NameId} icon={icon} targetable={obj.IsTargetable} hostile={hostile} pos={FormatVector(obj.Position)}");
				continue;
			}

			tally.Others++;
			tally.Actors.Add($"{obj.ObjectKind} '{name}' entity={obj.EntityId} game={obj.GameObjectId} icon={icon} targetable={obj.IsTargetable} pos={FormatVector(obj.Position)}");
		}
	}

	private static int CompareFateDiagnostics(FateRuntimeDiagnostic left, FateRuntimeDiagnostic right)
	{
		var comparison = right.IsCurrentFate.CompareTo(left.IsCurrentFate);
		if (comparison != 0)
		{
			return comparison;
		}

		var leftRunning = left.State == nameof(DalamudFateState.Running);
		var rightRunning = right.State == nameof(DalamudFateState.Running);
		comparison = rightRunning.CompareTo(leftRunning);
		if (comparison != 0)
		{
			return comparison;
		}

		comparison = left.Distance.CompareTo(right.Distance);
		return comparison != 0 ? comparison : left.FateId.CompareTo(right.FateId);
	}

	private static string GetFateRuleName(byte rule)
		=> rule switch
		{
			1 => "Normal",
			2 => "Collect",
			3 => "Escort",
			4 => "Defend",
			5 => "EventFate",
			6 => "Chase",
			7 => "ConcertedWorks",
			8 => "Fete",
			0 => "None",
			_ => $"Unknown({rule})",
		};

	private static string DescribeUnloadedFateObject(uint entityId)
		=> entityId is 0 or InvalidFateObjectId
			? "none"
			: $"entity={entityId} (not currently loaded)";

	private static string DescribeLoadedFateObject(IGameObject obj)
	{
		var name = string.IsNullOrWhiteSpace(obj.Name.TextValue) ? "<unnamed>" : obj.Name.TextValue;
		return $"{obj.ObjectKind} '{name}' entity={obj.EntityId} game={obj.GameObjectId} icon={FateTargeting.GetNameplateIconId(obj)} targetable={obj.IsTargetable} pos={FormatVector(obj.Position)}";
	}

	private static string FormatVector(Vector3 position)
		=> $"({position.X:F1},{position.Y:F1},{position.Z:F1})";

	private static uint GetSheetFateEventItemId(ushort fateId)
	{
		try
		{
			return Service.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Fate>().GetRow(fateId).EventItem.RowId;
		}
		catch
		{
			return 0;
		}
	}

	private static unsafe int GetFateEventItemCount(uint itemId)
	{
		if (itemId == 0)
		{
			return 0;
		}

		var inventory = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
		if (inventory == null)
		{
			return 0;
		}

		var keyItems = inventory->GetInventoryContainer(InventoryType.KeyItems);
		if (keyItems == null)
		{
			return 0;
		}

		var count = 0;
		for (var i = 0; i < keyItems->Size; i++)
		{
			var slot = keyItems->GetInventorySlot(i);
			if (slot != null && slot->ItemId == itemId)
			{
				count += (int)slot->Quantity;
			}
		}
		return count;
	}

	private static unsafe string GetFateObjectiveMarkerSummary(FateContext* context, out int count)
	{
		const int objectiveArrayOffset = 0x3D0;
		const int objectiveSize = 0x20;
		const int objectiveSlots = 32;
		count = 0;
		List<string> entries = new List<string>();
		var baseAddress = (byte*)context + objectiveArrayOffset;

		for (var i = 0; i < objectiveSlots; i++)
		{
			var entry = baseAddress + (i * objectiveSize);
			var iconId = *(uint*)(entry + 0x00);
			var targetMarkerLayoutId = *(uint*)(entry + 0x04);
			var position = *(Vector3*)(entry + 0x10);
			var flags = *(uint*)(entry + 0x1C);
			if (iconId == 0 && targetMarkerLayoutId == 0 && flags == 0 && position == Vector3.Zero)
			{
				continue;
			}

			count++;
			entries.Add($"#{i} icon={iconId} targetMarkerLayout={targetMarkerLayoutId} pos={FormatVector(position)} flags=0x{flags:X8}");
		}

		return entries.Count == 0 ? "none" : string.Join(" | ", entries);
	}
}
