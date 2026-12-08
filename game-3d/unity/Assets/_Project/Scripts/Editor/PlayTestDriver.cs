using OffScript.Brains;
using OffScript.Characters;
using UnityEngine;

namespace OffScript.EditorTools
{
    /// <summary>
    /// Lets automated checks drive the game in Play mode without a keyboard (used by the CLI test scripts).
    /// </summary>
    public static class PlayTestDriver
    {
        public static Party Party => Party.Instance;
        public static CharacterBody Player => Party.Instance.Active;

        public static string SetCharacter(int index)
        {
            Party.SwitchTo(index, instant: true);
            return Player.Current.Name;
        }

        /// <summary>Hold a movement input (camera-relative).</summary>
        public static void Move(float x, float y, bool sprint)
        {
            Party.player.ScriptedMove = new Vector2(x, y);
            Party.player.ScriptedSprint = sprint;
        }

        public static void Stop() => Move(0, 0, false);
        public static void Interact() => Party.player.ScriptedInteractOnce = true;
        public static void Jump() => Party.player.ScriptedJumpOnce = true;

        public static string State()
        {
            var p = Player;
            return $"{p.Current.Name} state={p.CurrentState} pos={p.transform.position} speed={p.HorizontalSpeed:0.0} " +
                   $"stamina={p.Stamina:0} grounded={p.IsGrounded}";
        }

        public static string Team()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Party.members.Length; i++)
            {
                var m = Party.members[i];
                string what = i == Party.ActiveIndex ? "PLAYER" : Party.Ai(i).Status;
                sb.Append($"{m.Current.Name}: {what} @ ({m.transform.position.x:0},{m.transform.position.z:0})  ");
            }
            return sb.ToString();
        }

        public static string Teleport(float x, float z, float yaw)
        {
            var p = new Vector3(x, 0, z);
            p.y = CharacterBody.GroundHeight(p) + 0.1f;
            Player.Teleport(p, yaw);
            Party.player.SetYaw(yaw);
            return p.ToString();
        }

        public static string StoryStatus()
        {
            var d = OffScript.Story.StoryDirector.Instance;
            if (d == null) return "no story";
            var sb = new System.Text.StringBuilder($"t={d.Now:0}s beats={d.Beats.Count} ending={d.Ending} | ");
            for (int i = 0; i < 3; i++)
            {
                var m = Party.members[i];
                var pl = m.GetComponent<ScriptedBrain>();
                var acts = m.GetComponent<OffScript.Story.CharacterActions>();
                sb.Append($"{m.Current.Name}@{d.PlaceOf(i) ?? "-"}({m.transform.position.x:0},{m.transform.position.y:0},{m.transform.position.z:0}) " +
                          $"{(acts.Busy ? "[" + acts.CurrentLabel + "]" : pl.Strategy)} carry:{string.Join("+", acts.Carrying.ConvertAll(c => c.id))} | ");
            }
            var ev = d.Events;
            for (int i = System.Math.Max(0, ev.Count - 4); i < ev.Count; i++) sb.Append($"\n   {ev[i].Time:0}s {ev[i].Kind}: {ev[i].Text}");
            return sb.ToString();
        }

        public static string AiDebug(int i)
        {
            var m = Party.members[i];
            var nav = UnityEngine.AI.NavMesh.SamplePosition(m.transform.position, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas);
            return $"{m.Current.Name}: {m.GetComponent<ScriptedBrain>().Debug} | {m.GetComponent<AiBrain>().Debug} | navmesh within 4 m: {nav} ({(nav ? Vector3.Distance(hit.position, m.transform.position) : -1):0.0} m) state={m.CurrentState} frozen={m.Frozen}";
        }

        public static string EndSummary()
        {
            var d = OffScript.Story.StoryDirector.Instance;
            if (d == null) return "no story";
            string who(int i) => i >= 0 ? OffScript.Story.StoryDirector.Name(i) : "nobody";
            var obj = string.Join(", ", d.Objectives.ConvertAll(o => $"{o.Id}={(o.Done == true ? "done" : o.Done == false ? "FAILED" : "pending")}"));
            return $"{d.EndingTitle} — {d.EndingExplanation} | at {d.Now:0}s | temple routes A:{d.TempleRoute[0]} K:{d.TempleRoute[1]} M:{d.TempleRoute[2]} " +
                   $"| gate by {who(d.GateOpenedBy)}, crystal by {who(d.CrystalTakenBy)} | {obj}";
        }

        public static void StartRun(bool watch, int player, float speed)
        {
            OffScript.Story.GameSession.WatchSpeed = speed;
            OffScript.Story.GameSession.Restart(watch ? OffScript.Story.GameMode.Watch : OffScript.Story.GameMode.Game, player);
        }

        /// <summary>Clicks the visible on-screen button whose label contains the text (menus, ending report).</summary>
        public static string Press(string label)
        {
            foreach (var b in Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
            {
                if (!b.isActiveAndEnabled || !b.interactable) continue;
                foreach (var t in b.GetComponentsInChildren<UnityEngine.UI.Text>())
                    if (t.text == label || t.text.StartsWith(label + " ") || (label.Length > 6 && t.text.Contains(label))) { b.onClick.Invoke(); return "pressed " + t.text; }
            }
            return "no button '" + label + "'";
        }

        /// <summary>Holds keys down (by Input System key name, e.g. "M", "Escape", "Digit2"); KeysUp releases them.</summary>
        public static void KeyDown(params string[] keys)
        {
            var list = new System.Collections.Generic.List<UnityEngine.InputSystem.Key>();
            foreach (var k in keys) list.Add((UnityEngine.InputSystem.Key)System.Enum.Parse(typeof(UnityEngine.InputSystem.Key), k, true));
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(UnityEngine.InputSystem.Keyboard.current,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(list.ToArray()));
        }

        public static void KeysUp() => UnityEngine.InputSystem.InputSystem.QueueStateEvent(UnityEngine.InputSystem.Keyboard.current,
            new UnityEngine.InputSystem.LowLevel.KeyboardState());

        /// <summary>
        /// One step of a "new player" who only follows the HUD: go to the gold marker (teleport, to keep tests short),
        /// then press what the prompt offers (E, or G for the horn).
        /// </summary>
        public static string GuideStep()
        {
            var w = OffScript.UI.StoryHUD.ObjectiveWhere;
            var text = OffScript.UI.StoryHUD.ObjectiveText ?? "";
            var acts = Player.GetComponent<OffScript.Story.CharacterActions>();
            if (OffScript.Story.StoryDirector.Instance.Ended) return "ENDED";
            if (acts.Busy) return "busy: " + acts.CurrentLabel;
            if (w.HasValue)
            {
                var p = Player.transform.position;
                var d = new Vector2(w.Value.x - p.x, w.Value.z - p.z);
                if (d.magnitude > 2.2f)
                {
                    var stand = new Vector2(w.Value.x, w.Value.z) - d.normalized * 1.4f;
                    Teleport(stand.x, stand.y, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
                    return "went to marker for: " + text;
                }
            }
            if (text.Contains("[G]")) { acts.TryStart(OffScript.Story.StoryAction.Signal, null, null, null, out var why); return "G: " + text + (why != null ? " (" + why + ")" : ""); }
            var options = OffScript.Story.StoryInteraction.Here(acts);
            string what = options.Count > 0 ? options[0].Label + (options[0].Blocked != null ? " BLOCKED: " + options[0].Blocked : "") : "nothing here";
            Interact();
            return "E (" + what + ") for: " + text;
        }

        /// <summary>Talk on the radio to explorer `who` (0 Aria, 1 Kabir, 2 Meera).</summary>
        public static string Radio(int who, string message)
        {
            var r = Object.FindFirstObjectByType<OffScript.UI.RadioChat>();
            if (r == null) return "no radio";
            r.SendTo(who, message);
            return "sent";
        }

        public static string Ui()
        {
            return $"inMenu={OffScript.Story.GameSession.InMenu} menuOpen={OffScript.UI.GameMenus.MenuOpen} paused={OffScript.Story.GameSession.Paused} " +
                   $"map={OffScript.UI.MapUI.FullOpen} ending={OffScript.UI.StoryHUD.EndingShown} started={OffScript.Story.StoryDirector.Instance?.Started} " +
                   $"objective='{OffScript.UI.StoryHUD.ObjectiveText}' at {OffScript.UI.StoryHUD.ObjectiveWhere} timeScale={Time.timeScale}";
        }

        public static string LastRadio(int n)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = Mathf.Max(0, Party.Radio.Count - n); i < Party.Radio.Count; i++)
                sb.Append($"[{Party.Radio[i].Who}] {Party.Radio[i].Text}  ");
            return sb.ToString();
        }
    }
}
