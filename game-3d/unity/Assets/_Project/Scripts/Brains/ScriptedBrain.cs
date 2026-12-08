using OffScript.Characters;
using OffScript.Story;
using OffScript.World;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.Brains
{
    /// <summary>
    /// The rule-based planner from the 2D game (backend/app/agents/planner.py) driving a 3D character: whenever the
    /// character is idle it looks at what it knows and picks the first applicable rule — universal rules (deliver the
    /// crystal, light the beacon), then its role's rules, then regroup at the lighthouse. Movement goes through the
    /// AiBrain (NavMesh); Aria also climbs the ravine walls when no walkable way across exists.
    /// It stands aside when the player controls the character or has given it a radio order (until "carry on").
    /// </summary>
    [DefaultExecutionOrder(-5)]     // after the AiBrain, so climbing commands win
    public class ScriptedBrain : MonoBehaviour
    {
        public CharacterBody body;
        public bool Suspended { get; set; }
        public string Strategy { get; private set; } = "starting";
        public string Debug => $"phase={_phase} climbStep={_climbStep} strategy={_strategy} dest={_dest}";
        /// <summary>Where the character is heading for its current step (null while waiting or working).</summary>
        public Vector3? Destination => _phase == Phase.Moving || _phase == Phase.Climbing ? _dest : (Vector3?)null;
        public bool Climbing => _phase == Phase.Climbing;

        /// <summary>What the rules would have this character do next, without doing it (the player's guide, the Mind View).</summary>
        public struct Advice
        {
            public string Strategy;
            public StoryAction? Action;
            public StoryStation Station;
            public StoryItem Item;
            public Vector3? Where;
            public bool ClimbFirst;      // Aria: no walkable way across, climb the ravine
            public Vector3 ClimbAt;
        }
        bool _dry;
        Advice _adv;
        System.Collections.Generic.List<Advice> _collect;

        bool Dry(Advice a)
        {
            if (_collect != null)
            {
                if (!_collect.Exists(x => x.Strategy == a.Strategy)) _collect.Add(a);
                return false;                  // keep evaluating: every rule that applies becomes an option
            }
            _adv = a;
            return true;
        }

        /// <summary>
        /// Every strategy the rules allow right now, best first (options[0] is what the rules would do). The LLM Brain
        /// chooses among these; it cannot add any.
        /// </summary>
        public System.Collections.Generic.List<Advice> Options()
        {
            var list = new System.Collections.Generic.List<Advice>();
            if (D == null) return list;
            _dry = true;
            _collect = list;
            try { DecideUniversal(); DecideRole(); Regroup(); }
            finally { _dry = false; _collect = null; }
            return list;
        }

        // ------------------------------------------------------------------ the LLM's preference
        string _preferred;
        float _preferredUntil;
        /// <summary>"rules", "ai" (the Brain's choice) — shown in the Mind View.</summary>
        public string ChosenBy { get; private set; } = "rules";

        /// <summary>The Brain prefers this strategy; it's followed while the rules still allow it (and for at most 2 minutes).</summary>
        public void Prefer(string strategy, float seconds = 120f)
        {
            _preferred = strategy;
            _preferredUntil = Time.time + seconds;
            if (_phase == Phase.Moving || _phase == Phase.Waiting) _phase = Phase.Idle;   // switch now, not after the current walk
        }

        public string Preferred => _preferred != null && Time.time < _preferredUntil ? _preferred : null;

        // ------------------------------------------------------------------ the player's free order (Free rules)
        StoryAction? _freeAction;
        StoryStation _freeStation;
        StoryItem _freeItem;
        float _freeUntil;

        /// <summary>The player's order under Free rules: do this one action next (the director lets it bend the rules).</summary>
        public void FreeOrder(StoryAction action, StoryStation station, StoryItem item, float seconds = 120f)
        {
            _freeAction = action; _freeStation = station; _freeItem = item;
            _freeUntil = Time.time + seconds;
            _preferred = null;
            Suspended = false;
            if (_phase == Phase.Moving || _phase == Phase.Waiting) _phase = Phase.Idle;
        }

        public void ClearFree() => _freeAction = null;

        bool DecideFree()
        {
            if (_freeAction == null) return false;
            if (Time.time > _freeUntil || (_freeItem != null && (_freeItem.Holder != null || _freeItem.Consumed))) { _freeAction = null; return false; }
            ChosenBy = "player";
            string s = "free_order";
            if (_freeItem != null) return PickUp(s, _freeItem);
            if (_freeStation != null) return DoAt(s, _freeStation, _freeAction.Value);
            return DoHere(s, _freeAction.Value);
        }

        bool DecidePreferred()
        {
            if (Preferred == null) return false;
            var o = Options().Find(x => x.Strategy == _preferred);
            if (o.Strategy == null) { _preferred = null; return false; }      // no longer allowed (done, or the world changed)
            ChosenBy = "ai";
            return Execute(o);
        }

        bool Execute(Advice o)
        {
            if (o.Item != null) return PickUp(o.Strategy, o.Item);
            if (o.Station != null && o.Action.HasValue) return DoAt(o.Strategy, o.Station, o.Action.Value);
            if (o.Action.HasValue)
            {
                if (o.Action == StoryAction.Signal) _signalled = true;
                return DoHere(o.Strategy, o.Action.Value);
            }
            if (o.Where.HasValue) return GoTo(o.Strategy, o.Where.Value);
            return WaitFor(o.Strategy, 4f);
        }

        // ------------------------------------------------------------------ lessons from past games (Phase 11)

        /// <summary>A lesson from the team journal: "when my rules say <InsteadOf>, do <Prefer> instead" (both rule options).</summary>
        [System.Serializable]
        public class Lesson { public string id; public string character; public string instead_of; public string prefer; public string text; public string status; }

        /// <summary>This run's lessons per explorer (kept ones, plus the one being tested), set from the journal at the start.</summary>
        public static readonly System.Collections.Generic.List<Lesson>[] Lessons =
            { new System.Collections.Generic.List<Lesson>(), new System.Collections.Generic.List<Lesson>(), new System.Collections.Generic.List<Lesson>() };
        public readonly System.Collections.Generic.HashSet<string> LessonsApplied = new System.Collections.Generic.HashSet<string>();
        public Lesson ActiveLesson { get; private set; }

        static string Base(string strategy)
        {
            if (strategy == null) return null;
            int p = strategy.IndexOf(" (");
            return p > 0 ? strategy.Substring(0, p) : strategy;
        }

        bool DecideLesson()
        {
            var mine = Lessons[Who];
            if (mine.Count == 0) return false;
            string def = Base(Advise().Strategy);
            foreach (var l in mine)
            {
                if (l.instead_of != def) continue;
                var o = Options().Find(x => x.Strategy == l.prefer);
                if (o.Strategy == null) continue;
                ChosenBy = "lesson";
                ActiveLesson = l;
                if (LessonsApplied.Add(l.id)) UnityEngine.Debug.Log($"[Lesson] {body.Current.Name} applies: {l.text}");
                return Execute(o);
            }
            return false;
        }

        // ------------------------------------------------------------------ waits (what the journal learns from)

        public class WaitEpisode
        {
            public string strategy, place;
            public float start, end;
            public System.Collections.Generic.List<(string strategy, string summary)> alternatives = new System.Collections.Generic.List<(string, string)>();
        }
        public readonly System.Collections.Generic.List<WaitEpisode> Waits = new System.Collections.Generic.List<WaitEpisode>();
        WaitEpisode _wait;
        float _nextWaitCheck;

        void TrackWaits()
        {
            if (Time.time < _nextWaitCheck) return;
            _nextWaitCheck = Time.time + 1f;
            bool waiting = InControl() && _phase == Phase.Waiting && !_acts.Busy;
            string strat = Base(_strategy);
            if (waiting && _wait != null && _wait.strategy == strat) { _wait.end = D.Now; return; }
            // the planner re-decides every few seconds while it waits: a short gap is still the same wait
            if (!waiting && _wait != null && D.Now - _wait.end < 4f) return;
            if (_wait != null) { if (_wait.end - _wait.start >= 5f) Waits.Add(_wait); _wait = null; }
            if (!waiting || strat == null) return;
            _wait = new WaitEpisode { strategy = strat, place = Here() ?? "", start = D.Now, end = D.Now };
            foreach (var o in Options())
                if (Base(o.Strategy) != strat) _wait.alternatives.Add((o.Strategy, OffScript.UI.Guidance.Objective(o.Strategy, Who)));
        }

        /// <summary>Closes the open wait (end of the run).</summary>
        public void CloseWaits() { if (_wait != null && _wait.end - _wait.start >= 5f) Waits.Add(_wait); _wait = null; }

        public Advice Advise()
        {
            if (D == null) return default;
            _dry = true;
            _adv = default;
            try { if (!DecideUniversal() && !DecideRole()) Regroup(); }
            finally { _dry = false; }
            if (_adv.Where.HasValue && Who == StoryIds.Aria && IsEast(body.transform.position) != IsEast(_adv.Where.Value) &&
                !KnowsPathToTemple() && TryFaces(out var down, out _))
            {
                _adv.ClimbFirst = true;
                _adv.ClimbAt = down.TopExit(0);
            }
            return _adv;
        }

        AiBrain _ai;
        CharacterActions _acts;
        StoryDirector D => StoryDirector.Instance;
        int Who => body.profileIndex;

        // the current step
        enum Phase { Idle, Moving, Climbing, Waiting }
        Phase _phase;
        StoryAction? _action;
        StoryStation _station;
        StoryItem _item;
        Vector3 _dest;
        float _waitUntil, _recheckAt;
        string _strategy;
        // climbing macro (Aria crossing the ravine)
        ClimbFace _down, _up;
        int _climbStep;
        float _climbTimer;

        void Awake()
        {
            _ai = GetComponent<AiBrain>();
            _acts = GetComponent<CharacterActions>();
        }

        bool InControl()
        {
            if (D == null || !D.Started || D.Ended || D.IsTrapped(Who) || Suspended) return false;
            var party = Party.Instance;
            if (party == null) return false;
            return D.Mode == GameMode.Watch || party.ActiveIndex != Who;
        }

        void Update()
        {
            if (D != null && D.Started && !D.Ended) TrackWaits();
            if (!InControl()) { if (_phase != Phase.Idle && Suspended) _phase = Phase.Idle; return; }
            _ai.Quiet = true;
            if (_acts.Busy) return;
            switch (_phase)
            {
                case Phase.Idle: Decide(); break;
                case Phase.Waiting:
                    if (Time.time >= _waitUntil) _phase = Phase.Idle;
                    break;
                case Phase.Moving:
                    if (_ai.Arrived || Close(_dest, 2.2f)) { _phase = Phase.Idle; Act(); }
                    else if (_ai.Unreachable) StartClimbOrWait();
                    else if (Time.time > _recheckAt) { _recheckAt = Time.time + 3f; Recheck(); }
                    break;
                case Phase.Climbing: UpdateClimb(); break;
            }
        }

        // ------------------------------------------------------------------ decisions

        void Decide()
        {
            if (DecideFree()) return;
            if (DecidePreferred()) return;
            if (DecideLesson()) return;
            ChosenBy = "rules";
            if (!DecideUniversal() && !DecideRole()) Regroup();
        }

        void Recheck()
        {
            // Still the right thing to do? Re-run the rules; switch if the strategy changed.
            var keep = (_strategy, _action, _station, _item, _dest);
            Decide();   // a step to the same place keeps walking (MoveOrAct) instead of restarting
            if (_strategy == keep._strategy) return;
            Strategy = _strategy;
        }

        bool DecideUniversal()
        {
            var crystal = D.Item(StoryIds.Crystal);
            if (D.Flooded && crystal != null && crystal.Holder == null && !D.CrystalInstalled &&
                StoryDirector.PlaceAt(crystal.transform.position) == IslandLayout.Chamber)
                return WaitFor("mission_lost", 10f);
            if (_acts.Has(StoryIds.Crystal) && !D.CrystalInstalled)
                return DoAt("deliver_crystal", D.lighthouseStation, StoryAction.InstallCrystal);
            if (D.CrystalInstalled && D.LighthouseOperational && !D.BeaconLit)
                return DoAt("light_beacon", D.lighthouseStation, StoryAction.ActivateLighthouse);
            return false;
        }

        bool DecideRole()
        {
            switch (Who)
            {
                case StoryIds.Kabir: return Kabir();
                case StoryIds.Meera: return Meera();
                default: return Aria();
            }
        }

        bool Kabir()
        {
            var gear = D.Item(StoryIds.Gear);
            var timber = D.Item(StoryIds.Timber);
            // 1. gather: the gear while the mechanism is broken; the timber while the bridge is broken and there's no way across.
            if (!D.MechanismRepaired && gear != null && !gear.Consumed && gear.Holder == null)
                return PickUp("gather_gear", gear);
            if (!D.BridgeOpen && timber != null && !timber.Consumed && timber.Holder == null && !_acts.Has(StoryIds.Timber) && !KnowsPathToTemple())
                return PickUp("gather_timber", timber);
            // 2. repair the mechanism (needs a way to the temple first).
            if (!D.MechanismRepaired && _acts.Has(StoryIds.Gear) && _acts.Has(StoryIds.Toolkit) && (KnowsPathToTemple() || OnTempleSide()))
                return DoAt("repair_mechanism", D.templeStation, StoryAction.RepairMechanism);
            // 3. reach the temple: repair the bridge.
            if (!D.BridgeOpen && _acts.Has(StoryIds.Timber) && _acts.Has(StoryIds.Toolkit))
                return DoAt("repair_bridge", D.bridgeStation, StoryAction.RepairBridge);
            // 4. open the gate if Aria isn't at the temple to do it.
            if (D.MechanismRepaired && !D.GateOpen && Here() == IslandLayout.Temple && D.PlaceOf(StoryIds.Aria) != IslandLayout.Temple)
                return D.SymbolsDecoded ? DoAt("open_gate", D.templeStation, StoryAction.PullLever) : WaitFor("guard_temple", 5f);
            // 5. fetch the crystal if Aria isn't around and the flood leaves time.
            if (FetchCrystal()) return true;
            // 6. secure the lighthouse.
            if (!D.LighthouseOperational && _acts.Has(StoryIds.Toolkit) && (D.MechanismRepaired || D.GateOpen))
                return DoAt("secure_lighthouse", D.lighthouseStation, StoryAction.RepairLighthouse);
            return false;
        }

        bool Meera()
        {
            // 1. scout for a hidden way while the gate is shut.
            if (!D.KnowsTrail[Who] && !D.GateOpen) return DoAt("scout_forest", D.forestStation, StoryAction.DiscoverRoute);
            // 2. report the trail to the others with the horn.
            if (D.KnowsTrail[Who] && !_signalled && !EveryoneKnowsTrail()) { if (!_dry) _signalled = true; return DoHere("report_trail", StoryAction.Signal); }
            // 3. disarm the traps from whichever end she is at.
            if (D.KnowsTrail[Who] && D.TrapsActive && D.BelievesTrapped[Who])
            {
                var st = Close(D.trailTempleStation.transform.position, 40) ? D.trailTempleStation : D.forestStation;
                return DoAt("mark_traps", st, StoryAction.DetectTraps);
            }
            // 4. decode the symbols.
            if (!D.SymbolsDecoded && !D.GateOpen) return DoAt("decode_symbols", D.templeStation, StoryAction.DecodeSymbols);
            // 5. fetch the crystal if Aria is absent.
            return FetchCrystal();
        }
        bool _signalled;
        bool EveryoneKnowsTrail() => D.KnowsTrail[0] && D.KnowsTrail[1] && D.KnowsTrail[2];

        bool Aria()
        {
            var crystal = D.Item(StoryIds.Crystal);
            // 1. retrieve the crystal once the gate is open (if the flood leaves time).
            if (D.GateOpen && crystal != null && crystal.Holder == null && !D.CrystalInstalled && FloodSafe())
                return PickUp("retrieve_crystal", crystal);
            // 2. at the temple with the gate shut.
            if (!D.GateOpen && Here() == IslandLayout.Temple)
            {
                if (D.MechanismRepaired && D.SymbolsDecoded) return DoAt("pull_lever", D.templeStation, StoryAction.PullLever);
                if (D.MechanismRepaired && !D.SymbolsDecoded && D.PlaceOf(StoryIds.Meera) != IslandLayout.Temple)
                    return DoAt("decode_myself", D.templeStation, StoryAction.DecodeSymbols);
                bool waiting = WaitFor("wait_at_temple", 4f);
                // listed as an alternative (not the rules' default): decode the symbols myself instead of waiting for Meera
                if (_collect != null && !D.SymbolsDecoded) DoAt("decode_myself", D.templeStation, StoryAction.DecodeSymbols);
                return waiting;
            }
            // 3. head for the temple.
            if (!D.GateOpen) return GoTo("to_temple", D.templeStation.transform.position);
            return false;
        }

        bool FetchCrystal()
        {
            var crystal = D.Item(StoryIds.Crystal);
            if (!D.GateOpen || crystal == null || crystal.Holder != null || D.CrystalInstalled) return false;
            var ariaAt = D.PlaceOf(StoryIds.Aria);
            if (ariaAt == IslandLayout.Temple || ariaAt == IslandLayout.Chamber || Party.Instance.ActiveIndex == StoryIds.Aria && D.Mode == GameMode.Game && ariaAt != null && ariaAt != IslandLayout.Lighthouse)
                return false;
            if (!FloodSafe()) return false;
            return PickUp("fetch_crystal", crystal);
        }

        void Regroup()
        {
            var lh = D.lighthouseStation.transform.position;
            if (Close(lh, 8f)) { WaitFor("regroup", 5f); return; }
            GoTo("regroup_at_lighthouse", lh);
        }

        // ------------------------------------------------------------------ knowledge helpers

        string Here() => D.PlaceOf(Who);

        bool KnowsPathToTemple() => D.BridgeOpen || D.KnowsTrail[Who] && !D.BelievesTrapped[Who];

        bool OnTempleSide() => IsEast(body.transform.position);

        bool FloodSafe()
        {
            if (!D.GateOpen) return true;
            if (D.Flooded) return false;
            // 2D rule: enter only if the water leaves time to get in and out again plus a margin. The way in is the real
            // walking path to the crystal (NavMesh), the way out about the same.
            var crystal = D.Item(StoryIds.Crystal);
            var target = crystal != null ? crystal.transform.position : AiBrain.Approach(IslandLayout.Chamber);
            float dist = PathLength(body.transform.position, target);
            float speed = body.jogSpeed * body.Current.SpeedMultiplier * (dist > 60 ? 1.15f : 1f);   // the AI sprints long legs
            float eta = dist / speed;
            return D.FloodsAt - D.Now > eta * 2 + 6;
        }

        static NavMeshPath _probePath;

        static float PathLength(Vector3 from, Vector3 to)
        {
            if (_probePath == null) _probePath = new NavMeshPath();
            if (NavMesh.SamplePosition(from, out var a, 4f, NavMesh.AllAreas) && NavMesh.SamplePosition(to, out var b, 6f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, _probePath) && _probePath.status == NavMeshPathStatus.PathComplete)
            {
                float len = 0;
                var c = _probePath.corners;
                for (int i = 1; i < c.Length; i++) len += Vector3.Distance(c[i - 1], c[i]);
                return len;
            }
            return Vector3.Distance(from, to) * 1.4f;
        }

        /// <summary>East of the ravine and thorn wall (the temple side).</summary>
        public static bool IsEast(Vector3 p)
        {
            float x;
            if (p.z < IslandLayout.ThornWallStart.y)
            {
                // ravine centre line at this z
                var r = IslandLayout.Ravine;
                x = r[0].x;
                for (int i = 1; i < r.Length; i++)
                    if ((r[i - 1].y - p.z) * (r[i].y - p.z) <= 0) { x = Mathf.Lerp(r[i - 1].x, r[i].x, Mathf.InverseLerp(r[i - 1].y, r[i].y, p.z)); break; }
            }
            else x = Mathf.Lerp(IslandLayout.ThornWallStart.x, IslandLayout.ThornWallEnd.x,
                Mathf.InverseLerp(IslandLayout.ThornWallStart.y, IslandLayout.ThornWallEnd.y, p.z));
            return p.x > x;
        }

        // ------------------------------------------------------------------ steps

        bool PickUp(string strategy, StoryItem item)
        {
            if (_dry) return Dry(new Advice { Strategy = strategy, Action = StoryAction.PickUp, Item = item, Where = item.transform.position });
            _strategy = strategy; Strategy = strategy;
            _action = StoryAction.PickUp; _item = item; _station = null;
            return MoveOrAct(item.transform.position);
        }

        bool DoAt(string strategy, StoryStation st, StoryAction action)
        {
            if (_dry) return Dry(new Advice { Strategy = strategy, Action = action, Station = st, Where = st.transform.position });
            _strategy = strategy; Strategy = strategy;
            _action = action; _station = st; _item = null;
            return MoveOrAct(st.transform.position);
        }

        bool DoHere(string strategy, StoryAction action)
        {
            if (_dry) return Dry(new Advice { Strategy = strategy, Action = action });
            _strategy = strategy; Strategy = strategy;
            _action = action; _station = null; _item = null;
            Act();
            return true;
        }

        bool GoTo(string strategy, Vector3 where)
        {
            if (_dry) return Dry(new Advice { Strategy = strategy, Where = where });
            _strategy = strategy; Strategy = strategy;
            _action = null; _station = null; _item = null;
            return MoveOrAct(where);
        }

        bool WaitFor(string strategy, float seconds)
        {
            if (_dry) return Dry(new Advice { Strategy = strategy });
            _strategy = strategy; Strategy = strategy;
            _phase = Phase.Waiting;
            _waitUntil = Time.time + seconds;
            _ai.Wait();
            return true;
        }

        bool MoveOrAct(Vector3 where)
        {
            if (_phase == Phase.Moving && (where - _dest).sqrMagnitude < 1f) return true;
            _dest = where;
            float reach = _station != null ? _station.radius * 0.6f : 1.6f;
            if (Close(where, reach)) { Act(); return true; }
            _ai.GoTo(where, _strategy);
            _phase = Phase.Moving;
            _recheckAt = Time.time + 3f;
            // Aria doesn't walk to a dead end first: no walkable way across the ravine means climb.
            if (!_ai.LastPlanComplete && Who == StoryIds.Aria && IsEast(body.transform.position) != IsEast(where)) StartClimbOrWait();
            return true;
        }

        void Act()
        {
            _ai.Wait();
            if (_action == null) { _phase = Phase.Idle; WaitFor(_strategy, 0.5f); return; }
            CharacterActions other = null;
            if (_action == StoryAction.PickUp && _item != null && _item.Holder != null) { WaitFor(_strategy, 2f); return; }
            if (!_acts.TryStart(_action.Value, _station, _item, other, out var why))
            {
                if (_strategy == "free_order")
                {
                    // even Free rules can't do this (wrong place, already done): say so and go back to the plan
                    _freeAction = null;
                    Party.Instance?.Say(body, $"I tried, but I can't: {why}");
                }
                // Rejected: remember, wait a little, re-plan (2D: failed attempt → wait 5 s).
                WaitFor(_strategy + " (" + why + ")", 2.5f);
                return;
            }
            _phase = Phase.Idle;
        }

        bool Close(Vector3 p, float d) => new Vector2(body.transform.position.x - p.x, body.transform.position.z - p.z).magnitude < d &&
                                          Mathf.Abs(body.transform.position.y - p.y) < 6f;

        // ------------------------------------------------------------------ Aria's ravine climb

        void StartClimbOrWait()
        {
            bool crossing = IsEast(body.transform.position) != IsEast(_dest);
            if (Who == StoryIds.Aria && crossing && TryFaces(out _down, out _up))
            {
                _climbStep = 0;
                _climbTimer = 0;
                _phase = Phase.Climbing;
                Strategy = _strategy + " (climbing the ravine)";
                var top = _down.TopExit(0);
                top.y = CharacterBody.SurfaceHeight(top, _down.topY + 3);
                _ai.GoTo(top, "the climb");
                return;
            }
            // No believed path: wait and look again (2D: "await_route").
            WaitFor(_strategy + " (no way across yet)", 5f);
        }

        bool TryFaces(out ClimbFace down, out ClimbFace up)
        {
            down = up = null;
            bool east = IsEast(body.transform.position);
            foreach (var f in ClimbFace.All)
            {
                bool faceEast = f.name.EndsWith("East");
                if (faceEast == east) down = f; else up = f;
            }
            return down != null && up != null;
        }

        void UpdateClimb()
        {
            _climbTimer += Time.deltaTime;
            // Walking legs of the climb give up after a while (blocked, or the goal changed) and the planner re-decides.
            if ((_climbStep == 0 || _climbStep == 3) && _climbTimer > 60f) { _phase = Phase.Idle; return; }
            switch (_climbStep)
            {
                case 0: // walk to the top of the near face
                    if (_ai.Arrived || Close(_down.TopExit(0), 1.6f)) { _ai.Wait(); _climbStep = 1; _climbTimer = 0; }
                    else if (_ai.Unreachable) WaitFor(_strategy + " (can't reach the climb)", 5f);
                    break;
                case 1: // mount from above
                    if (body.CurrentState == CharacterBody.State.Climbing) { _climbStep = 2; break; }
                    body.Command = new MoveCommand { Interact = true, Gait = Gait.Walk };
                    if (_climbTimer > 3f) WaitFor(_strategy + " (couldn't start the climb)", 3f);
                    break;
                case 2: // climb down
                    if (body.CurrentState == CharacterBody.State.Ground) { _climbStep = 3; _climbTimer = 0; _ai.GoTo(_up.PointOnFace(0, _up.bottomY) + _up.Normal * 1.0f, "the far wall"); break; }
                    body.Command = new MoveCommand { Stick = new Vector2(0, -1), Gait = Gait.Walk };
                    break;
                case 3: // cross the ravine floor
                    if (_ai.Arrived || Close(_up.PointOnFace(0, _up.bottomY) + _up.Normal, 1.4f)) { _ai.Wait(); _climbStep = 4; _climbTimer = 0; }
                    else if (_ai.Unreachable) WaitFor(_strategy + " (ravine floor blocked)", 5f);
                    break;
                case 4: // mount from below
                    if (body.CurrentState == CharacterBody.State.Climbing) { _climbStep = 5; break; }
                    var to = _up.PointOnFace(0, _up.bottomY) - body.transform.position; to.y = 0;
                    body.Command = new MoveCommand { Interact = true, Direction = to.magnitude > 0.8f ? to.normalized * 0.4f : Vector3.zero, Gait = Gait.Walk };
                    if (_climbTimer > 4f) WaitFor(_strategy + " (couldn't start the climb)", 3f);
                    break;
                case 5: // climb up and over
                    if (body.CurrentState == CharacterBody.State.Ground) { _phase = Phase.Idle; break; }
                    body.Command = new MoveCommand { Stick = new Vector2(0, 1), Gait = Gait.Walk };
                    break;
            }
        }
    }
}
