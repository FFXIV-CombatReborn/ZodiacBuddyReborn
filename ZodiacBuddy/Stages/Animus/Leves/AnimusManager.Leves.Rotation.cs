namespace ZodiacBuddy.Stages.Animus;

internal partial class AnimusManager
{
	private void StartLeveRotation()
		=> _leveRotation.Acquire();

	private void StopLeveRotation(string reason)
		=> _leveRotation.ReleaseNow(reason);
}
