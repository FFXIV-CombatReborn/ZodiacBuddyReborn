namespace ZodiacBuddy.Stages.Animus.Book;

internal enum BookAutomationState
{
	Idle,
	Running,
	Completed,
	Failed,
	Cancelled,
}

internal enum BookObjectiveKind
{
	None,
	Enemy,
	Dungeon,
	Fate,
	Leve,
}

internal readonly record struct BookAutomationSnapshot(
	BookAutomationState State,
	uint BookId,
	string BookName,
	BookObjectiveKind CurrentObjectiveKind,
	string CurrentObjective,
	string Status,
	int CompletedObjectives,
	int TotalObjectives);
