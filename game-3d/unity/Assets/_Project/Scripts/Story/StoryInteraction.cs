using System.Collections.Generic;
using UnityEngine;

namespace OffScript.Story
{
    /// <summary>
    /// What the player's character could do right here: the options shown in the context prompt and run by E (act),
    /// X (drop / give to a teammate next to you) and G (Meera's signal horn).
    /// </summary>
    public static class StoryInteraction
    {
        public struct Option
        {
            public StoryAction Action;
            public StoryStation Station;
            public StoryItem Item;
            public CharacterActions Other;
            public string Label;
            public string Blocked;     // null = allowed
            public float Seconds;
        }

        static readonly List<Option> _buffer = new List<Option>();

        /// <summary>Options for E, best first (allowed ones before blocked ones).</summary>
        public static List<Option> Here(CharacterActions a)
        {
            _buffer.Clear();
            var d = StoryDirector.Instance;
            if (d == null || a == null) return _buffer;
            var pos = a.body.transform.position;

            foreach (var item in d.items)
            {
                if (item == null || item.Holder != null || item.Consumed || !item.portable) continue;
                var off = item.transform.position - pos;
                if (new Vector2(off.x, off.z).magnitude > 2.8f || Mathf.Abs(off.y) > 3.5f) continue;
                Add(a, StoryAction.PickUp, null, item, null, $"Pick up the {item.displayName}");
            }
            foreach (var st in Object.FindObjectsByType<StoryStation>(FindObjectsSortMode.None))
            {
                if (!st.InReach(pos)) continue;
                foreach (var act in st.actions)
                {
                    if (Abilities.Duration(a.Who, act) == null) continue;     // not this character's job at all
                    Add(a, act, st, null, null, Abilities.Verb(act));
                }
            }
            // finished jobs ("The lamp already works.") aren't options any more
            _buffer.RemoveAll(o => o.Blocked != null && (o.Blocked.Contains("already") || o.Blocked.Contains("is open") || o.Blocked.Contains("are decoded")));
            _buffer.Sort((x, y) => (x.Blocked == null ? 0 : 1).CompareTo(y.Blocked == null ? 0 : 1));
            return _buffer;
        }

        /// <summary>X: give the last carried item to a teammate within reach, or else put it down.</summary>
        public static Option? DropOrGive(CharacterActions a)
        {
            if (a.Carrying.Count == 0) return null;
            var d = StoryDirector.Instance;
            var item = a.Carrying[a.Carrying.Count - 1];
            if (item.id == StoryIds.Toolkit && a.Carrying.Count > 1) item = a.Carrying[a.Carrying.Count - 2];
            for (int i = 0; i < 3; i++)
            {
                var other = d.Actions(i);
                if (other == a || Vector3.Distance(other.body.transform.position, a.body.transform.position) > 3.5f) continue;
                var why = d.Check(a, StoryAction.Give, null, item, other);
                return new Option { Action = StoryAction.Give, Item = item, Other = other, Blocked = why,
                    Label = $"Give the {item.displayName} to {StoryDirector.Name(other.Who)}", Seconds = StoryTiming.ItemSeconds };
            }
            return new Option { Action = StoryAction.Drop, Item = item, Label = $"Put down the {item.displayName}",
                Blocked = d.Check(a, StoryAction.Drop, null, item, null), Seconds = StoryTiming.ItemSeconds };
        }

        static void Add(CharacterActions a, StoryAction act, StoryStation st, StoryItem item, CharacterActions other, string label)
        {
            var d = StoryDirector.Instance;
            _buffer.Add(new Option
            {
                Action = act, Station = st, Item = item, Other = other, Label = label,
                Blocked = d.Check(a, act, st, item, other),
                Seconds = Abilities.Duration(a.Who, act) ?? 0,
            });
        }

        public static bool Run(CharacterActions a, Option o, out string why) =>
            a.TryStart(o.Action, o.Station, o.Item, o.Other, out why);
    }
}
