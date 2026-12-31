using Newtonsoft.Json.Linq;
using System.Numerics;

namespace ZodiacBuddy.Configuration.Settings;

internal static class LegacyConfig
{
	private const string ChatTypeKey = "BraveEchoChannel";

	public static JToken? Find(JObject root, ConfigSetting setting)
	{
		var source = setting.Owner == null ? root : root[setting.Owner] as JObject;
		return setting.Key switch
		{
			nameof(PluginConfiguration.ChatType) => root[ChatTypeKey],
			nameof(InformationWindowConfiguration.ProgressColor) => ReadPackedColor(source?[setting.Key]),
			_ => source?[setting.Key],
		};
	}

	private static JToken? ReadPackedColor(JToken? token)
	{
		if (token is not { Type: JTokenType.Integer })
		{
			return token;
		}

		var packed = unchecked((uint)token.Value<long>());
		var color = new Vector4(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF, packed >> 24) / 255f;
		return ConfigColor.Format(color);
	}
}
