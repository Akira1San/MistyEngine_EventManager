using System;
using System.Collections.Generic;

namespace Game
{
    // ---- MVP compile stubs for game systems the parser textually references ----
    // These systems (cursors, RTS selection/production, health, dialogue choices,
    // players/bindings) are v2 scope. The parser only uses them as variable-name constants,
    // so empty shells keep EventParser compiling without pulling in real runtime code.
    // `Buffs` is a real class now (38c): it builds `buff <name> time left` and answers the value.
    public static class GameFile { public const string Variable = "game file"; }
    public static class EventRuntime
    {
        public const string CursorGlobal = "cursor";
        public const string BagCountPrefix = "bag count of ";
        public const string BagRoomPrefix = "bag room for ";
        public const string DescriptionPrefix = "description of ";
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
    // `HealthManager` (13.7f) and `Players` (13.7f) are real classes now: health writes clamp
    // through the first, and `Player1 Score` is one variable through the second.
    // `ResourceManager` is a real class now (13.7b): the parser canonicalises a resource spelling
    // through the names `Resources.events` declares, and the runtime reads and charges them.
    // `Tech` is a real class now (13.7d research): the parser reads `Player2 StimPack` through it
    // and research raises the same global, so the level a sheet reads is the level research wrote.
    public static class Levels
    {
        public static bool TryReadStatName(List<Token> words, int index, out string statName, out int statUsed)
        { statName = null; statUsed = 0; return false; }
    }
    public static class PlayerInput
    {
        public static bool TryReadSettingName(string first, string second, out int player, out string action)
        { player = 0; action = null; return false; }
        public static string SettingName(int player, string action) => null;
    }
}
