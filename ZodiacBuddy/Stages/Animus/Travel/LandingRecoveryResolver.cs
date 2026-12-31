using System;
using System.Collections.Generic;
using System.Numerics;

namespace ZodiacBuddy.Stages.Animus.Travel;

internal enum LandingRecoveryPreference
{
	NearestToPlayer,
	BeyondAnchorFromPlayer,
}

internal static class LandingRecoveryResolver
{
	private static readonly Vector2[] Directions =
	[
		new(1f, 0f),
		new(-1f, 0f),
		new(0f, 1f),
		new(0f, -1f),
		Vector2.Normalize(new Vector2(1f, 1f)),
		Vector2.Normalize(new Vector2(-1f, 1f)),
		Vector2.Normalize(new Vector2(1f, -1f)),
		Vector2.Normalize(new Vector2(-1f, -1f)),
	];

	internal static Vector3? ResolveNearbyGround(
		Vector3 playerPosition,
		Vector3 anchor,
		int attempt,
		float baseRadius,
		LandingRecoveryPreference preference,
		out Exception? error)
		=> ResolveNearbyGround(playerPosition, anchor, attempt, baseRadius, preference, null, float.PositiveInfinity, out error);

	internal static Vector3? ResolveNearbyGround(
		Vector3 playerPosition,
		Vector3 anchor,
		int attempt,
		float baseRadius,
		LandingRecoveryPreference preference,
		float? preferredLayerY,
		float maxVerticalDelta,
		out Exception? error)
	{
		error = null;
		if (!Navigation.Enabled)
		{
			return null;
		}

		try
		{
			if (!Navigation.IsReady())
			{
				return null;
			}
		}
		catch (Exception exception)
		{
			error = exception;
			return null;
		}

		List<Vector3> candidates = new List<Vector3>();
		var radius = baseRadius + attempt * 4f;
		var layerAware = preferredLayerY.HasValue && float.IsFinite(maxVerticalDelta) && maxVerticalDelta > 0f;
		var layerY = preferredLayerY.GetValueOrDefault();

		foreach (var direction in Directions)
		{
			var probeY = layerAware ? layerY + MathF.Min(3f, maxVerticalDelta * 0.5f) : 1024f;
			Vector3 probe = new Vector3(anchor.X + direction.X * radius, probeY, anchor.Z + direction.Y * radius);
			var resolved = NavigationGeometry.ProjectReachableGround(
				probe,
				4f,
				probe,
				4f,
				layerAware ? maxVerticalDelta : 2048f,
				out var projectionError,
				layerAware ? layerY : null,
				layerAware ? maxVerticalDelta : float.PositiveInfinity);
			if (projectionError != null)
			{
				error = projectionError;
				return null;
			}
			if (resolved is not Vector3 point)
			{
				continue;
			}

			if (NavigationGeometry.HorizontalDistanceSquared(point, playerPosition) < 16f)
			{
				continue;
			}

			if (NavigationGeometry.HorizontalDistanceSquared(point, anchor) > 625f)
			{
				continue;
			}

			NavigationGeometry.TryAddDistinctHorizontal(candidates, point, 2f);
		}

		if (candidates.Count == 0)
		{
			return null;
		}

		if (preference == LandingRecoveryPreference.BeyondAnchorFromPlayer)
		{
			Vector2 approach = new Vector2(anchor.X - playerPosition.X, anchor.Z - playerPosition.Z);
			if (approach.LengthSquared() > 0.01f)
			{
				approach = Vector2.Normalize(approach);
				return FindFarthestBeyondAnchor(candidates, anchor, approach, MathF.Max(2f, radius * 0.25f));
			}
		}

		return NavigationGeometry.TryGetNearestHorizontal(candidates, playerPosition, out var nearest) ? nearest : null;
	}

	private static Vector3? FindFarthestBeyondAnchor(List<Vector3> candidates, Vector3 anchor, Vector2 approach, float minimumScore)
	{
		Vector3? best = null;
		var bestScore = float.MinValue;
		var bestDistance = float.MaxValue;
		foreach (var candidate in candidates)
		{
			var score = Vector2.Dot(new Vector2(candidate.X - anchor.X, candidate.Z - anchor.Z), approach);
			if (score < minimumScore || score < bestScore)
			{
				continue;
			}

			var distance = NavigationGeometry.HorizontalDistanceSquared(candidate, anchor);
			if (score == bestScore && distance >= bestDistance)
			{
				continue;
			}

			best = candidate;
			bestScore = score;
			bestDistance = distance;
		}

		return best;
	}
}
