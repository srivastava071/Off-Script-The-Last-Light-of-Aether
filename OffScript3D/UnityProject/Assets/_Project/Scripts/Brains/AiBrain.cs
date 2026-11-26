using OffScript.Characters;
using OffScript.World;
using UnityEngine;
using UnityEngine.AI;

namespace OffScript.Brains
{
    public enum OrderKind { Wait, Follow, GoTo }

    /// <summary>
    /// A teammate's brain while the player isn't controlling them. Phase 5 knows three orders: wait, follow the
    /// player, go to a place. It walks the baked NavMesh (which already knows the broken bridge, the hidden trail and
    /// the locked gate), steering the same CharacterBody the player uses, and reports over the radio.
    /// Phase 6 adds the story planner; the LLM phases replace the decisions, not the walking.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class AiBrain : MonoBehaviour
    {
        public CharacterBody body;
        public float arriveDistance = 2.5f;
        public float followNear = 4f;
        public float followFar = 8f;

        public bool Active { get; set; }
        /// <summary>Driven by the story planner: no radio chatter about routine moves.</summary>
        public bool Quiet { get; set; }
        public bool Arrived { get; private set; }
        public bool Unreachable { get; private set; }
        /// <summary>Whether the last GoTo found a complete walkable path.</summary>
        public bool LastPlanComplete { get; private set; }
        public string Debug => $"order={Order} corners={_corners.Length} at={_corner} arrived={Arrived} unreachable={Unreachable} complete={LastPlanComplete} status={Status}";
        public OrderKind Order { get; private set; } = OrderKind.Wait;
        public string Status { get; private set; } = "waiting";
        public string TargetName { get; private set; }
        /// <summary>Where a GoTo order is heading (null when waiting, following or arrived).</summary>
        public Vector3? Destination => Order == OrderKind.GoTo && !Arrived ? _target : (Vector3?)null;

        /// <summary>Radio callback: (speaker, text).</summary>
        public System.Action<CharacterBody, string> Say;

        Vector3 _target, _goalOnMesh;
        bool _hasGoalOnMesh;
        CharacterBody _follow;
        Vector3 _followOffset;
        NavMeshPath _path;   // created in Awake: Unity can't build one during serialization (field initializer)
        Vector3[] _corners = new Vector3[0];
        int _corner;
        float _repathIn, _stuckTimer;
        Vector3 _lastPos;
        int _repathsWhileStuck;

        void Awake() => _path = new NavMeshPath();

        public void Wait(string why = null)
        {
            Order = OrderKind.Wait;
            Status = "waiting";
            _corners = new Vector3[0];
            if (why != null && !Quiet) Say?.Invoke(body, why);
        }

        void Tell(string text) { if (!Quiet) Say?.Invoke(body, text); }

        public void FollowPlayer(CharacterBody leader, Vector3 offset)
        {
            Order = OrderKind.Follow;
            _follow = leader;
            _followOffset = offset;
            Status = "following " + leader.Current.Name;
            Arrived = Unreachable = false;
            _repathIn = 0;
        }

        public void GoTo(Vector3 destination, string name)
        {
            // Same destination again (a planner re-check): keep going, and keep counting how long we've been stuck.
            if (Order == OrderKind.GoTo && !Arrived && (destination - _target).sqrMagnitude < 1f && _corners.Length > 0) return;
            Order = OrderKind.GoTo;
            _target = destination;
            _hasGoalOnMesh = false;
            TargetName = name;
            _repathIn = 0;
            _repathsWhileStuck = 0;
            Arrived = Unreachable = false;
            LastPlanComplete = false;
            if (!Plan(destination, out bool complete)) { Unreachable = true; Wait($"I can't find any way to the {name}."); return; }
            LastPlanComplete = complete;
            if (!complete)
            {
                Tell($"There's no way through to the {name} yet. I'll get as close as I can.");
                Status = $"heading toward {name} (blocked)";
            }
            else
            {
                float metres = PathLength();
                Status = $"going to {name}";
                Tell($"On my way to the {name}. About {metres:0} m.");
            }
        }

        void Update()
        {
            if (!Active || body == null) return;
            switch (Order)
            {
                case OrderKind.Wait: Stand(); return;
                case OrderKind.Follow: UpdateFollow(); return;
                case OrderKind.GoTo: UpdateGoTo(); return;
            }
        }

        void UpdateFollow()
        {
            if (_follow == null) { Wait(); return; }
            var goal = _follow.transform.position + _follow.transform.rotation * _followOffset;
            float dist = Flat(goal - body.transform.position);
            if (dist < followNear && _corners.Length == 0) { Stand(); return; }
            if (dist < followNear * 0.7f) { _corners = new Vector3[0]; Stand(); return; }
            _repathIn -= Time.deltaTime;
            if (_repathIn <= 0 || _corners.Length == 0)
            {
                _repathIn = 0.8f;
                Plan(goal, out _);
            }
            Steer(dist > 30 ? Gait.Sprint : dist > followFar ? Gait.Jog : Gait.Walk);
        }

        void UpdateGoTo()
        {
            // Arrived at the place, or at the nearest walkable point to it.
            float dist = Mathf.Min(Flat(_target - body.transform.position),
                _hasGoalOnMesh ? Flat(_goalOnMesh - body.transform.position) + 0.01f : float.MaxValue);
            if (dist < arriveDistance)
            {
                Order = OrderKind.Wait;
                Status = $"waiting at the {TargetName}";
                Arrived = true;
                Tell($"I'm at the {TargetName}.");
                Stand();
                return;
            }
            if (_corners.Length == 0 || _corner >= _corners.Length)
            {
                // Reached the end of a partial path: as close as we can get.
                if (_corners.Length > 0 && _path.status != NavMeshPathStatus.PathComplete)
                {
                    Unreachable = true;
                    Wait($"This is as close as I can get to the {TargetName}.");
                    return;
                }
                Plan(_target, out _);
            }
            CheckStuck();
            Steer(dist > 60 ? Gait.Sprint : Gait.Jog);
        }

        void Stand() => body.Command = new MoveCommand { Gait = Gait.Jog };

        void Steer(Gait gait)
        {
            if (_corners.Length == 0) { Stand(); return; }
            var pos = body.transform.position;
            while (_corner < _corners.Length && Flat(_corners[_corner] - pos) < 0.9f) _corner++;
            if (_corner >= _corners.Length) { Stand(); return; }
            var to = _corners[_corner] - pos;
            to.y = 0;
            // Don't sprint the stamina dry: drop to a jog when tired.
            if (gait == Gait.Sprint && body.Stamina < 25) gait = Gait.Jog;
            body.Command = new MoveCommand { Direction = to.normalized, Gait = gait };
        }

        void CheckStuck()
        {
            _stuckTimer += Time.deltaTime;
            if (_stuckTimer < 1.5f) return;
            float moved = Flat(body.transform.position - _lastPos);
            _lastPos = body.transform.position;
            _stuckTimer = 0;
            if (moved > 0.5f) { _repathsWhileStuck = 0; return; }
            _repathsWhileStuck++;
            if (_repathsWhileStuck >= 3 && _corner < _corners.Length)
            {
                // Hopelessly wedged (on a rock, between props): hop to the next waypoint.
                var next = _corners[_corner];
                body.Teleport(next + Vector3.up * 0.3f, body.transform.eulerAngles.y);
                _repathsWhileStuck = 0;
            }
            Plan(Order == OrderKind.GoTo ? _target : body.transform.position, out _);
        }

        bool Plan(Vector3 goal, out bool complete)
        {
            complete = false;
            _corners = new Vector3[0];
            _corner = 0;
            if (!NavMesh.SamplePosition(body.transform.position, out var from, 4f, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(goal, out var to, 10f, NavMesh.AllAreas)) return false;
            if (Order == OrderKind.GoTo) { _goalOnMesh = to.position; _hasGoalOnMesh = true; }
            if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path)) return false;
            if (_path.status == NavMeshPathStatus.PathInvalid) return false;
            complete = _path.status == NavMeshPathStatus.PathComplete;
            _corners = _path.corners;
            _corner = 1;
            return true;
        }

        float PathLength()
        {
            float len = 0;
            for (int i = 1; i < _corners.Length; i++) len += Vector3.Distance(_corners[i - 1], _corners[i]);
            return len;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>Where a walker should stand at a place (the lighthouse centre is inside the tower).</summary>
        public static Vector3 Approach(string placeId)
        {
            var p = IslandLayout.GetPlace(placeId);
            var xz = placeId == IslandLayout.Lighthouse ? p.XZ + new Vector2(9f, -7f) : p.XZ;
            var w = IslandLayout.ToWorld(xz, 0);
            w.y = placeId == IslandLayout.Chamber ? IslandLayout.ChamberFloor : CharacterBody.GroundHeight(w);
            return w;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            for (int i = 1; i < _corners.Length; i++) Gizmos.DrawLine(_corners[i - 1], _corners[i]);
        }
    }
}
