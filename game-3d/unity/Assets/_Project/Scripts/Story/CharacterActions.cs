using System.Collections.Generic;
using OffScript.Characters;
using UnityEngine;

namespace OffScript.Story
{
    /// <summary>
    /// What one character carries and the story action they are doing. Actions take time (StoryTiming / Abilities);
    /// while busy the character stands and works (kneels for repairs). As in the 2D game, the rules are checked when the
    /// action starts AND again when it finishes; if they no longer hold, the action fails with a reason.
    /// </summary>
    public class CharacterActions : MonoBehaviour
    {
        public CharacterBody body;

        public readonly List<StoryItem> Carrying = new List<StoryItem>();
        public bool Busy => _busyFor > 0;
        public StoryAction? Current { get; private set; }
        public string CurrentLabel { get; private set; }
        public float Progress01 => _busyTotal > 0 ? 1 - _busyFor / _busyTotal : 0;
        public int Who => body.profileIndex;

        float _busyFor, _busyTotal;
        StoryStation _station;
        StoryItem _item;
        CharacterActions _other;
        static readonly int WorkHash = Animator.StringToHash("Work");
        static readonly int PickUpHash = Animator.StringToHash("PickUp");

        public bool Has(string itemId)
        {
            foreach (var i in Carrying) if (i.id == itemId) return true;
            return false;
        }

        public StoryItem Get(string itemId)
        {
            foreach (var i in Carrying) if (i.id == itemId) return i;
            return null;
        }

        /// <summary>Start an action. Returns false with a human reason if the rules say no.</summary>
        public bool TryStart(StoryAction action, StoryStation station, StoryItem item, CharacterActions other, out string reason)
        {
            reason = null;
            if (Busy) { reason = "Busy."; return false; }
            var d = StoryDirector.Instance;
            if (d == null || d.Ended) { reason = "The story is over."; return false; }
            reason = d.Check(this, action, station, item, other);
            if (reason != null) return false;
            float secs = Abilities.Duration(Who, action) ?? Abilities.FreeDuration(action);   // Free rules: not their skill, so slower
            _station = station; _item = item; _other = other;
            Current = action;
            CurrentLabel = action == StoryAction.PickUp && item != null ? $"Picking up the {item.displayName}" : Abilities.Verb(action);
            _busyFor = _busyTotal = secs;
            body.Frozen = true;
            if (station != null) Face(station.transform.position);
            else if (item != null) Face(item.transform.position);
            if (body.animator != null)
            {
                if (action == StoryAction.PickUp || action == StoryAction.Drop || action == StoryAction.Give) body.animator.SetTrigger(PickUpHash);
                else body.animator.SetInteger(WorkHash, IsKneeling(action) ? 1 : 2);
            }
            d.OnActionStarted(this, action, station, item);
            return true;
        }

        static bool IsKneeling(StoryAction a) =>
            a == StoryAction.RepairBridge || a == StoryAction.RepairMechanism || a == StoryAction.RepairLighthouse ||
            a == StoryAction.ClearRoute || a == StoryAction.DetectTraps || a == StoryAction.DiscoverRoute;

        /// <summary>Held in place for a while without an action (caught in a snare).</summary>
        public void Stuck(float seconds, string label)
        {
            Current = null;
            CurrentLabel = label;
            _busyFor = _busyTotal = seconds;
            body.Frozen = true;
            if (body.animator != null) body.animator.SetInteger(WorkHash, 1);
        }

        void Face(Vector3 p)
        {
            var d = p - body.transform.position;
            d.y = 0;
            if (d.sqrMagnitude > 0.01f) body.transform.rotation = Quaternion.LookRotation(d);
        }

        void Update()
        {
            if (_busyFor <= 0) return;
            _busyFor -= Time.deltaTime;
            if (_busyFor > 0) return;
            _busyFor = 0;
            var a = Current;
            Current = null;
            CurrentLabel = null;
            if (!(StoryDirector.Instance != null && StoryDirector.Instance.IsTrapped(Who))) body.Frozen = false;
            if (body.animator != null) body.animator.SetInteger(WorkHash, 0);
            if (a.HasValue && StoryDirector.Instance != null)
                StoryDirector.Instance.CompleteAction(this, a.Value, _station, _item, _other);
        }

        // ------------------------------------------------------------------ inventory (called by the director's rules)

        public void Take(StoryItem item)
        {
            Carrying.Add(item);
            item.AttachTo(body);
            RefreshEncumbrance();
        }

        public void Release(StoryItem item)
        {
            Carrying.Remove(item);
            RefreshEncumbrance();
        }

        void RefreshEncumbrance()
        {
            bool heavy = false;
            foreach (var i in Carrying) heavy |= i.heavy;
            body.Encumbered = heavy;
        }
    }
}
