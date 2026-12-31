namespace ZodiacBuddy.Integrations.Rotation;

internal interface IRotationBackend
{
	string Name { get; }

	bool Enabled { get; }

	bool Active { get; }

	bool TryStartManual();

	bool TryStartAuto(RotationTargeting targeting);

	void Stop();

	void Relinquish();
}
