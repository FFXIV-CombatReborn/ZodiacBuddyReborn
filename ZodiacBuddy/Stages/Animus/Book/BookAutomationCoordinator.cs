using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System;
using System.Collections.Generic;
using ZodiacBuddy.Engine.Leves;
using ZodiacBuddy.Stages.Animus.Data;

namespace ZodiacBuddy.Stages.Animus.Book;

internal readonly record struct BookWorkSelection(
	BookObjectiveKind Kind,
	IBraveObjectiveDefinition Target,
	bool FateProbe,
	bool LeveReroll);

internal sealed class BookAutomationCoordinator
{
	private readonly int enemyBatchSize;
	private readonly int fateTerritoryDwellSeconds;

	internal BookAutomationCoordinator(int enemyBatchSize, int fateTerritoryDwellSeconds)
	{
		this.enemyBatchSize = enemyBatchSize;
		this.fateTerritoryDwellSeconds = fateTerritoryDwellSeconds;
	}

	internal BookPlannerState State { get; } = new();

	internal unsafe void Reset(RelicNote* relicNote, BraveBook book)
	{
		State.FateProbedSlots.Clear();
		State.UnavailableLeveIds.Clear();
		State.UnavailableRerollLeveIds.Clear();
		State.FateSweepPending = HasIncompleteFates(relicNote, book);
		State.CurrentFateProbe = false;
		State.CurrentLeveReroll = false;
		State.EnemyBatchCompleted = 0;
		State.EnemyBatchTerritory = 0;
		State.LeveOfferGeneration = 1;
		State.LastBlockedLeveIssuer = string.Empty;
		State.FateTerritoryDwellUntil = DateTime.MinValue;
		State.PlannerBlockReason = string.Empty;
		State.FateGrindingActive = false;
		State.FateGrindingFillerId = 0;
		State.FateGrindingAttempts = 0;
		State.FateGrindingStatus = string.Empty;
		State.FateGrindingLastResult = ZodiacBuddy.Engine.Fates.FateExecutionResult.None;
		State.FateGrindingBackoffUntil.Clear();
		Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] Planner initialized fateSweepPending={State.FateSweepPending} enemyBatchSize={enemyBatchSize} fateTerritoryDwell={fateTerritoryDwellSeconds}s leveOfferGeneration={State.LeveOfferGeneration}.");
	}

	internal unsafe void HandleCompletedWork(RelicNote* relicNote, BraveBook book, BookObjectiveKind kind, IBraveObjectiveDefinition target)
	{
		switch (kind)
		{
			case BookObjectiveKind.Fate:
			RequestFateSweepIfNeeded(relicNote, book, "required FATE completed");
			break;
			case BookObjectiveKind.Dungeon:
			RequestFateSweepIfNeeded(relicNote, book, "dungeon work unit completed");
			break;
			case BookObjectiveKind.Enemy:
			if (HasIncompleteFates(relicNote, book))
			{
				State.EnemyBatchCompleted++;
				if (State.EnemyBatchTerritory == 0)
				{
					State.EnemyBatchTerritory = target.Position.TerritoryType.RowId;
				}

				if (State.EnemyBatchCompleted >= enemyBatchSize)
				{
					RequestFateSweep(relicNote, book, $"enemy batch reached {enemyBatchSize} objectives");
				}
			}
			break;
			case BookObjectiveKind.Leve:
			InvalidateLeveOfferGeneration("book leve completed");
			RequestFateSweepIfNeeded(relicNote, book, "leve work unit completed");
			break;
		}
	}

	internal void InvalidateLeveOfferGeneration(string reason)
	{
		State.LeveOfferGeneration++;
		State.UnavailableLeveIds.Clear();
		State.UnavailableRerollLeveIds.Clear();
		State.LastBlockedLeveIssuer = string.Empty;
		Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] Leve offerings invalidated after {reason}; offerGeneration={State.LeveOfferGeneration}.");
	}

	internal unsafe void RequestFateSweepIfNeeded(RelicNote* relicNote, BraveBook book, string reason)
	{
		if (HasIncompleteFates(relicNote, book))
		{
			RequestFateSweep(relicNote, book, reason);
		}
	}

	internal unsafe void RequestFateSweep(RelicNote* relicNote, BraveBook book, string reason)
	{
		if (!HasIncompleteFates(relicNote, book))
		{
			State.FateSweepPending = false;
			State.FateProbedSlots.Clear();
			State.FateTerritoryDwellUntil = DateTime.MinValue;
			return;
		}

		State.FateSweepPending = true;
		State.FateProbedSlots.Clear();
		State.FateTerritoryDwellUntil = DateTime.MinValue;
		State.EnemyBatchCompleted = 0;
		State.EnemyBatchTerritory = 0;
		Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] FATE sweep requested reason='{reason}'.");
	}

	internal void BeginFateTerritoryDwellWait()
	{
		if (State.FateTerritoryDwellUntil != DateTime.MinValue)
		{
			return;
		}

		State.FateTerritoryDwellUntil = DateTime.Now.AddSeconds(fateTerritoryDwellSeconds);
		State.AutomationStatus = "No deterministic book work remains; waiting for required FATEs before another zone sweep.";
		Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] No deterministic work remains. Waiting {fateTerritoryDwellSeconds}s in the current territory before sweeping remaining FATE zones again.");
		Service.Plugin.PrintStepProgress($"No required FATE is active. Waiting {fateTerritoryDwellSeconds}s before checking the remaining FATE zones again.");
	}

	internal unsafe bool TrySelectNextWork(RelicNote* relicNote, BraveBook book, out BookWorkSelection selection)
	{
		State.PlannerBlockReason = string.Empty;
		var hasIncompleteFates = HasIncompleteFates(relicNote, book);

		if (hasIncompleteFates && State.FateSweepPending)
		{
			if (TryGetNextFateProbe(relicNote, book, out var fateTarget))
			{
				selection = new(BookObjectiveKind.Fate, fateTarget, true, false);
				return true;
			}

			CompleteFateSweep();
		}

		foreach (var candidate in book.Dungeons)
		{
			if (candidate.DungeonSlot is >= 0 and <= 2 && !relicNote->IsDungeonComplete(candidate.DungeonSlot))
			{
				selection = new(BookObjectiveKind.Dungeon, candidate, false, false);
				return true;
			}
		}

		List<EnemyObjectiveDefinition> incompleteEnemies = new List<EnemyObjectiveDefinition>();
		foreach (var candidate in book.Enemies)
		{
			if (candidate.MonsterSlot is >= 0 and <= 9 && relicNote->GetMonsterProgress(candidate.MonsterSlot) < 3)
			{
				incompleteEnemies.Add(candidate);
			}
		}

		if (incompleteEnemies.Count > 0)
		{
			if (hasIncompleteFates && State.EnemyBatchCompleted >= enemyBatchSize)
			{
				RequestFateSweep(relicNote, book, "enemy work-unit cadence");
				return TrySelectNextWork(relicNote, book, out selection);
			}

			var enemyTarget = SelectNextEnemy(incompleteEnemies);
			if (State.EnemyBatchCompleted == 0 || State.EnemyBatchTerritory == 0)
			{
				State.EnemyBatchTerritory = enemyTarget.Position.TerritoryType.RowId;
			}

			selection = new(BookObjectiveKind.Enemy, enemyTarget, false, false);
			return true;
		}

		if (hasIncompleteFates && State.EnemyBatchCompleted > 0)
		{
			RequestFateSweep(relicNote, book, "enemy objectives exhausted before the normal batch size");
			return TrySelectNextWork(relicNote, book, out selection);
		}

		List<LeveObjectiveDefinition> incompleteBookLeves = new List<LeveObjectiveDefinition>();
		foreach (var candidate in book.Leves)
		{
			if (candidate.LeveId != 0 && candidate.LeveSlot is >= 0 and <= 2 && !relicNote->IsLeveComplete(candidate.LeveSlot))
			{
				incompleteBookLeves.Add(candidate);
			}
		}

		if (TrySelectBookLeve(incompleteBookLeves, out var bookLeve))
		{
			selection = new(BookObjectiveKind.Leve, bookLeve, false, false);
			return true;
		}

		if (incompleteBookLeves.Count > 0)
		{
			if (TrySelectRerollLeve(book, out var target))
			{
				selection = new(BookObjectiveKind.Leve, target, false, true);
				Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] All remaining book leves are unavailable in offerGeneration={State.LeveOfferGeneration}; selecting known supported reroll LeveId={target.LeveId} name='{target.Name}' issuer='{target.Issuer}'.");
				return true;
			}

			State.PlannerBlockReason = $"All remaining book leves are unavailable in offer generation {State.LeveOfferGeneration}, and no untried known supported leve remains to force a reroll.";
		}

		selection = default;
		return false;
	}

	internal unsafe bool IsFateOnlyRemainder(RelicNote* relicNote, BraveBook book)
	{
		foreach (var candidate in book.Enemies)
		{
			if (candidate.MonsterSlot is >= 0 and <= 9 && relicNote->GetMonsterProgress(candidate.MonsterSlot) < 3)
			{
				return false;
			}
		}

		foreach (var candidate in book.Dungeons)
		{
			if (candidate.DungeonSlot is >= 0 and <= 2 && !relicNote->IsDungeonComplete(candidate.DungeonSlot))
			{
				return false;
			}
		}

		foreach (var candidate in book.Leves)
		{
			if (candidate.LeveId != 0 && candidate.LeveSlot is >= 0 and <= 2 && !relicNote->IsLeveComplete(candidate.LeveSlot))
			{
				return false;
			}
		}

		return HasIncompleteFates(relicNote, book);
	}

	internal unsafe bool HasIncompleteFates(RelicNote* relicNote, BraveBook book)
	{
		foreach (var candidate in book.Fates)
		{
			if (candidate.FateId != 0
				&& candidate.FateSlot is >= 0 and <= 2
				&& !relicNote->IsFateComplete(candidate.FateSlot))
			{
				return true;
			}
		}

		return false;
	}

	internal unsafe bool TryGetActionableIncompleteFateInCurrentTerritory(
		RelicNote* relicNote,
		BraveBook book,
		Func<FateObjectiveDefinition, bool> isActionable,
		out FateObjectiveDefinition target)
	{
		foreach (var candidate in book.Fates)
		{
			if (candidate.FateId == 0
				|| candidate.FateSlot is < 0 or > 2
				|| relicNote->IsFateComplete(candidate.FateSlot)
				|| !isActionable(candidate))
			{
				continue;
			}

			target = candidate;
			return true;
		}

		target = default;
		return false;
	}

	private void CompleteFateSweep()
	{
		State.FateSweepPending = false;
		List<int> checkedSlots = [.. State.FateProbedSlots];
		checkedSlots.Sort();
		Service.PluginLog.Verbose($"[ZodiacBuddy/BOOK] FATE sweep completed with no currently actionable required FATEs; checkedSlots=[{string.Join(",", checkedSlots)}].");
	}

	private bool TrySelectBookLeve(List<LeveObjectiveDefinition> candidates, out LeveObjectiveDefinition selected)
	{
		selected = default;
		var bestScore = -1;
		foreach (var candidate in candidates)
		{
			if (State.UnavailableLeveIds.Contains(candidate.LeveId))
			{
				continue;
			}

			var score = GetLevePreferenceScore(candidate);
			if (score > bestScore)
			{
				selected = candidate;
				bestScore = score;
			}
		}

		return bestScore >= 0;
	}

	private bool TrySelectRerollLeve(BraveBook book, out LeveObjectiveDefinition selected)
	{
		selected = default;
		var bestScore = -1;
		foreach (var candidate in BraveBook.GetAllLeveTargets())
		{
			if (State.UnavailableRerollLeveIds.Contains(candidate.LeveId)
				|| IsBookLeve(book, candidate.LeveId)
				|| !LeveExecutionProfiles.TryGet(candidate.LeveId, out _))
			{
				continue;
			}

			var score = GetLevePreferenceScore(candidate);
			if (score > bestScore)
			{
				selected = candidate;
				bestScore = score;
			}
		}

		return bestScore >= 0;
	}

	private int GetLevePreferenceScore(LeveObjectiveDefinition candidate)
	{
		var score = candidate.ZoneId == Service.ClientState.TerritoryType ? 1 : 0;
		if (!string.IsNullOrEmpty(State.LastBlockedLeveIssuer) && candidate.Issuer == State.LastBlockedLeveIssuer)
		{
			score += 2;
		}

		return score;
	}

	private static bool IsBookLeve(BraveBook book, uint leveId)
	{
		foreach (var leve in book.Leves)
		{
			if (leve.LeveId == leveId)
			{
				return true;
			}
		}

		return false;
	}

	private unsafe bool TryGetNextFateProbe(RelicNote* relicNote, BraveBook book, out FateObjectiveDefinition target)
	{
		FateObjectiveDefinition? fallback = null;
		foreach (var candidate in book.Fates)
		{
			if (candidate.FateId == 0
				|| candidate.FateSlot is < 0 or > 2
				|| relicNote->IsFateComplete(candidate.FateSlot)
				|| State.FateProbedSlots.Contains(candidate.FateSlot))
			{
				continue;
			}

			if (candidate.Position.TerritoryType.RowId == Service.ClientState.TerritoryType)
			{
				target = candidate;
				return true;
			}

			fallback ??= candidate;
		}

		if (fallback.HasValue)
		{
			target = fallback.Value;
			return true;
		}

		target = default;
		return false;
	}

	private EnemyObjectiveDefinition SelectNextEnemy(List<EnemyObjectiveDefinition> candidates)
	{
		if (State.EnemyBatchTerritory != 0 && TryGetFirstEnemyInTerritory(candidates, State.EnemyBatchTerritory, out var batchCandidate))
		{
			return batchCandidate;
		}

		if (TryGetFirstEnemyInTerritory(candidates, Service.ClientState.TerritoryType, out var localCandidate))
		{
			return localCandidate;
		}

		Dictionary<uint, int> countByTerritory = [];
		foreach (var candidate in candidates)
		{
			var territory = candidate.Position.TerritoryType.RowId;
			countByTerritory[territory] = countByTerritory.GetValueOrDefault(territory) + 1;
		}

		var bestTerritory = 0u;
		var bestCount = 0;
		foreach (var (territory, count) in countByTerritory)
		{
			if (count > bestCount || (count == bestCount && territory < bestTerritory))
			{
				bestTerritory = territory;
				bestCount = count;
			}
		}

		return TryGetFirstEnemyInTerritory(candidates, bestTerritory, out var selected) ? selected : candidates[0];
	}

	private static bool TryGetFirstEnemyInTerritory(List<EnemyObjectiveDefinition> candidates, uint territoryId, out EnemyObjectiveDefinition selected)
	{
		foreach (var candidate in candidates)
		{
			if (candidate.Position.TerritoryType.RowId == territoryId)
			{
				selected = candidate;
				return true;
			}
		}

		selected = default;
		return false;
	}
}
