using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using RebornMaterial;
using System;
using System.Numerics;
using ZodiacBuddy.Integrations.BonusLight;

namespace ZodiacBuddy.UI.Windows;

/// <summary>
/// Default information window.
/// </summary>
public abstract class InformationWindow : M3Window
{
	private const ImGuiWindowFlags BaseFlags = ImGuiWindowFlags.NoFocusOnAppearing |
											   ImGuiWindowFlags.NoTitleBar |
											   ImGuiWindowFlags.NoScrollbar;

	private float previousWidth;
	private float measuredWidth;

	/// <summary>
	/// Initializes a new instance of the <see cref="InformationWindow"/> class.
	/// </summary>
	/// <param name="name">Name of the window.</param>
	protected InformationWindow(string name) : base(name, BaseFlags)
	{
		this.AllowPinning = false;
		this.ShowCloseButton = false;
		this.RespectCloseHotkey = false;
		this.DisableWindowSounds = true;
		this.DisableFadeInFadeOut = true;
	}

	/// <summary>
	/// Gets or sets the mainhand item.
	/// </summary>
	public InventoryItem MainHandItem { get; set; }

	/// <summary>
	/// Gets or sets the offhand item.
	/// </summary>
	public InventoryItem OffhandItem { get; set; }

	private static BonusLightConfiguration BonusConfiguration => Service.Configuration.BonusLight;

	private static InformationWindowConfiguration InfoWindowConfiguration => Service.Configuration.InformationWindow;

	/// <summary>
	/// Draw information window.
	/// </summary>
	public override void Draw()
	{
		this.previousWidth = this.measuredWidth;
		this.measuredWidth = 0f;

		this.DisplayRelicInfo(this.MainHandItem);
		this.DisplayRelicInfo(this.OffhandItem);
		this.DisplayBonusLight();
	}

	protected override void PreDrawThemed()
	{
		this.IsClickthrough = InfoWindowConfiguration.ClickThrough;
		this.Flags = InfoWindowConfiguration.ManualSize
			? BaseFlags
			: BaseFlags | ImGuiWindowFlags.AlwaysAutoResize;
	}

	/// <summary>
	/// Display information about the specified relic.
	/// </summary>
	/// <param name="item">Relic to display.</param>
	protected abstract void DisplayRelicInfo(InventoryItem item);

	protected void DisplayText(string text, M3TextStyle style = M3TextStyle.Body)
	{
		M3Text.Draw(text, style);
		this.MeasureLastItem();
	}

	protected void DisplayProgress(float progress, string label)
	{
		Vector2 size = new Vector2(this.DetermineProgressWidth(), ImGui.GetTextLineHeightWithSpacing());
		var min = ImGui.GetCursorScreenPos();
		var max = min + size;
		var rounding = size.Y * 0.5f;
		var drawList = ImGui.GetWindowDrawList();
		ImGui.Dummy(size);

		drawList.AddRectFilled(min, max, M3.U32(M3.Scheme.SurfaceContainerHighest), rounding);
		progress = Math.Clamp(progress, 0f, 1f);
		if (progress > 0f)
		{
			drawList.AddRectFilled(min, max with { X = float.Lerp(min.X, max.X, progress) }, M3.U32(InfoWindowConfiguration.ProgressColor), rounding);
		}

		drawList.AddText(min + ((size - ImGui.CalcTextSize(label)) * 0.5f), M3.TextU32(M3.Scheme.OnSurface), label);
	}

	private float DetermineProgressWidth()
	{
		if (!InfoWindowConfiguration.ProgressAutoSize)
		{
			return InfoWindowConfiguration.ProgressSize;
		}

		if (InfoWindowConfiguration.ManualSize)
		{
			return MathF.Max(1f, ImGui.GetContentRegionAvail().X);
		}

		var minimum = InformationWindowConfiguration.MinimumProgressSize * ImGuiHelpers.GlobalScale;
		return MathF.Max(minimum, MathF.Max(this.previousWidth, this.measuredWidth));
	}

	private void MeasureLastItem()
		=> this.measuredWidth = MathF.Max(this.measuredWidth, ImGui.GetItemRectSize().X);

	private void DisplayBonusLight()
	{
		if (!BonusConfiguration.DisplayBonusDuty || BonusConfiguration.ActiveBonus.Count == 0)
		{
			return;
		}

		var utcNow = DateTime.UtcNow;
		var windowStart = utcNow.Date.AddHours(utcNow.Hour - (utcNow.Hour % 2));
		var label = $"{windowStart.ToLocalTime():HH\\:mm} - {windowStart.AddHours(2).ToLocalTime():HH\\:mm}";
		_ = M3Widgets.Pill("##bonus_light", label, M3.Scheme.Warning, FontAwesomeIcon.Lightbulb);
		this.MeasureLastItem();

		foreach (var territoryId in BonusConfiguration.ActiveBonus)
		{
			var dutyName = BonusLightDuty.GetValue(territoryId).DutyName
				.Replace("\u0152", "Oe")
				.Replace("\u0153", "oe");
			this.DisplayText(dutyName);
		}
	}
}
