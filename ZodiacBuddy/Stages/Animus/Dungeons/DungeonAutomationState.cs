namespace ZodiacBuddy.Stages.Animus.Dungeons;

internal enum DungeonAutomationState
{
	Idle,
	AwaitingCompletion,
	AwaitingReturn,
	Complete,
	Failed,
	Cancelled,
}
