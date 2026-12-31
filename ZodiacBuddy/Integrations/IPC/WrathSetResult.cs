namespace ZodiacBuddy.Integrations.IPC;

internal enum WrathSetResult
{
	Ignored = -1,
	Okay = 0,
	OkayWorking = 1,
	IpcDisabled = 10,
	InvalidLease = 11,
	BlacklistedLease = 12,
	Duplicate = 13,
	PlayerNotAvailable = 14,
	InvalidConfiguration = 15,
	InvalidValue = 16,
}
