using System;

namespace ZodiacBuddy.Configuration;

public sealed class FateGrinderRsrSettingsBackup
{
	public bool IsValid { get; set; }
	public string OriginalHostileType { get; set; } = string.Empty;
	public bool OriginalIgnoreNonFateInFate { get; set; }
	public string AppliedHostileType { get; set; } = string.Empty;
	public bool AppliedIgnoreNonFateInFate { get; set; }
	public bool OriginalForlornPriority { get; set; }
	public bool AppliedForlornPriority { get; set; }
	public bool HasForlornPrioritySnapshot { get; set; }
	public DateTime CapturedAt { get; set; } = DateTime.MinValue;

	internal void Clear()
	{
		IsValid = false;
		OriginalHostileType = string.Empty;
		OriginalIgnoreNonFateInFate = false;
		AppliedHostileType = string.Empty;
		AppliedIgnoreNonFateInFate = false;
		OriginalForlornPriority = false;
		AppliedForlornPriority = false;
		HasForlornPrioritySnapshot = false;
		CapturedAt = DateTime.MinValue;
	}
}
