using AGS.Types;
using System;
using System.Collections.Generic;
using System.Text;

namespace AGS.Native
{
    /// <summary>
    /// Reads object's interactions from the native data. Old-style interaction commands,
    /// used prior to AGS 3.0, are converted to script.
    /// </summary>
    internal static class InteractionConverter
    {
        private const int ARG_COUNT = 5;

        private class Command
        {
            public int Type;
            public int[] Data = new int[ARG_COUNT];
            public string ScriptText;
            public List<Command> Children;
        }

        public static void Read(NativeReader reader, Interactions interactions, string scriptFuncPrefix, Game game, int targetTypeForUnhandledEvent)
        {
            // TODO: add a warning if there are too many events?
            bool oldStyle = reader.ReadBool();
            if (!oldStyle)
            {
                interactions.ScriptModule = reader.ReadAscii();
                int funcCount = reader.ReadInt();
                for (int i = 0; i < funcCount; ++i)
                {
                    string funcName = reader.ReadAscii();
                    if (i < interactions.ScriptFunctionNames.Length)
                        interactions.ScriptFunctionNames[i] = funcName;
                }
                return;
            }

            int eventCount = reader.ReadInt();
            for (int i = 0; i < eventCount; ++i)
            {
                if (!reader.ReadBool())
                    continue;
                List<Command> commands = ReadCommandList(reader);
                if (i >= interactions.ScriptFunctionNames.Length)
                    continue;

                int runScriptCount = 0;
                StringBuilder sb = new StringBuilder();
                ConvertCommandList(sb, commands, scriptFuncPrefix, game, ref runScriptCount, targetTypeForUnhandledEvent);
                if (runScriptCount == 1)
                    sb.Append("$$SINGLE_RUN_SCRIPT$$");
                interactions.ImportedScripts[i] = sb.ToString();
            }
        }

        private static List<Command> ReadCommandList(NativeReader reader)
        {
            List<Command> commands = new List<Command>();
            for (int count = reader.ReadInt(); count > 0; --count)
            {
                Command command = new Command();
                command.Type = reader.ReadInt();
                for (int i = 0; i < ARG_COUNT; ++i)
                    command.Data[i] = reader.ReadInt();
                command.ScriptText = reader.ReadAscii();
                if (reader.ReadBool())
                    command.Children = ReadCommandList(reader);
                commands.Add(command);
            }
            return commands;
        }

        private static void ConvertCommandList(StringBuilder sb, List<Command> commands, string scriptFuncPrefix, Game game,
            ref int runScriptCount, int targetTypeForUnhandledEvent)
        {
            bool onlyIfInvWasUseds = true;

            for (int i = 0; i < commands.Count; ++i)
            {
                ConvertCommand(sb, commands[i], scriptFuncPrefix, game, ref runScriptCount, ref onlyIfInvWasUseds, i);
                if (commands[i].Children != null)
                {
                    ConvertCommandList(sb, commands[i].Children, scriptFuncPrefix, game, ref runScriptCount, targetTypeForUnhandledEvent);
                    sb.AppendLine("}");
                }
            }

            if (onlyIfInvWasUseds && (targetTypeForUnhandledEvent > 0) && (commands.Count > 0))
            {
                sb.AppendLine("else {");
                sb.AppendLine(string.Format(" unhandled_event({0}, 3);", targetTypeForUnhandledEvent));
                sb.AppendLine("}");
            }
        }

        private static string GetCharacterScriptName(int charID, Game game)
        {
            if ((charID >= 0) && (game != null) && (charID < game.Characters.Count) &&
                (game.Characters[charID].ScriptName.Length > 0))
                return game.Characters[charID].ScriptName;
            return string.Format("character[{0}]", charID);
        }

        private static string GetVariableName(int index, Game game)
        {
            if ((game == null) || (index >= game.OldInteractionVariables.Count))
                return string.Format("__INTRVAL${0}$", index);
            return game.OldInteractionVariables[index].ScriptName;
        }

        private static void ConvertCommand(StringBuilder sb, Command command, string scriptFuncPrefix, Game game,
            ref int runScriptCount, ref bool onlyIfInvWasUseds, int commandOffset)
        {
            int[] data = command.Data;
            // if another type of interaction, we definitely can't optimise
            // away the wrapper function
            if (command.Type != 1)
                runScriptCount = 1000;
            else
                runScriptCount++;

            if (command.Type != 20)
                onlyIfInvWasUseds = false;

            switch (command.Type)
            {
                case 0:
                    break;
                case 1:  // Run Script
                    sb.Append(scriptFuncPrefix);
                    sb.Append((char)(data[0] + 'a'));
                    sb.AppendLine("();");
                    break;
                case 2: // Add Score On First Execution
                    sb.AppendLine(string.Format("if (Game.DoOnceOnly(\"{0}\")) {{\n  GiveScore({1});\n}}", Guid.NewGuid(), data[0]));
                    break;
                case 12: // Change Room
                    sb.AppendLine((data[1] > 0) ?
                        string.Format("player.ChangeRoomAutoPosition({0}, {1});", data[0], data[1]) :
                        string.Format("player.ChangeRoomAutoPosition({0});", data[0]));
                    break;
                case 14: // Move Object
                    sb.AppendLine(string.Format("object[{0}].Move({1}, {2}, {3}, {4});",
                        data[0], data[1], data[2], data[3], (data[4] != 0) ? "eBlock" : "eNoBlock"));
                    break;
                case 18: // Animate Object
                    sb.AppendLine(string.Format("object[{0}].Animate({1}, {2}, {3}, eNoBlock);",
                        data[0], data[1], data[2], (data[3] != 0) ? "eRepeat" : "eOnce"));
                    break;
                case 19: // Move Character
                    sb.AppendLine(string.Format("{0}.Walk({1}, {2}, {3});",
                        GetCharacterScriptName(data[0], game), data[1], data[2], (data[3] != 0) ? "eBlock" : "eNoBlock"));
                    break;
                case 23: // IF variable set to value
                    sb.AppendLine(string.Format("if ({0} == {1}) {{", GetVariableName(data[0], game), data[1]));
                    break;
                case 33: // Set variable
                    sb.AppendLine(string.Format("{0} = {1};", GetVariableName(data[0], game), data[1]));
                    break;
                case 34: // Animate character
                    sb.AppendLine(string.Format("{0}.Animate({1}, {2}, eOnce, eBlock);",
                        GetCharacterScriptName(data[0], game), data[1], data[2]));
                    break;
                case 35: // Quick animation
                    sb.AppendLine(string.Format("{0}.LockView({1});\n{0}.Animate({2}, {3}, eOnce, eBlock);\n{0}.UnlockView();",
                        GetCharacterScriptName(data[0], game), data[1], data[2], data[3]));
                    break;
                default:
                    if ((command.Type < 0) || (command.Type > 47))
                        throw new AGS.Types.InvalidDataException("Invalid interaction type found");
                    // For these, the sample script code will work
                    string scriptCode = command.ScriptText;
                    if (onlyIfInvWasUseds && (commandOffset > 0))
                        scriptCode = "else " + scriptCode;
                    for (int i = 0; i < 4; ++i)
                        scriptCode = scriptCode.Replace("$$" + (i + 1), data[i].ToString());
                    sb.AppendLine(scriptCode);
                    break;
            }
        }
    }
}
