using Dalamud.Game.Command;
using System;
using ZodiacBuddy.Configuration.Settings;

namespace ZodiacBuddy.Commands;

internal static class ZodiacCommands
{
	private const string MainCommand = "/pzodiac";
	private const string ConfigVerb = "cfg";
	private const string TargetCommand = "/ztarget";
#if DEBUG
	private const string FateDebugCommand = "/zfate";
	private const string FateGrinderCommand = "/zgrind";
	private const string LeveDebugCommand = "/zleve";
#endif

	internal static void Enable()
	{
		Add(MainCommand, OnMainCommand, "Open a window to edit various settings. Use cfg to list and change them from chat.");
		Add(TargetCommand, static (_, _) => Service.Plugin.OpenTargetWindow(), "Open the ZodiacBuddy target tracking window.");
#if DEBUG
		Add(FateDebugCommand, static (_, _) => Service.Plugin.OpenFateDebugWindow(), "Open the Animus FATE automation test harness.");
		Add(FateGrinderCommand, static (_, _) => Service.Plugin.OpenFateGrinderWindow(), "Open the ZodiacBuddy FATE grinder.");
		Add(LeveDebugCommand, OnLeveDebugCommand, "Open the Animus leve test harness. Optional: /zleve <LeveId>.");
#endif
	}

	internal static void Disable()
	{
		Service.CommandManager.RemoveHandler(MainCommand);
		Service.CommandManager.RemoveHandler(TargetCommand);
#if DEBUG
		Service.CommandManager.RemoveHandler(FateDebugCommand);
		Service.CommandManager.RemoveHandler(FateGrinderCommand);
		Service.CommandManager.RemoveHandler(LeveDebugCommand);
#endif
	}

	private static void Add(string command, IReadOnlyCommandInfo.HandlerDelegate handler, string helpMessage)
		=> Service.CommandManager.AddHandler(command, new CommandInfo(handler)
		{
			HelpMessage = helpMessage,
			ShowInHelp = true,
		});

	private static void OnMainCommand(string command, string arguments)
	{
		var trimmed = arguments.Trim();
		if (trimmed.Equals(ConfigVerb, StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith($"{ConfigVerb} ", StringComparison.OrdinalIgnoreCase))
		{
			foreach (var line in ConfigCommand.Run(ConfigStore.Instance, trimmed[ConfigVerb.Length..]))
			{
				Service.ChatGui.Print(line);
			}

			return;
		}

		Service.Plugin.OpenMainWindow();
	}
#if DEBUG

	private static void OnLeveDebugCommand(string command, string arguments)
	{
		if (uint.TryParse(arguments.Trim(), out var leveId))
		{
			Service.Plugin.SelectDebugLeve(leveId);
		}

		Service.Plugin.OpenLeveDebugWindow();
	}
#endif
}
