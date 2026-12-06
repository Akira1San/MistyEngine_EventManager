using System;
using System.Collections.Generic;

namespace Game
{
    // ---- MVP compile stubs for game systems the parser textually references ----
    // These systems (buffs, cursors, RTS selection/production, health, dialogue choices,
    // players/bindings) are v2 scope. The parser only uses them as variable-name constants,
    // so empty shells keep EventParser compiling without pulling in real runtime code.
    public static class Buffs
    {
        public static string TimeLeftName(string name) => "buff time left " + name;
    }
    public static class GameFile { public const string Variable = "game file"; }
    public static class EventRuntime
    {
        public const string CursorGlobal = "cursor";
        public const string BagCountPrefix = "bag count of ";
    }
    public static class CursorVariables
    {
        public const string FpsVariable = "cursor fps";
        public const string HotspotVariable = "cursor hotspot";
        public const string FallbackVariable = "cursor fallback";
        public const string ImageVariable = "cursor image";
    }
    public static class AttackTypes { public const string Variable = "attack type"; }
    // `UnitTypes` is a real class now (13.7f / 57c): the parser reads `my unit type` through it,
    // and the matchup table names the three types through the same file.
    public static class ChoiceManager { public const string PickedVariable = "picked choice"; }
    public static class HealthManager
    {
        public static bool TryStat(string name, out double _) { _ = 0; return false; }
    }
    public static class ResourceManager
    {
        public static string CanonicalOrName(string name) => name;
        public static bool TryCanonical(string name, out string canonical) { canonical = name; return true; }
    }
    public static class Tech
    {
        public static bool TryReadVariableName(string a, string b, out string variable) { variable = null; return false; }
        public static bool TryReadVariableName(string name, out string variable) { variable = null; return false; }
    }
    public static class Levels
    {
        public static bool TryReadStatName(List<Token> words, int index, out string statName, out int statUsed)
        { statName = null; statUsed = 0; return false; }
    }
    public static class Players
    {
        public static bool TryReadVariableName(string first, string second, out string variable)
        { variable = null; return false; }
        public static bool TryReadVariableName(string name, out string variable) { variable = null; return false; }
    }
    public static class PlayerInput
    {
        public static bool TryReadSettingName(string first, string second, out int player, out string action)
        { player = 0; action = null; return false; }
        public static string SettingName(int player, string action) => null;
    }
}
