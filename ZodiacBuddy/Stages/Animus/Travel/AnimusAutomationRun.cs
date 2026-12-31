using Dalamud.Plugin.Services;
using ECommons.Automation.LegacyTaskManager;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace ZodiacBuddy.Stages.Animus.Travel;

internal enum AnimusAutomationRunState
{
	Idle,
	Active,
	AwaitingNavmeshReadiness,
	AwaitingNavigationStart,
	GeneratingPath,
	FollowingPath,
	Arrived,
	Cancelled,
	Failed
}

internal enum AnimusNavigationResult
{
	Rejected,
	NavmeshUnavailable,
	NavmeshReadinessTimedOut,
	StartupTimedOut,
	StoppedBeforeArrival,
	Arrived,
	Cancelled
}

internal sealed class AnimusAutomationRun : IDisposable
{
	private const double NavmeshReadinessGraceSeconds = 30;
	private const double NavmeshBuildStallSeconds = 120;
	private const double NavmeshReadinessAbsoluteSeconds = 900;
	private const double NavmeshProgressLogSeconds = 15;
	private const double NavigationStartTimeoutSeconds = 10;
	private const double PathGenerationTimeoutSeconds = 90;
	private const double PathRequestRetryDelaySeconds = 1;
	private const int MaxPathRequestRetries = 3;
	private const int TimedOutCallbackGraceMs = 5000;
	private const float ArrivalDistance = 3f;
	private TaskManager _taskManager = CreateTaskManager();
	private long _nextRunId;
	private long _activeRunId;
	private long _readinessRunId;
	private DateTime _readinessGraceDeadline;
	private DateTime _readinessStallDeadline;
	private DateTime _readinessAbsoluteDeadline;
	private DateTime _readinessNextLogTime;
	private float _readinessProgress = float.NaN;
	private Action? _readinessCompleted;
	private Action<AnimusNavigationResult>? _readinessFailed;
	private long _navigationRunId;
	private Vector3 _navigationDestination;
	private DateTime _navigationStartDeadline;
	private Action<AnimusNavigationResult>? _navigationCompleted;
	private Func<bool>? _navigationPaused;
	private Func<CancellationToken, Task<List<Vector3>>>? _pathRequest;
	private Task<List<Vector3>>? _pathfindTask;
	private CancellationTokenSource? _pathfindCancellation;
	private DateTime _pathfindDeadline;
	private DateTime _pathRequestRetryAt;
	private int _pathRequestRetries;
	private bool _navigationFly;
	private float _navigationFlightClearance;
	private float _navigationArrivalDistance = ArrivalDistance;
	private bool _navigationOwned;
	private bool _disposed;

	private static TaskManager CreateTaskManager()
		=> new()
		{
			ShowDebug = false,
			TimeoutSilently = true,
		};

	public long ActiveRunId => _activeRunId;
	public bool HasActiveRun => _activeRunId != 0;
	public AnimusAutomationRunState State { get; private set; } = AnimusAutomationRunState.Idle;

	public long Start()
	{
		ThrowIfDisposed();
		Cancel();
		_activeRunId = ++_nextRunId;
		State = AnimusAutomationRunState.Active;
		return _activeRunId;
	}

	public bool IsActive(long runId)
		=> runId != 0 && runId == _activeRunId;

	public void Enqueue(Func<bool?> step)
		=> Enqueue(step, string.Empty);

	public void Enqueue(Action step)
		=> Enqueue(step, string.Empty);

	public void Enqueue(Action step, string name)
	{
		var runId = _activeRunId;
		if (runId == 0)
		{
			return;
		}

		_taskManager.Enqueue(() =>
		{
			if (IsActive(runId))
			{
				step();
			}
		}, name);
	}

	public void Enqueue(Func<bool?> step, string name)
	{
		var runId = _activeRunId;
		if (runId == 0)
		{
			return;
		}

		_taskManager.Enqueue(() => IsActive(runId) ? step() : true, name);
	}

	public void Enqueue(Func<bool?> step, int timeout, string name)
	{
		var runId = _activeRunId;
		if (runId == 0)
		{
			return;
		}

		_taskManager.Enqueue(() => IsActive(runId) ? step() : true, timeout, name);
	}

	public void Enqueue(Func<bool?> step, int timeout, Action timedOut, string name)
	{
		var runId = _activeRunId;
		if (runId == 0)
		{
			return;
		}

		DateTime? deadline = null;
		_taskManager.Enqueue(() =>
		{
			if (!IsActive(runId))
			{
				return true;
			}

			deadline ??= DateTime.Now.AddMilliseconds(timeout);
			var result = step();
			if (result == true || DateTime.Now < deadline.Value)
			{
				return result;
			}

			timedOut();
			return true;
		}, timeout + TimedOutCallbackGraceMs, name);
	}

	public void DelayNextImmediate(int milliseconds)
	{
		if (HasActiveRun)
		{
			_taskManager.DelayNextImmediate(milliseconds);
		}
	}

	public void WaitForNavmeshReadiness(Action completed, Action<AnimusNavigationResult> failed)
	{
		if (!HasActiveRun)
		{
			return;
		}

		StopNavmeshReadinessObserver();
		_readinessRunId = _activeRunId;
		_readinessCompleted = completed;
		_readinessFailed = failed;
		var now = DateTime.Now;
		_readinessGraceDeadline = now.AddSeconds(NavmeshReadinessGraceSeconds);
		_readinessStallDeadline = now.AddSeconds(NavmeshBuildStallSeconds);
		_readinessAbsoluteDeadline = now.AddSeconds(NavmeshReadinessAbsoluteSeconds);
		_readinessNextLogTime = now;
		_readinessProgress = float.NaN;

		if (!Navigation.Enabled)
		{
			CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshUnavailable, "no navigation plugin is loaded (NavReborn, MappingTheRealm or vnavmesh).");
			return;
		}

		try
		{
			if (Navigation.IsReady())
			{
				CompleteNavmeshReadiness();
				return;
			}
		}
		catch (Exception exception)
		{
			CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshUnavailable, $"{Navigation.ActivePluginName} readiness check failed: {exception.Message}");
			return;
		}

		State = AnimusAutomationRunState.AwaitingNavmeshReadiness;
		Svc.Framework.Update -= ObserveNavmeshReadiness;
		Svc.Framework.Update += ObserveNavmeshReadiness;
	}

	public bool TryStartNavigation(Vector3 destination, bool fly, Func<bool> paused, Action<AnimusNavigationResult> completed, float arrivalDistance = ArrivalDistance)
	{
		var allowNearbyLanding = fly && arrivalDistance >= ArrivalDistance;
		return BeginNavigation(
			cancel =>
			{
				var start = Player.Object?.Position ?? throw new InvalidOperationException("The player is unavailable.");
				return allowNearbyLanding
					? Navigation.PathfindNearCancelable(start, destination, true, cancel)
					: Navigation.PathfindCancelable(start, destination, fly, cancel);
			},
			destination,
			fly,
			0f,
			paused,
			completed,
			arrivalDistance);
	}

	public bool TryStartGroundGuidedFlight(Vector3 pathStart, Vector3 destination, float clearance, Func<bool> paused, Action<AnimusNavigationResult> completed)
		=> BeginNavigation(
			cancel => Navigation.PathfindCancelable(pathStart, destination, false, cancel),
			destination,
			true,
			clearance,
			paused,
			completed,
			ArrivalDistance);

	private bool BeginNavigation(
		Func<CancellationToken, Task<List<Vector3>>> pathRequest,
		Vector3 destination,
		bool fly,
		float flightClearance,
		Func<bool> paused,
		Action<AnimusNavigationResult> completed,
		float arrivalDistance)
	{
		if (!HasActiveRun)
		{
			return false;
		}

		ReplaceNavigation();
		if (IsAtDestination(destination, arrivalDistance))
		{
			State = AnimusAutomationRunState.Arrived;
			completed(AnimusNavigationResult.Arrived);
			return true;
		}

		_pathRequest = pathRequest;
		if (!TryRequestPath())
		{
			_pathRequest = null;
			State = AnimusAutomationRunState.Failed;
			completed(AnimusNavigationResult.Rejected);
			return false;
		}

		_navigationRunId = _activeRunId;
		_navigationDestination = destination;
		_navigationCompleted = completed;
		_navigationPaused = paused;
		_navigationFly = fly;
		_navigationFlightClearance = flightClearance;
		_navigationArrivalDistance = Math.Max(0.1f, arrivalDistance);
		_pathfindDeadline = DateTime.Now.AddSeconds(PathGenerationTimeoutSeconds);
		_pathRequestRetries = 0;
		_navigationOwned = true;
		State = AnimusAutomationRunState.GeneratingPath;
		Svc.Framework.Update -= ObserveNavigation;
		Svc.Framework.Update += ObserveNavigation;
		return true;
	}

	private bool TryRequestPath()
	{
		CancellationTokenSource cancellation = new CancellationTokenSource();
		try
		{
			_pathfindTask = _pathRequest!(cancellation.Token);
			_pathfindCancellation = cancellation;
			return true;
		}
		catch (Exception exception)
		{
			cancellation.Dispose();
			PluginLog.Verbose($"[ZodiacBuddy/NAV] Navigation path request failed: {exception.Message}");
			return false;
		}
	}

	private void ReleasePathRequest()
	{
		_pathfindTask = null;
		_pathfindCancellation?.Dispose();
		_pathfindCancellation = null;
	}

	public void ReplaceNavigation()
	{
		if (!_navigationOwned)
		{
			return;
		}

		StopOwnedProviderActivity();
		ClearOwnedNavigation();
		if (HasActiveRun)
		{
			State = AnimusAutomationRunState.Active;
		}
	}

	public void ClearPendingWork()
	{
		if (!HasActiveRun)
		{
			return;
		}

		StopNavmeshReadinessObserver();
		ReplaceNavigation();
		ResetTaskManager();
		State = AnimusAutomationRunState.Active;
	}

	private void ResetTaskManager()
	{
		if (!_taskManager.IsBusy)
		{
			return;
		}

#pragma warning disable CS0618
		_taskManager.Dispose();
#pragma warning restore CS0618
		_taskManager = CreateTaskManager();
	}

	public void Cancel()
		=> CancelCore(true);

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		CancelCore(false);
		_disposed = true;
	}

	private void CancelCore(bool resetTaskManager)
	{
		if (!HasActiveRun)
		{
			return;
		}

		StopNavmeshReadinessObserver();
		ReplaceNavigation();
		_activeRunId = 0;
		if (resetTaskManager)
		{
			ResetTaskManager();
		}
		State = AnimusAutomationRunState.Cancelled;
	}

	private void ObserveNavmeshReadiness(IFramework _)
	{
		if (!IsActive(_readinessRunId))
		{
			StopNavmeshReadinessObserver();
			return;
		}
		if (!Navigation.Enabled)
		{
			CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshUnavailable, "the navigation plugin was unloaded while waiting for navmesh readiness.");
			return;
		}

		try
		{
			if (Navigation.IsReady())
			{
				CompleteNavmeshReadiness();
				return;
			}

			var now = DateTime.Now;
			if (now >= _readinessAbsoluteDeadline)
			{
				CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshReadinessTimedOut, "navmesh readiness exceeded the absolute wait limit.");
				return;
			}

			var progress = Navigation.BuildProgress();
			if (progress >= 0)
			{
				if (float.IsNaN(_readinessProgress) || progress > _readinessProgress)
				{
					_readinessProgress = progress;
					_readinessStallDeadline = now.AddSeconds(NavmeshBuildStallSeconds);
				}
				if (now >= _readinessStallDeadline)
				{
					CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshReadinessTimedOut, $"navmesh build stalled at {_readinessProgress:P1}.");
					return;
				}
				if (now >= _readinessNextLogTime)
				{
					PluginLog.Verbose($"[ZodiacBuddy/NAV] Waiting for navmesh build progress: {progress:P1}.");
					_readinessNextLogTime = now.AddSeconds(NavmeshProgressLogSeconds);
				}
				return;
			}

			if (now >= _readinessGraceDeadline)
			{
				CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshReadinessTimedOut, "navmesh did not become ready and no active build was observed.");
			}
		}
		catch (Exception exception)
		{
			CompleteNavmeshReadinessFailure(AnimusNavigationResult.NavmeshUnavailable, $"{Navigation.ActivePluginName} readiness observation failed: {exception.Message}");
		}
	}

	private void CompleteNavmeshReadiness()
	{
		var runId = _readinessRunId;
		var completed = _readinessCompleted;
		StopNavmeshReadinessObserver();
		if (!IsActive(runId))
		{
			return;
		}

		State = AnimusAutomationRunState.Active;
		completed?.Invoke();
	}

	private void CompleteNavmeshReadinessFailure(AnimusNavigationResult result, string message)
	{
		var runId = _readinessRunId;
		var failed = _readinessFailed;
		StopNavmeshReadinessObserver();
		if (!IsActive(runId))
		{
			return;
		}

		State = AnimusAutomationRunState.Failed;
		PluginLog.Warning($"[ZodiacBuddy/NAV] {message}");
		failed?.Invoke(result);
	}

	private void ObserveNavigation(IFramework _)
	{
		if (!_navigationOwned || !IsActive(_navigationRunId))
		{
			ClearOwnedNavigation();
			return;
		}
		if (_navigationPaused?.Invoke() == true)
		{
			return;
		}

		if (IsAtDestination(_navigationDestination, _navigationArrivalDistance))
		{
			CompleteNavigation(AnimusNavigationResult.Arrived);
			return;
		}

		if (_pathRequest != null)
		{
			ObservePathGeneration();
			return;
		}

		var followingPath = Navigation.Path.IsRunning();
		if (followingPath)
		{
			State = AnimusAutomationRunState.FollowingPath;
			return;
		}
		if (State == AnimusAutomationRunState.AwaitingNavigationStart)
		{
			if (DateTime.Now >= _navigationStartDeadline)
			{
				CompleteNavigation(AnimusNavigationResult.StartupTimedOut);
			}

			return;
		}
		if (State is AnimusAutomationRunState.GeneratingPath or AnimusAutomationRunState.FollowingPath)
		{
			CompleteNavigation(AnimusNavigationResult.StoppedBeforeArrival);
		}
	}

	private void ObservePathGeneration()
	{
		State = AnimusAutomationRunState.GeneratingPath;
		var now = DateTime.Now;
		if (now >= _pathfindDeadline)
		{
			PluginLog.Verbose($"[ZodiacBuddy/NAV] Navigation path generation exceeded {PathGenerationTimeoutSeconds:F0}s.");
			StopOwnedProviderActivity();
			CompleteNavigation(AnimusNavigationResult.Rejected);
			return;
		}

		if (_pathfindTask == null)
		{
			if (now >= _pathRequestRetryAt && !TryRequestPath())
			{
				CompleteNavigation(AnimusNavigationResult.Rejected);
			}

			return;
		}

		if (!_pathfindTask.IsCompleted)
		{
			return;
		}

		if (_pathfindTask.IsCanceled)
		{
			ReleasePathRequest();
			if (_pathRequestRetries >= MaxPathRequestRetries)
			{
				PluginLog.Verbose($"[ZodiacBuddy/NAV] {Navigation.ActivePluginName} kept cancelling the path request; giving up after {MaxPathRequestRetries} retries.");
				CompleteNavigation(AnimusNavigationResult.Rejected);
				return;
			}

			_pathRequestRetries++;
			_pathRequestRetryAt = now.AddSeconds(PathRequestRetryDelaySeconds);
			PluginLog.Verbose($"[ZodiacBuddy/NAV] {Navigation.ActivePluginName} cancelled the path request; retry {_pathRequestRetries}/{MaxPathRequestRetries}.");
			return;
		}

		List<Vector3> waypoints;
		try
		{
			waypoints = _pathfindTask.GetAwaiter().GetResult();
		}
		catch (Exception exception)
		{
			PluginLog.Verbose($"[ZodiacBuddy/NAV] Navigation path generation failed: {exception.Message}");
			CompleteNavigation(AnimusNavigationResult.Rejected);
			return;
		}

		if (waypoints.Count == 0)
		{
			PluginLog.Verbose("[ZodiacBuddy/NAV] Navigation path generation returned no waypoints.");
			CompleteNavigation(AnimusNavigationResult.Rejected);
			return;
		}

		_pathRequest = null;
		ReleasePathRequest();
		if (_navigationFlightClearance > 0f)
		{
			waypoints = RaiseWaypoints(waypoints, _navigationFlightClearance);
		}

		try
		{
			Navigation.Path.MoveTo(waypoints, _navigationFly);
		}
		catch (Exception exception)
		{
			PluginLog.Verbose($"[ZodiacBuddy/NAV] Navigation could not start waypoint following: {exception.Message}");
			CompleteNavigation(AnimusNavigationResult.Rejected);
			return;
		}

		_navigationStartDeadline = now.AddSeconds(NavigationStartTimeoutSeconds);
		State = AnimusAutomationRunState.AwaitingNavigationStart;
		PluginLog.Verbose($"[ZodiacBuddy/NAV] Navigation path started through {Navigation.ActivePluginName} with {waypoints.Count} waypoints; fly={_navigationFly}, clearance={_navigationFlightClearance:F1}y.");
	}

	private static List<Vector3> RaiseWaypoints(List<Vector3> waypoints, float clearance)
	{
		List<Vector3> raised = new List<Vector3>(waypoints.Count);
		foreach (var waypoint in waypoints)
		{
			raised.Add(waypoint with { Y = waypoint.Y + clearance });
		}

		return raised;
	}

	private bool IsAtDestination(Vector3 destination, float arrivalDistance = ArrivalDistance)
	{
		var player = Player.Object;
		return player != null && Vector3.Distance(player.Position, destination) <= arrivalDistance;
	}

	private void CompleteNavigation(AnimusNavigationResult result)
	{
		var runId = _navigationRunId;
		var completed = _navigationCompleted;
		if (result == AnimusNavigationResult.Arrived)
		{
			StopOwnedProviderActivity();
		}

		ClearOwnedNavigation();

		if (!IsActive(runId))
		{
			return;
		}

		State = result switch
		{
			AnimusNavigationResult.Arrived => AnimusAutomationRunState.Arrived,
			AnimusNavigationResult.Cancelled => AnimusAutomationRunState.Cancelled,
			_ => AnimusAutomationRunState.Failed
		};
		completed?.Invoke(result);
	}

	private void StopOwnedProviderActivity()
	{
		if (_pathRequest != null)
		{
			_pathfindCancellation?.Cancel();
			return;
		}
		if (Navigation.Path.IsRunning())
		{
			Navigation.Path.Stop();
		}
	}

	private void StopNavmeshReadinessObserver()
	{
		Svc.Framework.Update -= ObserveNavmeshReadiness;
		_readinessRunId = 0;
		_readinessCompleted = null;
		_readinessFailed = null;
	}

	private void ClearOwnedNavigation()
	{
		StopNavigationObserver();
		ReleasePathRequest();
		_pathRequest = null;
		_pathRequestRetries = 0;
		_navigationFly = false;
		_navigationFlightClearance = 0f;
		_navigationArrivalDistance = ArrivalDistance;
		_navigationOwned = false;
		_navigationRunId = 0;
		_navigationCompleted = null;
		_navigationPaused = null;
	}

	private void StopNavigationObserver()
		=> Svc.Framework.Update -= ObserveNavigation;

	private void ThrowIfDisposed()
	{
		if (_disposed)
		{
			throw new ObjectDisposedException(nameof(AnimusAutomationRun));
		}
	}
}
