using System.Collections.Generic;

namespace OffScript.Story
{
    /// <summary>Story actions, ported from the 2D game's rules (backend/app/engine/rules.py).</summary>
    public enum StoryAction
    {
        PickUp, Drop, Give, Signal,
        DiscoverRoute, DetectTraps,
        RepairBridge, ClearRoute,
        RepairMechanism, DecodeSymbols, PullLever,
        RepairLighthouse, InstallCrystal, ActivateLighthouse,
    }

    public enum Ability
    {
        Climb, JumpGap, InspectClues,                                  // Aria
        Repair, BuildBridge, OperateMechanism, Diagnose,               // Kabir
        DetectTraps, DiscoverRoutes, Distract, DecodeSymbols, Signal,  // Meera
    }

    public enum Ending { None, LightReturns, CostlyVictory, UnexpectedRoute, LastStorm }

    public enum GameMode { Game, Watch }

    public static class StoryIds
    {
        // Items
        public const string Timber = "timber_planks", Gear = "brass_gear", Toolkit = "toolkit", Crystal = "sun_crystal";
        // Routes that matter for the "unexpected route" signature
        public const string MainBridge = "main_bridge", RavineClimb = "ravine_climb", ForestTrail = "forest_trail",
            CoastRoad = "coast_road", ForestPath = "forest_path", CliffStairs = "cliff_stairs";
        // Characters (profile index)
        public const int Aria = 0, Kabir = 1, Meera = 2;
    }

    /// <summary>
    /// 3D timing. The 2D game ran its clock at 2 simulated seconds per real second (Game Mode), so its action
    /// durations are halved here to keep the same feel in real time. Walking is real, not timed. The flood stays at 120 s
    /// because 3D walking into and out of the chamber takes longer. The deadline is 10 minutes: the undisturbed 3D story
    /// (Watch Mode, measured) takes about 5 min 40 s, the same 55-57 % of the deadline the 2D story used.
    /// </summary>
    public static class StoryTiming
    {
        public const float Deadline = 600f;
        public const float WatchSafetyLimit = 1800f;
        public const float FloodSeconds = 120f;
        public const float FloodWarningSeconds = 60f;
        public const float TrapPenalty = 20f;
        public const float ItemSeconds = 2f;       // pick up, drop, give
        public const float SignalSeconds = 2.5f;
        public static readonly (float remaining, string text)[] StormWarnings =
        {
            (300f, "Half the time is gone. The storm wall swallows the outer reef."),
            (120f, "The storm is close. Lightning strikes the harbour; the barrier flickers."),
            (60f, "Final moments! The first waves break over the cliffs."),
        };
        public const int MaxTwists = 3;
        public const float TwistCooldown = 45f;
        public const float StormStep = 60f;        // "storm comes closer" twist
    }

    public static class Abilities
    {
        static readonly Ability[][] ByCharacter =
        {
            new[] { Ability.Climb, Ability.JumpGap, Ability.InspectClues },
            new[] { Ability.Repair, Ability.BuildBridge, Ability.OperateMechanism, Ability.Diagnose },
            new[] { Ability.DetectTraps, Ability.DiscoverRoutes, Ability.Distract, Ability.DecodeSymbols, Ability.Signal },
        };
        static readonly int[] Capacity = { 2, 3, 2 };
        static readonly bool[] CarryHeavy = { true, true, false };

        public static bool Has(int who, Ability a) => System.Array.IndexOf(ByCharacter[who], a) >= 0;
        public static int CarryCapacity(int who) => Capacity[who];
        public static bool CanCarryHeavy(int who) => CarryHeavy[who];

        /// <summary>How long an action takes this character (null if they can't do it at all).</summary>
        /// <summary>How long an action takes someone without the skill (Free rules): the slowest explorer who can, plus a third.</summary>
        public static float FreeDuration(StoryAction action)
        {
            float best = 0;
            for (int i = 0; i < 3; i++) if (Duration(i, action) is float d && d > best) best = d;
            return best > 0 ? best * 1.33f : 3f;
        }

        public static float? Duration(int who, StoryAction action)
        {
            switch (action)
            {
                case StoryAction.PickUp: case StoryAction.Drop: case StoryAction.Give: return StoryTiming.ItemSeconds;
                case StoryAction.Signal: return Has(who, Ability.Signal) ? StoryTiming.SignalSeconds : (float?)null;
                case StoryAction.DiscoverRoute:
                    return Has(who, Ability.DiscoverRoutes) ? 10f : Has(who, Ability.InspectClues) ? 17.5f : (float?)null;
                case StoryAction.DetectTraps: return Has(who, Ability.DetectTraps) ? 7.5f : (float?)null;
                case StoryAction.RepairBridge:
                    return Has(who, Ability.Repair) && Has(who, Ability.BuildBridge) ? 22.5f : (float?)null;
                case StoryAction.ClearRoute: return CanCarryHeavy(who) ? 15f : (float?)null;
                case StoryAction.RepairMechanism: return Has(who, Ability.Repair) ? 12.5f : (float?)null;
                case StoryAction.DecodeSymbols:
                    return Has(who, Ability.DecodeSymbols) ? 10f : Has(who, Ability.InspectClues) ? 22.5f : (float?)null;
                case StoryAction.PullLever:
                    return Has(who, Ability.Climb) ? 5f : Has(who, Ability.OperateMechanism) ? 20f : (float?)null;
                case StoryAction.RepairLighthouse: return Has(who, Ability.Repair) ? 10f : (float?)null;
                case StoryAction.InstallCrystal: return 5f;
                case StoryAction.ActivateLighthouse: return 5f;
            }
            return null;
        }

        public static string Verb(StoryAction a) => a switch
        {
            StoryAction.PickUp => "Pick up",
            StoryAction.Drop => "Drop",
            StoryAction.Give => "Give",
            StoryAction.Signal => "Blow the signal horn",
            StoryAction.DiscoverRoute => "Search for a hidden way",
            StoryAction.DetectTraps => "Find and mark the traps",
            StoryAction.RepairBridge => "Repair the bridge",
            StoryAction.ClearRoute => "Clear the way",
            StoryAction.RepairMechanism => "Repair the gear mechanism",
            StoryAction.DecodeSymbols => "Decode the symbols",
            StoryAction.PullLever => "Pull the lever",
            StoryAction.RepairLighthouse => "Repair the lamp",
            StoryAction.InstallCrystal => "Install the Sun Crystal",
            StoryAction.ActivateLighthouse => "Light the beacon",
            _ => a.ToString(),
        };
    }

    public class StoryEvent
    {
        public float Time;
        public string Kind;      // e.g. "bridge_repaired", "trap_sprung", "storm_warning"
        public int Actor = -1;   // character index or -1
        public string Text;
    }

    public class Objective
    {
        public string Id, Title;
        public bool Optional;
        public bool? Done;       // null pending, true complete, false failed
    }

    public static class StoryBeats
    {
        public static readonly (string id, string title)[] All =
        {
            ("landing", "The team lands at the Abandoned Harbour"),
            ("bridge_broken", "The Main Bridge is found broken"),
            ("way_across", "A way across the ravine is found"),
            ("temple_reached", "The team reaches the Temple Entrance"),
            ("puzzle_solved", "The temple mechanism is solved and the gate opens"),
            ("chamber_entered", "Someone wades into the Flooded Chamber"),
            ("crystal_retrieved", "The Sun Crystal is retrieved"),
            ("return_journey", "The Sun Crystal reaches the Lighthouse"),
            ("beacon_lit", "The beacon is lit"),
        };
    }
}
