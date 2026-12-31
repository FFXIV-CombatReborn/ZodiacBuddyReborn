using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace ZodiacBuddy.Stages.Animus.Data;

internal struct BraveBook
{
	private static readonly Dictionary<uint, BraveBook> Dataset = [];
	private static readonly FateObjectiveDefinition[] AllFateTargets;
	private static readonly LeveObjectiveDefinition[] AllLeveTargets;

	static BraveBook()
	{
		PopulateDataset();
		AllFateTargets = BuildAllFateTargets();
		AllLeveTargets = BuildAllLeveTargets();
	}

	public string Name { get; init; }

	public EnemyObjectiveDefinition[] Enemies { get; init; }

	public DungeonObjectiveDefinition[] Dungeons { get; init; }

	public FateObjectiveDefinition[] Fates { get; init; }

	public LeveObjectiveDefinition[] Leves { get; init; }

	public static BraveBook GetValue(uint bookId)
		=> Dataset[bookId];

	internal static bool TryGetValue(uint bookId, out BraveBook book)
		=> Dataset.TryGetValue(bookId, out book);

	internal static IReadOnlyList<FateObjectiveDefinition> GetAllFateTargets()
		=> AllFateTargets;

	internal static IReadOnlyList<LeveObjectiveDefinition> GetAllLeveTargets()
		=> AllLeveTargets;

	internal static bool TryGetFateTarget(uint fateId, out FateObjectiveDefinition target)
	{
		foreach (var candidate in AllFateTargets)
		{
			if (candidate.FateId == fateId)
			{
				target = candidate;
				return true;
			}
		}

		target = default;
		return false;
	}

	internal static bool TryGetLeveTarget(uint leveId, out LeveObjectiveDefinition target)
	{
		foreach (var candidate in AllLeveTargets)
		{
			if (candidate.LeveId == leveId)
			{
				target = candidate;
				return true;
			}
		}

		target = default;
		return false;
	}

	private static FateObjectiveDefinition[] BuildAllFateTargets()
	{
		HashSet<uint> seen = [];
		List<FateObjectiveDefinition> targets = [];
		foreach (var book in Dataset.Values)
		{
			foreach (var target in book.Fates)
			{
				if (target.FateId != 0 && seen.Add(target.FateId))
				{
					targets.Add(target);
				}
			}
		}

		targets.Sort(static (left, right) =>
		{
			var comparison = string.Compare(left.ZoneName, right.ZoneName, StringComparison.CurrentCulture);
			comparison = comparison != 0 ? comparison : string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
			return comparison != 0 ? comparison : left.FateId.CompareTo(right.FateId);
		});
		return [.. targets];
	}

	private static LeveObjectiveDefinition[] BuildAllLeveTargets()
	{
		HashSet<uint> seen = [];
		List<LeveObjectiveDefinition> targets = [];
		foreach (var book in Dataset.Values)
		{
			foreach (var target in book.Leves)
			{
				if (target.LeveId != 0 && seen.Add(target.LeveId))
				{
					targets.Add(target);
				}
			}
		}

		targets.Sort(static (left, right) =>
		{
			var comparison = string.Compare(left.ZoneName, right.ZoneName, StringComparison.CurrentCulture);
			comparison = comparison != 0 ? comparison : string.Compare(left.Issuer, right.Issuer, StringComparison.CurrentCulture);
			comparison = comparison != 0 ? comparison : string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
			return comparison != 0 ? comparison : left.LeveId.CompareTo(right.LeveId);
		});
		return [.. targets];
	}

	internal static bool TryGetLeveTarget(uint bookId, uint leveId, out LeveObjectiveDefinition target)
	{
		if (Dataset.TryGetValue(bookId, out var book))
		{
			foreach (var candidate in book.Leves)
			{
				if (candidate.LeveId == leveId)
				{
					target = candidate;
					return true;
				}
			}
		}

		target = default;
		return false;
	}

	private static void PopulateDataset()
	{
		try
		{
			var relicNoteSheet = Service.DataManager.GetExcelSheet<RelicNote>();

			foreach (var bookRow in relicNoteSheet)
			{
				if (!bookRow.EventItem.IsValid)
				{
					continue;
				}

				var eventItem = bookRow.EventItem.Value;

				var bookName = eventItem.Name.ExtractText();

				var enemyCount = bookRow.MonsterNoteTargetCommon.Count;
				var dungeonCount = bookRow.MonsterNoteTargetNM.Count;
				var fateCount = bookRow.Fate.Count;
				var leveCount = bookRow.Leve.Count;

				var braveBook = Dataset[bookRow.RowId] = new BraveBook
				{
					Name = bookName,
					Enemies = new EnemyObjectiveDefinition[enemyCount],
					Dungeons = new DungeonObjectiveDefinition[dungeonCount],
					Fates = new FateObjectiveDefinition[fateCount],
					Leves = new LeveObjectiveDefinition[leveCount],
				};

				for (var i = 0; i < enemyCount; i++)
				{
					var mntc = bookRow.MonsterNoteTargetCommon[i].Value;

					var zoneRow = mntc.PlaceNameZone[0].Value;
					var zoneName = zoneRow.Name.ExtractText();
					var zoneId = zoneRow.RowId;

					var locationName = mntc.PlaceNameLocation[0].Value.Name.ExtractText();

					var name = mntc.BNpcName.Value.Singular.ExtractText();

					var position = BraveBookLocationCatalog.GetMonsterPosition(mntc.RowId);

					braveBook.Enemies[i] = new EnemyObjectiveDefinition
					{
						Name = name,
						MonsterNoteTargetId = mntc.RowId,
						MonsterSlot = i,
						BNpcNameId = mntc.BNpcName.RowId,
						ZoneName = zoneName,
						ZoneId = zoneId,
						LocationName = locationName,
						Position = position,
					};
				}

				for (var i = 0; i < dungeonCount; i++)
				{
					var mntc = bookRow.MonsterNoteTargetNM[i].Value;

					var zoneRow = mntc.PlaceNameZone[0].Value;
					var zoneName = zoneRow.Name.ExtractText();
					var zoneId = zoneRow.RowId;

					var locationName = mntc.PlaceNameLocation[0].Value.Name.ExtractText();

					var name = mntc.BNpcName.Value.Singular;

					var position = BraveBookLocationCatalog.GetMonsterPosition(mntc.RowId);

					var cfcId = position.TerritoryType.Value.ContentFinderCondition.Value.RowId;

					braveBook.Dungeons[i] = new DungeonObjectiveDefinition
					{
						Name = name.ExtractText(),
						ZoneName = zoneName,
						ZoneId = zoneId,
						LocationName = locationName,
						Position = position,
						ContentsFinderConditionId = cfcId,
						DungeonSlot = i,
					};
				}

				for (var i = 0; i < fateCount; i++)
				{
					var fate = bookRow.Fate[i].Value;
					var fateId = fate.RowId;

					var position = BraveBookLocationCatalog.GetFatePosition(fateId);

					var zoneName = position.TerritoryType.Value.PlaceName.Value.Name.ExtractText();
					var zoneId = position.TerritoryType.RowId;

					var name = fate.Name;

					braveBook.Fates[i] = new FateObjectiveDefinition
					{
						Name = name.ExtractText(),
						ZoneName = zoneName,
						ZoneId = zoneId,
						LocationName = string.Empty,
						Position = position,
						FateId = fateId,
						FateSlot = i,
					};
				}

				for (var i = 0; i < leveCount; i++)
				{
					var leve = bookRow.Leve[i].Value;
					var leveId = leve.RowId;
					var leveName = leve.Name.ExtractText();

					var position = BraveBookLocationCatalog.GetLevePosition(leveId);
					var issuerName = BraveLeveCatalog.GetIssuer(leveId);

					var zoneName = position.TerritoryType.Value.PlaceName.Value.Name.ExtractText();
					var zoneId = position.TerritoryType.RowId;

					braveBook.Leves[i] = new LeveObjectiveDefinition
					{
						Name = leveName,
						Issuer = issuerName,
						ZoneName = zoneName,
						ZoneId = zoneId,
						LocationName = string.Empty,
						Position = position,
						LeveId = leveId,
						LeveSlot = i,
					};
				}
			}
		}
		catch (Exception ex)
		{
			Service.PluginLog.Error(ex, "[ZodiacBuddy/BOOK] An error occurred during plugin data load.");
			throw;
		}
	}
}
