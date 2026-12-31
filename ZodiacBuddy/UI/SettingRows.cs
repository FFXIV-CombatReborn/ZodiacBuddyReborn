using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.UI;

internal static class SettingRows
{
	public delegate bool RowDraw<T, TState>(ConfigSetting<T> setting, TState state, string description, bool enabled, ref T value);

	private const string UnavailableTooltip = "Not installed or not enabled.";

	private static readonly Dictionary<M3Segment[], M3Segment[]> UnavailableSegments = [];

	private static float ActionSize => 22f * M3.Scale;

	public static M3SettingsEntry Entry(ConfigSetting setting, Action draw, Func<bool>? visible = null)
	{
		return new M3SettingsEntry(setting.SearchText, draw, visible);
	}

	public static M3SettingsEntry SwitchEntry(string node, string key)
	{
		var setting = ConfigSchema.Get<bool>(node, key);
		return Entry(setting, () => Switch(setting));
	}

	public static M3SettingsEntry SliderEntry(string node, string key)
	{
		var setting = ConfigSchema.Get<float>(node, key);
		return Entry(setting, () => Slider(setting));
	}

	public static M3SettingsEntry IntSliderEntry(string node, string key)
	{
		var setting = ConfigSchema.Get<int>(node, key);
		return Entry(setting, () => Slider(setting));
	}

	public static bool Switch(ConfigSetting<bool> setting, bool available = true, string? description = null)
	{
		return Row(setting, 0, static (ConfigSetting<bool> s, int _, string text, bool on, ref bool value) =>
			M3Widgets.RowSwitch(s.RowLabel, ref value, text, on), available, description);
	}

	public static bool Slider(ConfigSetting<int> setting, bool available = true, string? description = null)
	{
		return Row(setting, 0, static (ConfigSetting<int> s, int _, string text, bool on, ref int value) =>
		{
			var range = s.Range!;
			var shown = (float)value;
			if (!M3Widgets.RowDragFloat(s.RowLabel, ref shown, (float)range.SliderMin, (float)range.SliderMax, range.Format, text, enabled: on, step: (float)range.Step))
			{
				return false;
			}

			value = (int)MathF.Round(shown);
			return true;
		}, available, description);
	}

	public static bool Slider(ConfigSetting<float> setting, bool available = true, string? description = null)
	{
		return Row(setting, 0, static (ConfigSetting<float> s, int _, string text, bool on, ref float value) =>
		{
			var range = s.Range!;
			var factor = range.DisplayFactor;
			var shown = value * factor;
			if (!M3Widgets.RowDragFloat(s.RowLabel, ref shown, (float)range.SliderMin * factor, (float)range.SliderMax * factor, range.Format, text,
					enabled: on, step: (float)range.Step * factor))
			{
				return false;
			}

			value = shown / factor;
			return true;
		}, available, description);
	}

	public static bool Number(ConfigSetting<int> setting, string? unit = null)
	{
		return Row(setting, unit, static (ConfigSetting<int> s, string? suffix, string text, bool on, ref int value) =>
			M3Widgets.RowNumber(s.RowLabel, ref value, (int)s.Range!.Step, (int)s.Range.Min, (int)s.Range.Max, suffix, text, on));
	}

	public static bool Combo<T>(ConfigSetting<T> setting, bool search = false) where T : struct, Enum
	{
		return Row(setting, search, static (ConfigSetting<T> s, bool searchable, string text, bool on, ref T value) =>
			M3Widgets.RowCombo(s.RowLabel, ref value, text, search: searchable, enabled: on));
	}

	public static bool Segmented<T>(ConfigSetting<T> setting, IReadOnlyList<T> values, M3Segment[] segments, Func<T, bool> available, string? description = null) where T : struct, Enum
	{
		return Row(setting, (Values: values, Segments: segments, Available: available), static (ConfigSetting<T> s,
			(IReadOnlyList<T> Values, M3Segment[] Segments, Func<T, bool> Available) state, string text, bool on, ref T value) =>
		{
			Span<bool> usable = stackalloc bool[state.Segments.Length];
			var selected = -1;
			for (var i = 0; i < usable.Length; i++)
			{
				usable[i] = state.Available(state.Values[i]);
				if (EqualityComparer<T>.Default.Equals(state.Values[i], value))
				{
					selected = i;
				}
			}

			var width = MathF.Min(M3Widgets.SegmentedWidth(state.Segments), M3SettingRow.MaxControlWidth());
			var row = M3SettingRow.Begin(s.Label, text, new Vector2(width, M3Widgets.SegmentedHeight), disabled: !on);
			ImGui.SetCursorScreenPos(row.ControlPosition);
			var picked = SegmentedButtons(s.Path, state.Segments, selected, width, usable, on);
			M3SettingRow.End(row);
			if (picked < 0)
			{
				return false;
			}

			value = state.Values[picked];
			return true;
		}, description: description);
	}

	private static int SegmentedButtons(string id, M3Segment[] segments, int selected, float width, ReadOnlySpan<bool> available, bool enabled)
	{
		if (!enabled || !available.Contains(false))
		{
			return M3Widgets.SegmentedButtons(id, segments, selected, width, enabled: enabled);
		}

		if (!UnavailableSegments.TryGetValue(segments, out var unavailable))
		{
			unavailable = Array.ConvertAll(segments, static segment => segment with { Tooltip = UnavailableTooltip });
			UnavailableSegments[segments] = unavailable;
		}

		var origin = ImGui.GetCursorScreenPos();
		var segmentWidth = width / segments.Length;
		var edge = 2f * M3.Scale;
		var picked = -1;
		for (var start = 0; start < segments.Length;)
		{
			var usable = available[start];
			var end = start + 1;
			while (end < segments.Length && available[end] == usable)
			{
				end++;
			}

			Vector2 min = new Vector2(origin.X + (segmentWidth * start) - (start == 0 ? edge : 0f), origin.Y - edge);
			Vector2 max = new Vector2(origin.X + (segmentWidth * end) + (end == segments.Length ? edge : 0f), origin.Y + M3Widgets.SegmentedHeight + edge);
			ImGui.SetCursorScreenPos(origin);
			ImGui.PushID(start);
			ImGui.PushClipRect(min, max, true);
			var clicked = M3Widgets.SegmentedButtons(id, usable ? segments : unavailable, selected, width, enabled: usable);
			ImGui.PopClipRect();
			ImGui.PopID();
			if (usable && clicked >= start && clicked < end)
			{
				picked = clicked;
			}

			start = end;
		}

		return picked;
	}

	public static bool Color(ConfigSetting<Vector4> setting)
	{
		return Row(setting, 0, static (ConfigSetting<Vector4> s, int _, string text, bool on, ref Vector4 value) =>
			M3Widgets.RowColor(s.RowLabel, ref value, null, text, alpha: s.Display?.AllowTransparency == true, enabled: on));
	}

	public static bool ColorChoices(ConfigSetting<Vector4> setting, M3ColorChoice[] choices)
	{
		return Row(setting, choices, static (ConfigSetting<Vector4> s, M3ColorChoice[] presets, string text, bool on, ref Vector4 value) =>
			M3Widgets.RowColorChoices(s.RowLabel, ref value, presets, text, enabled: on));
	}

	public static bool Text(ConfigSetting<string> setting, string hint, int maxLength, bool available = true)
	{
		return Row(setting, (Hint: hint, MaxLength: maxLength), static (ConfigSetting<string> s, (string Hint, int MaxLength) options, string text, bool on, ref string value) =>
			M3Widgets.RowText(s.RowLabel, ref value, options.Hint, text, options.MaxLength, on), available);
	}

	public static bool Row<T, TState>(ConfigSetting<T> setting, TState state, RowDraw<T, TState> draw, bool available = true, string? description = null)
	{
		var store = ConfigStore.Instance;
		var text = description ?? setting.Description;
		var enabled = available;
		var owner = store.OverrideOwner(setting);
		if (available && setting.Blocker(store.Config) is { } blocker)
		{
			text = setting.BlockedText(blocker, text);
			enabled = false;
		}
		else if (owner != null)
		{
			text = setting.OverrideText(owner, text).Text;
		}

		var current = setting.Get(store.Config);
		var value = current;
		var start = ImGui.GetCursorScreenPos();
		M3SettingRow.ReserveNext(ActionSize);
		bool changed;
		try
		{
			changed = draw(setting, state, text, enabled, ref value);
		}
		finally
		{
			M3SettingRow.ReserveNext(0f);
		}

		DrawAction(store, setting, owner, start);
		if (!changed || EqualityComparer<T>.Default.Equals(value, current))
		{
			return false;
		}

		if (ImGui.IsAnyItemActive())
		{
			store.Draft(setting, value);
		}
		else
		{
			store.Set(setting, value);
		}

		return true;
	}

	private static void DrawAction(ConfigStore store, ConfigSetting setting, string? owner, Vector2 start)
	{
		var row = M3SettingRow.ReservedRow;
		if ((owner == null && !store.IsStored(setting)) || row.AccessorySize <= 0f || row.Min.Y < start.Y - 0.5f)
		{
			return;
		}

		var end = ImGui.GetCursorScreenPos();
		ImGui.SetCursorScreenPos(row.AccessoryPosition);
		if (owner != null)
		{
			var tertiary = M3.Scheme.Tertiary;
			ImGui.GetWindowDrawList().AddRectFilled(row.Min, row.Max, M3.U32(tertiary, 0.12f), M3.ShapeMedium);
			_ = M3Widgets.IconButton(setting.OverrideId, FontAwesomeIcon.Plug, setting.OverrideText(owner, setting.Description).Tooltip, tint: tertiary,
				diameter: row.AccessorySize);
		}
		else if (M3Widgets.IconButton(setting.ResetId, FontAwesomeIcon.Undo, setting.ResetTooltip, tint: M3.Scheme.Primary, diameter: row.AccessorySize))
		{
			ResetWithUndo([setting], $"{setting.Label} reset to its default.");
		}

		ImGui.SetCursorScreenPos(end);
	}

	public static void ResetWithUndo(ConfigSetting[] settings, string message)
	{
		var store = ConfigStore.Instance;
		List<(ConfigSetting Setting, object? Value)> previous = [];
		foreach (var setting in settings)
		{
			if (store.IsStored(setting))
			{
				previous.Add((setting, setting.GetBoxed(store.Config)));
			}

			store.Reset(setting);
		}

		M3Snackbar.Show(message, "Undo", () =>
		{
			foreach (var (setting, value) in previous)
			{
				store.Set(setting, value);
			}
		});
	}
}
