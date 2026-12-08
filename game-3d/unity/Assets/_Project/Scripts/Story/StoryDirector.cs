using System.Collections.Generic;
using System.Linq;
using OffScript.Brains;
using OffScript.Characters;
using OffScript.Environment;
using OffScript.World;
using UnityEngine;

namespace OffScript.Story
{
    /// <summary>
    /// The story, ported from the 2D game (backend/app/engine + agents/director.py) onto the 3D island:
    /// rules for every action and what they do to the world, the clock that drives the storm, arrivals and the route
    /// each character took, story beats, traps, the flood, storm warnings, objectives and the four endings.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class StoryDirector : MonoBehaviour
    {
        public static StoryDirector Instance { get; private set; }

        [Header("Scene")]
        public Party party;
        public GreyboxToggles toggles;
        public StormController storm;
        public StoryItem[] items;
        public StoryStation bridgeStation, templeStation, lighthouseStation, forestStation, trailTempleStation;
        public Transform[] snares;
        public GameObject[] snareMarkers;
        public Transform chamberWater;
        public GameObject floodWall;
        public Transform gearFixture, crystalSocket, lever;
        public Renderer[] glyphs;
        public Vector3 bridgeWest, bridgeEast;
        public Vector3 trailGap;
        public ClimbFace eastClimbFace;
        public GameObject fallenTreePrefab, rockslidePrefab;

        // ---------------------------------------------------------------- state
        public GameMode Mode { get; private set; }
        /// <summary>False while the main menu shows: the clock, the planners and the storm wait.</summary>
        public bool Started { get; private set; }
        public float Now => Started ? Time.time - _start : 0f;
        public float? DeadlineAt { get; private set; }
        public float Remaining => DeadlineAt.HasValue ? Mathf.Max(0, DeadlineAt.Value - Now) : float.PositiveInfinity;
        public bool Ended => Ending != Ending.None;
        public Ending Ending { get; private set; }
        public string EndingTitle { get; private set; }
        public string EndingExplanation { get; private set; }

        public bool BridgeOpen { get; private set; }
        public bool TrailDiscovered { get; private set; }
        public bool TrapsActive { get; private set; } = true;
        public bool MechanismRepaired { get; private set; }
        public bool SymbolsDecoded { get; private set; }
        public bool GateOpen { get; private set; }
        public float FloodsAt { get; private set; } = float.PositiveInfinity;
        public bool Flooded { get; private set; }
        public bool LighthouseOperational { get; private set; }
        public bool CrystalInstalled { get; private set; }
        public bool BeaconLit { get; private set; }

        public readonly bool[] KnowsTrail = new bool[3];
        public readonly bool[] BelievesTrapped = new bool[3];
        readonly bool[] _trapped = new bool[3];
        public bool IsTrapped(int who) => _trapped[who];

        public readonly List<StoryEvent> Events = new List<StoryEvent>();
        public readonly List<Objective> Objectives = new List<Objective>
        {
            new Objective { Id = "restore_light", Title = "Restore the light", Optional = false },
            new Objective { Id = "bridge_restored", Title = "Secure the return route", Optional = true },
            new Objective { Id = "no_trap_injuries", Title = "No one hurt by traps", Optional = true },
            new Objective { Id = "nobody_left_behind", Title = "Nobody left behind", Optional = true },
        };
        public readonly Dictionary<string, float> Beats = new Dictionary<string, float>();
        public readonly List<Obstruction> Obstructions = new List<Obstruction>();

        // signature for "An Unexpected Route"
        public int GateOpenedBy { get; private set; } = -1;
        public int CrystalTakenBy { get; private set; } = -1;
        public readonly string[] TempleRoute = new string[3];
        readonly string[] _lastCrossing = new string[3];
        readonly string[] _place = new string[3];
        public readonly List<string>[] Visited = { new List<string>(), new List<string>(), new List<string>() };
        public int TwistsUsed { get; private set; }
        float _lastTwist = -999, _start, _floodWarnAt = float.PositiveInfinity;
        readonly HashSet<float> _warningsFired = new HashSet<float>();
        readonly bool[] _snareSpent = new bool[8];
        float _waterBase;

        public event System.Action<StoryEvent> EventRecorded;
        public event System.Action EndingReached;

        // ---------------------------------------------------------------- lifecycle

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            Mode = GameSession.Mode;
            if (chamberWater != null) _waterBase = chamberWater.position.y;
            if (floodWall != null) floodWall.SetActive(false);
            GreyboxToggles.DebugKeys = false;
            foreach (var m in snareMarkers) if (m) m.SetActive(false);
            toggles.Set(bridgeRepaired: false, trailOpen: false, gateOpen: false);
            // Kabir starts with his toolkit.
            var kit = Item(StoryIds.Toolkit);
            if (kit != null) Actions(StoryIds.Kabir).Take(kit);
            if (!GameSession.InMenu && !GameSession.IntroPending) Begin();   // otherwise the menu / the opening starts it
        }

        /// <summary>Starts the clock and the story (straight away, or when the player leaves the main menu).</summary>
        public void Begin()
        {
            if (Started) return;
            Started = true;
            Mode = GameSession.Mode;
            _start = Time.time;
            DeadlineAt = Mode == GameMode.Game ? StoryTiming.Deadline : (float?)null;
            Beat("landing");
            Record("run_started", -1, Mode == GameMode.Game
                ? $"You are {party.Active.Current.Name}. The storm arrives in {StoryTiming.Deadline / 60:0} minutes."
                : "Watch Mode: the three explorers act on their own.");
        }

        public CharacterActions Actions(int who) => party.members[who].GetComponent<CharacterActions>();
        public StoryItem Item(string id) => items.FirstOrDefault(i => i != null && i.id == id);

        public static string PlaceAt(Vector3 p)
        {
            var xz = new Vector2(p.x, p.z);
            foreach (var pl in IslandLayout.Places)
            {
                if (Vector2.Distance(xz, pl.XZ) > pl.Radius) continue;
                if (pl.Id == IslandLayout.Chamber && p.y > IslandLayout.ChamberFloor + 8f) continue;   // on the plateau above
                return pl.Id;
            }
            return null;
        }

        public string PlaceOf(int who) => PlaceAt(party.members[who].transform.position);

        // ---------------------------------------------------------------- rules

        // ------------------------------------------------------------------ Free rules (the player's radio orders only)
        readonly StoryAction?[] _freePass = new StoryAction?[3];
        readonly float[] _freeUntil = new float[3];

        /// <summary>The player ordered this explorer, under Free rules, to do one action: for the next two minutes it may do
        /// it even without the skill, the strength, the tools or the earlier steps. It still has to be at the right place,
        /// can't redo what's done, and the Sun Crystal itself must still be carried to the lamp.</summary>
        public void GrantFree(int who, StoryAction action, float seconds = 120f)
        {
            _freePass[who] = action;
            _freeUntil[who] = Time.time + seconds;
        }

        public bool Free(int who, StoryAction action) => _freePass[who] == action && Time.time < _freeUntil[who];

        /// <summary>Why this action is not allowed right now (null = allowed). Mirrors backend/app/engine/rules.py.</summary>
        public string Check(CharacterActions a, StoryAction action, StoryStation st, StoryItem item, CharacterActions other)
        {
            int who = a.Who;
            if (_trapped[who]) return "Trapped in the flooded chamber.";
            bool free = Free(who, action);
            if (!free && Abilities.Duration(who, action) == null) return $"{Name(who)} can't do that.";
            bool At(StoryStation s) => s != null && st == s && s.InReach(a.body.transform.position);
            switch (action)
            {
                case StoryAction.PickUp:
                    if (item == null || item.Holder != null || item.Consumed) return "Nothing to pick up.";
                    if (!item.portable) return $"The {item.displayName} is fixed in place.";
                    if (Flat(item.transform.position - a.body.transform.position) > 2.8f ||
                        Mathf.Abs(item.transform.position.y - a.body.transform.position.y) > 3.5f) return "Too far away.";
                    if (!free && item.heavy && !Abilities.CanCarryHeavy(who)) return $"The {item.displayName} is too heavy for {Name(who)}.";
                    if (!free && a.Carrying.Count >= Abilities.CarryCapacity(who)) return "Hands full.";
                    return null;
                case StoryAction.Drop:
                    return item != null && a.Carrying.Contains(item) ? null : "Not carrying that.";
                case StoryAction.Give:
                    if (item == null || !a.Carrying.Contains(item)) return "Not carrying that.";
                    if (other == null || Vector3.Distance(other.body.transform.position, a.body.transform.position) > 3.5f) return "Nobody close enough.";
                    if (other.Busy) return $"{Name(other.Who)} is busy.";
                    if (item.heavy && !Abilities.CanCarryHeavy(other.Who)) return $"Too heavy for {Name(other.Who)}.";
                    if (other.Carrying.Count >= Abilities.CarryCapacity(other.Who)) return $"{Name(other.Who)}'s hands are full.";
                    return null;
                case StoryAction.Signal:
                    return null;
                case StoryAction.DiscoverRoute:
                    return At(forestStation) || At(trailTempleStation) ? null : "Search at the forest's edge or by the temple.";
                case StoryAction.DetectTraps:
                    if (!(At(forestStation) || At(trailTempleStation))) return "Go to an end of the hidden trail.";
                    if (!free && !KnowsTrail[who]) return "No known trail here.";
                    if (!TrapsActive) return "The traps are already marked.";
                    return null;
                case StoryAction.RepairBridge:
                    if (!At(bridgeStation)) return "Go to the broken bridge.";
                    if (BridgeOpen) return "The bridge is already repaired.";
                    if (IsObstructed(StoryIds.MainBridge)) return "Clear the bridge first.";
                    if (!free && !a.Has(StoryIds.Timber)) return "Needs the timber planks.";
                    if (!free && !a.Has(StoryIds.Toolkit)) return "Needs the toolkit.";
                    return null;
                case StoryAction.ClearRoute:
                    return st != null && st.obstruction != null && st.InReach(a.body.transform.position) ? null : "Nothing to clear here.";
                case StoryAction.RepairMechanism:
                    if (!At(templeStation)) return "Go to the temple door.";
                    if (MechanismRepaired) return "The mechanism already works.";
                    if (!free && !a.Has(StoryIds.Gear)) return "Needs the brass gear from the harbour.";
                    if (!free && !a.Has(StoryIds.Toolkit)) return "Needs the toolkit.";
                    return null;
                case StoryAction.DecodeSymbols:
                    if (!At(templeStation)) return "Go to the temple door.";
                    return SymbolsDecoded ? "Already decoded." : null;
                case StoryAction.PullLever:
                    if (!At(templeStation)) return "Go to the temple door.";
                    if (GateOpen) return "The gate is already open.";
                    if (!free && !MechanismRepaired) return "The mechanism is broken: a gear is missing.";
                    if (!free && !SymbolsDecoded) return "The symbols haven't been decoded.";
                    return null;
                case StoryAction.RepairLighthouse:
                    if (!At(lighthouseStation)) return "Go to the lighthouse.";
                    if (LighthouseOperational) return "The lamp already works.";
                    return free || a.Has(StoryIds.Toolkit) ? null : "Needs the toolkit.";
                case StoryAction.InstallCrystal:
                    if (!At(lighthouseStation)) return "Go to the lighthouse.";
                    if (CrystalInstalled) return "The crystal is already installed.";
                    return a.Has(StoryIds.Crystal) ? null : "Needs the Sun Crystal.";
                case StoryAction.ActivateLighthouse:
                    if (!At(lighthouseStation)) return "Go to the lighthouse.";
                    if (BeaconLit) return "The beacon is already lit.";
                    if (!CrystalInstalled) return "The Sun Crystal isn't in the lamp.";
                    if (!free && !LighthouseOperational) return "The lamp needs repairing first.";
                    return null;
            }
            return "Not possible.";
        }

        public void OnActionStarted(CharacterActions a, StoryAction action, StoryStation st, StoryItem item)
        {
            if (action == StoryAction.PickUp || action == StoryAction.Drop || action == StoryAction.Give) return;
            Record("action_started", a.Who, $"{Name(a.Who)}: {Abilities.Verb(action).ToLowerInvariant()}…", quiet: true);
        }

        public void CompleteAction(CharacterActions a, StoryAction action, StoryStation st, StoryItem item, CharacterActions other)
        {
            if (Ended) return;
            string why = Check(a, action, st, item, other);
            if (why != null)
            {
                Record("action_failed", a.Who, $"{Name(a.Who)} couldn't {Abilities.Verb(action).ToLowerInvariant()}: {why}");
                return;
            }
            int who = a.Who;
            if (Free(who, action))
            {
                // the player's free order is used up; say plainly that a rule was bent, so Mind View and the record show it
                _freePass[who] = null;
                a.GetComponent<OffScript.Brains.ScriptedBrain>()?.ClearFree();
                string bent = Abilities.Duration(who, action) == null ? $"{Name(who)} isn't trained for this, but does it anyway on your order."
                                                                       : $"{Name(who)} skips the usual steps on your order.";
                Record("rule_bent", who, bent);
            }
            switch (action)
            {
                case StoryAction.PickUp:
                    a.Take(item);
                    if (item.id == StoryIds.Crystal && CrystalTakenBy < 0) CrystalTakenBy = who;
                    Record("item_picked_up", who, $"{Name(who)} picked up the {item.displayName}.", quiet: item.id != StoryIds.Crystal);
                    break;
                case StoryAction.Drop:
                    a.Release(item);
                    item.DropAt(a.body.transform.position + a.body.transform.forward * 0.8f);
                    Record("item_dropped", who, $"{Name(who)} put down the {item.displayName}.", quiet: true);
                    break;
                case StoryAction.Give:
                    a.Release(item);
                    other.Take(item);
                    Record("item_given", who, $"{Name(who)} gave the {item.displayName} to {Name(other.Who)}.");
                    break;
                case StoryAction.Signal:
                    for (int i = 0; i < 3; i++)
                    {
                        KnowsTrail[i] |= KnowsTrail[who];
                        BelievesTrapped[i] = KnowsTrail[who] ? BelievesTrapped[who] : BelievesTrapped[i];
                    }
                    Record("signalled", who, KnowsTrail[who]
                        ? $"{Name(who)} sounds the horn: \"A hidden trail runs from the forest to the temple{(TrapsActive ? " — it's trapped" : ", traps marked")}!\""
                        : $"{Name(who)} sounds the horn.");
                    break;
                case StoryAction.DiscoverRoute:
                    if (!TrailDiscovered)
                    {
                        TrailDiscovered = true;
                        toggles.Set(BridgeOpen, trailOpen: true, gateOpen: GateOpen);
                        Record("route_discovered", who, $"{Name(who)} found a hidden trail through the thorns to the temple. It's lined with old snares.");
                    }
                    else Record("searched", who, $"{Name(who)} searched, but found nothing new.");
                    LearnTrailNear(st.transform.position, who);
                    break;
                case StoryAction.DetectTraps:
                    TrapsActive = false;
                    foreach (var m in snareMarkers) if (m) m.SetActive(true);
                    for (int i = 0; i < 3; i++) if (KnowsTrail[i] && Near(i, st.transform.position, 60)) BelievesTrapped[i] = false;
                    BelievesTrapped[who] = false;
                    Record("traps_marked", who, $"{Name(who)} found and marked every snare on the trail.");
                    break;
                case StoryAction.RepairBridge:
                    var timber = a.Get(StoryIds.Timber);
                    if (timber != null)     // under Free rules the bridge can be patched without the planks
                    {
                        a.Release(timber);
                        timber.PlaceInto(toggles.bridgeRepairSpan.transform, visible: false);
                    }
                    BridgeOpen = true;
                    toggles.Set(bridgeRepaired: true, TrailDiscovered, GateOpen);
                    SetObjective("bridge_restored", true);
                    Record("bridge_repaired", who, $"{Name(who)} repaired the Main Bridge.");
                    break;
                case StoryAction.ClearRoute:
                    var obs = st.obstruction;
                    Obstructions.Remove(obs);
                    Record("route_cleared", who, $"{Name(who)} cleared the {RouteName(obs.routeId)}.");
                    Destroy(obs.gameObject);
                    break;
                case StoryAction.RepairMechanism:
                    var gear = a.Get(StoryIds.Gear);
                    if (gear != null)       // under Free rules the mechanism can be forced without the gear
                    {
                        a.Release(gear);
                        gear.PlaceInto(gearFixture, visible: true);
                    }
                    MechanismRepaired = true;
                    Record("mechanism_repaired", who, $"{Name(who)} fitted the brass gear: the temple mechanism turns again.");
                    break;
                case StoryAction.DecodeSymbols:
                    SymbolsDecoded = true;
                    var mpb = new MaterialPropertyBlock();
                    foreach (var g in glyphs) { if (!g) continue; g.GetPropertyBlock(mpb); mpb.SetColor("_EmissionColor", new Color(2.2f, 1.6f, 0.4f)); g.SetPropertyBlock(mpb); }
                    Record("symbols_decoded", who, $"{Name(who)} decoded the symbols on the gate.");
                    break;
                case StoryAction.PullLever:
                    GateOpen = true;
                    GateOpenedBy = who;
                    toggles.Set(BridgeOpen, TrailDiscovered, gateOpen: true);
                    if (lever) lever.localRotation = Quaternion.Euler(-60, 0, 0);
                    FloodsAt = Now + StoryTiming.FloodSeconds;
                    _floodWarnAt = Now + StoryTiming.FloodWarningSeconds;
                    Beat("puzzle_solved");
                    Record("gate_opened", who, $"{Name(who)} pulled the lever. The gate grinds open — and water starts pouring into the chamber below!");
                    break;
                case StoryAction.RepairLighthouse:
                    LighthouseOperational = true;
                    Record("lighthouse_repaired", who, $"{Name(who)} repaired the lighthouse lamp.");
                    break;
                case StoryAction.InstallCrystal:
                    var crystal = a.Get(StoryIds.Crystal);
                    a.Release(crystal);
                    crystal.PlaceInto(crystalSocket, visible: true);
                    CrystalInstalled = true;
                    Record("crystal_installed", who, $"{Name(who)} set the Sun Crystal into the lamp.");
                    break;
                case StoryAction.ActivateLighthouse:
                    BeaconLit = true;
                    Record("lighthouse_activated", who, $"{Name(who)} lit the beacon! Its light sweeps across Aether.");
                    if (storm) storm.BeaconLit = true;
                    break;
            }
            CheckBeats();
            CheckEnding();
        }

        void LearnTrailNear(Vector3 p, int who)
        {
            // The discoverer, and anyone standing with them, learn the trail and that it is trapped.
            for (int i = 0; i < 3; i++)
            {
                if (i != who && !Near(i, p, 25)) continue;
                KnowsTrail[i] = true;
                BelievesTrapped[i] = TrapsActive;
            }
        }

        bool Near(int who, Vector3 p, float d) => Vector3.Distance(party.members[who].transform.position, p) < d;
        public bool IsObstructed(string routeId) => Obstructions.Any(o => o != null && o.routeId == routeId);

        // ---------------------------------------------------------------- every frame

        void Update()
        {
            if (!Started) { if (storm != null) storm.Progress = 0; return; }
            if (storm != null)
                // The sky is the clock: in Game Mode the storm arrives exactly at the deadline (a "storm closer" twist
                // speeds it up); Watch Mode has no deadline and runs on the typical story length.
                storm.Progress = Mode == GameMode.Game && DeadlineAt.HasValue
                    ? Mathf.Clamp01(Now / DeadlineAt.Value)
                    : Mathf.Clamp01(Now / StoryTiming.Deadline) * 0.92f;
            if (Ended) return;
            TrackCharacters();
            TrackSnares();
            UpdateFlood();
            StormWarnings();
            CheckBeats();
            CheckEnding();
        }

        void TrackCharacters()
        {
            for (int i = 0; i < 3; i++)
            {
                var b = party.members[i];
                var pos = b.transform.position;
                // Route crossings, for the "unexpected route" signature.
                if (pos.y > 18f && DistanceToSegment(pos, bridgeWest, bridgeEast) < 2.2f) _lastCrossing[i] = StoryIds.MainBridge;
                if (b.CurrentFace == eastClimbFace && b.CurrentState != CharacterBody.State.Ground) _lastCrossing[i] = StoryIds.RavineClimb;
                if (Flat(pos - trailGap) < 6f) _lastCrossing[i] = StoryIds.ForestTrail;

                string place = PlaceAt(pos);
                if (place == _place[i]) continue;
                _place[i] = place;
                if (place == null) continue;
                if (Visited[i].Count == 0 || Visited[i][Visited[i].Count - 1] != place) Visited[i].Add(place);
                if (place == IslandLayout.Temple && TempleRoute[i] == null) TempleRoute[i] = _lastCrossing[i] ?? "unknown";
                if (place == IslandLayout.Bridge) Beat("bridge_broken");
                if (place == IslandLayout.Temple) Beat("temple_reached");
                if (place == IslandLayout.Chamber) Beat("chamber_entered");
                Record("arrived", i, $"{Name(i)} reached the {IslandLayout.GetPlace(place).Name}.", quiet: true);
            }
        }

        void TrackSnares()
        {
            if (!TrapsActive || snares == null) return;
            for (int s = 0; s < snares.Length; s++)
            {
                if (_snareSpent[s] || snares[s] == null) continue;
                for (int i = 0; i < 3; i++)
                {
                    var b = party.members[i];
                    if (Abilities.Has(i, Ability.Climb)) continue;              // Aria steps over them (2D: hazard bypass = climb)
                    // A snare covers the trail's full width: in the 2D game anyone using the trapped trail is caught.
                    if (!b.IsGrounded || Flat(b.transform.position - snares[s].position) > 2.6f) continue;
                    _snareSpent[s] = true;
                    snares[s].localScale = new Vector3(snares[s].localScale.x * 0.6f, snares[s].localScale.y * 4f, snares[s].localScale.z * 0.6f);
                    Actions(i).Stuck(StoryTiming.TrapPenalty, "Caught in a snare!");
                    for (int k = 0; k < 3; k++) if (KnowsTrail[k]) BelievesTrapped[k] = true;
                    SetObjective("no_trap_injuries", false);
                    Record("trap_sprung", i, $"{Name(i)} stepped in a hidden snare! It will take a while to get free.");
                    break;
                }
            }
        }

        void UpdateFlood()
        {
            if (!GateOpen) return;
            float t = Mathf.InverseLerp(FloodsAt - StoryTiming.FloodSeconds, FloodsAt, Now);
            if (chamberWater != null)
            {
                var p = chamberWater.position;
                p.y = _waterBase + Mathf.Lerp(0f, 4.2f, t * t);
                chamberWater.position = p;
            }
            if (!Flooded && Now >= _floodWarnAt)
            {
                _floodWarnAt = float.PositiveInfinity;
                Record("flood_warning", -1, "Water in the Flooded Chamber is waist-deep and rising fast.");
            }
            if (Flooded || Now < FloodsAt) return;
            Flooded = true;
            if (floodWall != null) floodWall.SetActive(true);
            Record("chamber_flooded", -1, "The chamber is flooded. The gate tunnel is under water.");
            for (int i = 0; i < 3; i++)
            {
                if (PlaceOf(i) != IslandLayout.Chamber) continue;
                _trapped[i] = true;
                party.members[i].Frozen = true;
                SetObjective("nobody_left_behind", false);
                Record("trapped", i, $"{Name(i)} is trapped in the flooded chamber!");
            }
            var crystal = Item(StoryIds.Crystal);
            if (crystal != null && crystal.Holder == null && !CrystalInstalled && PlaceAt(crystal.transform.position) == IslandLayout.Chamber)
                Finish(Ending.LastStorm, "The Sun Crystal was lost when the chamber flooded; nothing can stop the storm now.");
        }

        void StormWarnings()
        {
            if (!DeadlineAt.HasValue) return;
            foreach (var (remaining, text) in StoryTiming.StormWarnings)
            {
                if (Remaining > remaining || _warningsFired.Contains(remaining)) continue;
                _warningsFired.Add(remaining);
                Record("storm_warning", -1, text);
            }
        }

        void CheckBeats()
        {
            if (BridgeOpen || TrailDiscovered || PlaceOf(StoryIds.Aria) == IslandLayout.Temple) Beat("way_across");
            var crystal = Item(StoryIds.Crystal);
            if (crystal != null && (crystal.Holder != null || CrystalInstalled)) Beat("crystal_retrieved");
            if (CrystalInstalled || (crystal != null && crystal.Holder != null && PlaceAt(crystal.Holder.transform.position) == IslandLayout.Lighthouse))
                Beat("return_journey");
            if (BeaconLit) Beat("beacon_lit");
        }

        void Beat(string id)
        {
            if (Beats.ContainsKey(id)) return;
            Beats[id] = Now;
            var title = StoryBeats.All.First(b => b.id == id).title;
            Record("story_beat", -1, title, quiet: id == "landing");
        }

        void SetObjective(string id, bool done)
        {
            var o = Objectives.First(x => x.Id == id);
            if (o.Done.HasValue) return;
            o.Done = done;
        }

        // ---------------------------------------------------------------- endings (agents/director.py _terminal)

        void CheckEnding()
        {
            if (Ended) return;
            if (BeaconLit && (!DeadlineAt.HasValue || Now <= DeadlineAt.Value))
            {
                // Optional objectives still pending are resolved now.
                SetObjective("no_trap_injuries", true);
                SetObjective("nobody_left_behind", true);
                SetObjective("bridge_restored", BridgeOpen);
                var failed = Objectives.Where(o => o.Optional && o.Done == false).Select(o => o.Title).ToList();
                if (failed.Count > 0 || !BridgeOpen)
                    Finish(Ending.CostlyVictory, "The beacon is lit, but at a cost: " + string.Join("; ", failed) + ".");
                else if (!DefaultSignature())
                    Finish(Ending.UnexpectedRoute, "The beacon is lit, but the team reached it by a path the plan never foresaw.");
                else
                    Finish(Ending.LightReturns, "The Sun Crystal was delivered and the beacon lit before the storm.");
                return;
            }
            if (DeadlineAt.HasValue && Now >= DeadlineAt.Value)
                Finish(Ending.LastStorm, "Time ran out before the beacon was lit: " + NextRequirement() + ".");
            else if (!DeadlineAt.HasValue && Now >= StoryTiming.WatchSafetyLimit)
                Finish(Ending.LastStorm, "The story did not conclude within the safety limit.");
        }

        /// <summary>The plan the story expects: Aria opens the gate and takes the crystal; Aria climbs, Kabir crosses the
        /// bridge, Meera takes the trail. Anything else is "an unexpected route".</summary>
        public bool DefaultSignature() =>
            GateOpenedBy == StoryIds.Aria && CrystalTakenBy == StoryIds.Aria &&
            TempleRoute[StoryIds.Aria] == StoryIds.RavineClimb &&
            TempleRoute[StoryIds.Kabir] == StoryIds.MainBridge &&
            TempleRoute[StoryIds.Meera] == StoryIds.ForestTrail;

        string NextRequirement()
        {
            if (!MechanismRepaired || !SymbolsDecoded) return "the temple gate was never opened";
            if (!GateOpen) return "nobody pulled the lever";
            var c = Item(StoryIds.Crystal);
            if (c != null && c.Holder == null && !CrystalInstalled) return "the Sun Crystal never left its pedestal";
            if (!CrystalInstalled) return "the crystal never reached the lighthouse";
            if (!LighthouseOperational) return "the lamp was never repaired";
            return "the beacon was never lit";
        }

        void Finish(Ending e, string explanation)
        {
            if (Ended) return;
            if (e == Ending.LastStorm)
            {
                SetObjective("restore_light", false);
                foreach (var o in Objectives) if (o.Optional && !o.Done.HasValue) o.Done = o.Id == "bridge_restored" ? BridgeOpen : true;
            }
            else SetObjective("restore_light", true);
            Ending = e;
            EndingTitle = e switch
            {
                Ending.LightReturns => "The Light Returns",
                Ending.CostlyVictory => "A Costly Victory",
                Ending.UnexpectedRoute => "An Unexpected Route",
                _ => "The Last Storm",
            };
            EndingExplanation = explanation;
            if (storm != null && e == Ending.LastStorm) storm.Progress = 1f;
            Record("run_ended", -1, $"{EndingTitle}. {explanation}");
            EndingReached?.Invoke();
        }

        // ---------------------------------------------------------------- twists (agents/storyteller.py)

        /// <summary>Watch Mode: the LLM Director may add one twist (Settings → Director twists).</summary>
        public static bool DirectorTwists;

        public bool CanTwist(out string why)
        {
            why = null;
            if (Mode != GameMode.Game && !(DirectorTwists && TwistsUsed < 1)) why = "Twists are for Game Mode.";
            else if (Ended) why = "The story is over.";
            else if (TwistsUsed >= StoryTiming.MaxTwists) why = "No twists left.";
            else if (Now - _lastTwist < StoryTiming.TwistCooldown) why = $"Wait {StoryTiming.TwistCooldown - (Now - _lastTwist):0} s.";
            return why == null;
        }

        public void RegisterTwist(string text)
        {
            TwistsUsed++;
            _lastTwist = Now;
            Record("story_twist", -1, text);
        }

        public bool StormCloser()
        {
            if (!DeadlineAt.HasValue || Remaining <= 180) return false;
            DeadlineAt -= StoryTiming.StormStep;
            return true;
        }

        public void AddObstruction(Obstruction o) => Obstructions.Add(o);

        // ---------------------------------------------------------------- events

        public void Record(string kind, int actor, string text, bool quiet = false)
        {
            var e = new StoryEvent { Time = Now, Kind = kind, Actor = actor, Text = text };
            Events.Add(e);
            EventRecorded?.Invoke(e);
            if (quiet || party == null) return;
            if (actor >= 0) party.SayRaw("", party.members[actor].Current.Color, text);
            else party.SayRaw("Storm Radio", new Color(0.85f, 0.85f, 0.9f), text);
        }

        public static string Name(int who) => CharacterBody.Profiles[who].Name;

        public static string RouteName(string id) => id switch
        {
            StoryIds.CoastRoad => "Coast Road",
            StoryIds.ForestPath => "Forest Path",
            StoryIds.CliffStairs => "Cliff Stairs",
            StoryIds.MainBridge => "Main Bridge",
            StoryIds.ForestTrail => "Hidden Forest Trail",
            StoryIds.RavineClimb => "Ravine Climb",
            _ => id,
        };

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a; ab.y = 0;
            var ap = p - a; ap.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return (ap - ab * t).magnitude;
        }
    }
}
