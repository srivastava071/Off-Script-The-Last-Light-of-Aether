using OffScript.Brains;
using OffScript.Story;
using OffScript.World;
using UnityEngine;

namespace OffScript.UI
{
    /// <summary>
    /// Plain words for the planner's strategies: the player's objective line ("Pick up the brass gear"), the teammates'
    /// plans on the map, and the Mind View's "why this plan".
    /// </summary>
    public static class Guidance
    {
        /// <summary>The objective line for the player: what to do next and where (null where = no marker).</summary>
        public static (string text, Vector3? where) ForPlayer(ScriptedBrain brain)
        {
            var a = brain.Advise();
            var d = StoryDirector.Instance;
            if (string.IsNullOrEmpty(a.Strategy)) return ("Explore the island", null);
            string text = Objective(a.Strategy, brain.body.profileIndex);
            if (a.ClimbFirst)
                return (text + $" — climb down the ravine wall ({UIKit.Key("E")} at the rock face)", a.ClimbAt);
            if (a.Strategy == "report_trail") text += $" ({UIKit.Key("G")})";
            if (d != null && a.Strategy is "wait_at_temple" or "guard_temple")
                text = !d.MechanismRepaired ? "Wait at the temple for Kabir to fit the brass gear"
                    : !d.SymbolsDecoded ? "Wait at the temple for Meera to decode the symbols" : text;
            return (text, a.Where);
        }

        public static string Objective(string strategy, int who)
        {
            string s = strategy;
            int paren = s.IndexOf(" (");
            if (paren > 0) s = s.Substring(0, paren);
            return s switch
            {
                "gather_gear" => "Pick up the brass gear at the harbour",
                "gather_timber" => "Pick up the timber planks",
                "repair_bridge" => "Repair the broken bridge",
                "repair_mechanism" => "Fit the brass gear into the temple door",
                "open_gate" or "pull_lever" => "Pull the temple lever to open the gate",
                "guard_temple" or "wait_at_temple" => "Wait at the temple",
                "decode_symbols" or "decode_myself" => "Decode the symbols on the temple door",
                "retrieve_crystal" or "fetch_crystal" => "Take the Sun Crystal from the chamber before it floods",
                "deliver_crystal" => "Carry the Sun Crystal to the lighthouse",
                "secure_lighthouse" => "Repair the lighthouse lamp",
                "light_beacon" => "Light the beacon",
                "scout_forest" => "Search the forest for a hidden way to the temple",
                "report_trail" => "Blow the horn to tell the others about the trail",
                "mark_traps" => "Mark the snares on the hidden trail",
                "to_temple" => "Reach the temple across the ravine",
                "regroup" or "regroup_at_lighthouse" => "Meet the others at the lighthouse",
                "mission_lost" => "The crystal is lost in the flood",
                _ => s.Replace('_', ' '),
            };
        }

        /// <summary>The Mind View's reason for a strategy, from that character's point of view.</summary>
        public static string Why(string strategy, int who)
        {
            string s = strategy;
            int paren = s.IndexOf(" (");
            string extra = paren > 0 ? s.Substring(paren + 2).TrimEnd(')') : null;
            if (paren > 0) s = s.Substring(0, paren);
            string why = s switch
            {
                "gather_gear" => "The temple mechanism is missing its gear, and only I can fit it.",
                "gather_timber" => "The bridge is broken and I don't know another way across. Timber fixes that.",
                "repair_bridge" => "I have the timber and my tools: the bridge is the way to the temple.",
                "repair_mechanism" => "The door won't move until the brass gear is back on its axle.",
                "open_gate" => "Aria isn't here and everything is ready. Someone has to pull the lever.",
                "pull_lever" => "Gear fitted, symbols decoded: the lever is all that's left.",
                "guard_temple" or "wait_at_temple" => "The door isn't ready yet. Waiting here saves the walk back.",
                "decode_symbols" => "I read old scripts faster than anyone. The door needs them read.",
                "decode_myself" => "Meera isn't here; I'll decode the symbols myself, slowly.",
                "retrieve_crystal" or "fetch_crystal" => "The gate is open and the water leaves enough time to get in and out.",
                "deliver_crystal" => "I have the crystal. The lighthouse needs it before the storm.",
                "secure_lighthouse" => "The lamp is broken. With the crystal coming, it has to work.",
                "light_beacon" => "Crystal installed, lamp repaired. Light it!",
                "scout_forest" => "The gate is shut and the bridge is broken. There may be another way through the forest.",
                "report_trail" => "I found a hidden trail. The others don't know yet.",
                "mark_traps" => "The trail has snares. Marking them keeps the others safe.",
                "to_temple" => who == StoryIds.Aria ? "I'm the fastest and I can climb. The temple is where the gate is." : "The temple is where we're needed.",
                "regroup" or "regroup_at_lighthouse" => "Nothing left for me to do. The lighthouse is where it ends.",
                "mission_lost" => "The chamber flooded with the crystal inside.",
                _ => "",
            };
            if (extra != null) why += $" <color=#{UIKit.Hex(UIKit.Muted)}>({extra})</color>";
            return why;
        }

        public static string PlaceName(Vector3 p)
        {
            var id = StoryDirector.PlaceAt(p);
            return id != null ? IslandLayout.GetPlace(id).Name : null;
        }
    }
}
