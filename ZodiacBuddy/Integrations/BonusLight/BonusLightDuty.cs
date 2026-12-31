using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace ZodiacBuddy.Integrations.BonusLight;

/// <summary>
/// Define a duty susceptible to have the light bonus.
/// </summary>
public class BonusLightDuty
{
	// key: Territory ID
	private static readonly Dictionary<uint, BonusLightDuty> Dataset = BuildDataset([
        #pragma warning disable format,SA1008,SA1025
        // Hard Trials and Urth's Fount
        ( 59, 16), // the Bowl of Embers (Hard)
        ( 61, 16), // the Howling Eye (Hard)
        ( 60, 16), // the Navel (Hard)
        ( 66, 16), // Thornmarch (Hard)
        ( 72, 16), // the Whorleater (Hard)
        ( 77, 16), // the Striking Tree (Hard)
        ( 79, 16), // the Akh Afah Amphitheatre (Hard)
        ( 82, 16), // Urth's Fount
        (830, 16), // The Porta Decumana

        // Raids
        ( 93, 32), // the Binding Coil of Bahamut - Turn 1
        ( 94, 32), // the Binding Coil of Bahamut - Turn 2
        ( 96, 16), // the Binding Coil of Bahamut - Turn 4
        ( 97, 32), // the Binding Coil of Bahamut - Turn 5
        ( 98, 32), // the Second Coil of Bahamut - Turn 1
        ( 99, 32), // the Second Coil of Bahamut - Turn 2
        (100, 32), // the Second Coil of Bahamut - Turn 3
        (101, 32), // the Second Coil of Bahamut - Turn 4
        (103, 32), // the Second Coil of Bahamut (Savage) - Turn 1
        (104, 32), // the Second Coil of Bahamut (Savage) - Turn 2
        (105, 32), // the Second Coil of Bahamut (Savage) - Turn 3
        (106, 32), // the Second Coil of Bahamut (Savage) - Turn 4
        (107, 32), // the Final Coil of Bahamut - Turn 1
        (108, 32), // the Final Coil of Bahamut - Turn 2
        (109, 32), // the Final Coil of Bahamut - Turn 3
        (110, 32), // the Final Coil of Bahamut - Turn 4

        // Extreme Trials
        ( 68, 16), // the Minstrel's Ballad: Ultima's Bane
        ( 63, 32), // the Bowl of Embers (Extreme)
        ( 65, 16), // the Howling Eye (Extreme)
        ( 64, 32), // the Navel (Extreme)
        ( 67, 32), // Thornmarch (Extreme)
        ( 73, 32), // the Whorleater (Extreme)
        ( 78, 32), // the Striking Tree (Extreme)
        ( 80, 32), // the Akh Afah Amphitheatre (Extreme)

        // Dungeons
        (  4, 48), // Sastasha
        (  2, 48), // The Tam-Tara Deepcroft
        (  3, 48), // Copperbell Mines
        (  7, 48), // Halatali
        (  1, 48), // The Thousand Maws of Toto-Rak
        (  6, 48), // Haukke Manor
        (  8, 48), // Brayflox's Longstop
        (  9, 48), // The Sunken Temple of Qarn
        ( 12, 48), // Cutter's Cry
        ( 11, 48), // Stone Vigil
        ( 13, 48), // Dzemael Darkhold
        (  5, 48), // Aurum Vale
        ( 10, 48), // the Wanderer's Palace
        ( 15, 48), // Castrum Meridianum
        ( 16, 48), // the Praetorium
        ( 14, 48), // Amdapor Keep
        ( 17, 48), // Pharos Sirius
        ( 18, 48), // Copperbell Mines (Hard)
        ( 19, 48), // Haukke Manor (Hard)
        ( 22, 48), // the Lost City of Amdapor
        ( 21, 48), // Halatali (Hard)
        ( 20, 32), // Brayflox's Longstop (Hard)
        ( 23, 48), // Hullbreaker Isle
        ( 24, 48), // the Tam-Tara Deepcroft (Hard)
        ( 25, 48), // the Stone Vigil (Hard)
        ( 27, 48), // Snowcloak
        ( 28, 48), // Sastasha (Hard)
        ( 26, 48), // the Sunken Temple of Qarn (Hard)
        ( 32, 48), // the Keeper of the Lake
        ( 30, 48), // the Wanderer's Palace (Hard)
        ( 29, 48), // Amdapor Keep (Hard)

        // PVP
        (127, 48), // The Borderland Ruins (Secure)

        // Alliance Raids
        (111, 96), // The World of Darkness
        ( 92, 48), // Labyrinth of the Ancients
        (102, 96), // Syrcus Tower
        #pragma warning restore format,SA1008,SA1025
    ]);

	private BonusLightDuty(string dutyName, uint defaultLightIntensity)
	{
		this.DutyName = dutyName;
		this.DefaultLightIntensity = defaultLightIntensity;
	}

	/// <summary>
	/// Gets the name of the duty.
	/// </summary>
	public string DutyName { get; }

	/// <summary>
	/// Gets the default light intensity of the duty.
	/// </summary>
	public uint DefaultLightIntensity { get; }

	/// <summary>
	/// Gets the value associated with the specified key.
	/// </summary>
	/// <param name="territoryId">Territory ID.</param>
	/// <returns>Novus duty data.</returns>
	public static BonusLightDuty GetValue(uint territoryId)
		=> Dataset[territoryId];

	/// <summary>
	/// Gets the value associated with the specified key.
	/// </summary>
	/// <param name="territoryId">Territory ID.</param>
	/// <param name="duty">Novus duty data.</param>
	/// <returns>True if the duty was found, otherwise false.</returns>
	public static bool TryGetValue(uint territoryId, out BonusLightDuty? duty)
		=> Dataset.TryGetValue(territoryId, out duty);

	/// <summary>
	/// Gets BonusLightDuty list.
	/// </summary>
	/// <returns>Dataset of the BonusLightDuty.</returns>
	public static Dictionary<uint, BonusLightDuty> GetDataset() => Dataset;

	private static Dictionary<uint, BonusLightDuty> BuildDataset(ReadOnlySpan<(uint ContentId, uint LightIntensity)> duties)
	{
		var contents = Service.DataManager.Excel.GetSheet<ContentFinderCondition>();
		Dictionary<uint, BonusLightDuty> dataset = new(duties.Length);
		foreach (var (contentId, lightIntensity) in duties)
		{
			var content = contents.GetRow(contentId);
			dataset[content.TerritoryType.RowId] = new BonusLightDuty(content.Name.ExtractText(), lightIntensity);
		}

		return dataset;
	}
}
