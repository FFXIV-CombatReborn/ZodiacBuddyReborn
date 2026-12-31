namespace ZodiacBuddy.Integrations.IPC;

internal enum WrathDpsRotationMode
{
	Manual = 0,
	HighestMax = 1,
	LowestMax = 2,
	HighestCurrent = 3,
	LowestCurrent = 4,
	TankTarget = 5,
	Nearest = 6,
	Furthest = 7,
}
