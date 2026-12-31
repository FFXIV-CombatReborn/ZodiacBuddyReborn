using System;
using System.Collections.Concurrent;

namespace ZodiacBuddy.Integrations.IPC;

internal static class IPCSubscriber
{
	private const long LoadedCacheTtlMs = 1000;
	private static readonly ConcurrentDictionary<string, (bool Loaded, long ExpiresAt)> loadedCache = new(StringComparer.OrdinalIgnoreCase);

	public static bool IsReady(string pluginName)
	{
		var now = Environment.TickCount64;
		if (loadedCache.TryGetValue(pluginName, out var cached) && now < cached.ExpiresAt)
		{
			return cached.Loaded;
		}

		var loaded = false;
		foreach (var plugin in Service.Interface.InstalledPlugins)
		{
			if (plugin.IsLoaded && string.Equals(plugin.InternalName, pluginName, StringComparison.OrdinalIgnoreCase))
			{
				loaded = true;
				break;
			}
		}

		loadedCache[pluginName] = (loaded, now + LoadedCacheTtlMs);
		return loaded;
	}
}
