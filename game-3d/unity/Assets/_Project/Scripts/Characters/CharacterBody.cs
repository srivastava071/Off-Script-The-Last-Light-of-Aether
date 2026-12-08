using OffScript.World;
using Unity.Cinemachine;
using UnityEngine;

namespace OffScript.Characters
{
    public enum Gait { Walk, Jog, Sprint }

    /// <summary>What a brain asks a body to do this frame (DESIGN §9.1: the brain decides, the body does).</summary>
    public struct MoveCommand
    {
        public Vector3 Direction;   // world space, y ignored, length 0..1
        public Vector2 Stick;       // raw input, used while climbing (up/down, sideways)
        public Gait Gait;
        public bool Jump;           // one-shot
        public bool Interact;       // one-shot (E): start a climb
    }

    /// <summary>
    /// One of the three explorers: moves, climbs (Aria), sprints on stamina and animates. It never decides
    /// anything: a PlayerBrain or an AiBrain sets <see cref="Command"/> every frame.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class CharacterBody : MonoBehaviour
    {
        public struct Profile
        {
            public string Name, Title;
            public float SpeedMultiplier;
            public bool CanClimb;
            public Color Color;
        }

        public static readonly Profile[] Profiles =
        {
            new Profile { Name = "Aria", Title = "The Explorer", SpeedMultiplier = 1.25f, CanClimb = true, Color = new Color(0.95f, 0.65f, 0.25f) },
            new Profile { Name = "Kabir", Title = "The Engineer", SpeedMultiplier = 0.8f, CanClimb = false, Color = new Color(0.31f, 0.64f, 0.82f) },
            new Profile { Name = "Meera", Title = "The Scout", SpeedMultiplier = 1.0f, CanClimb = false, Color = new Color(0.48f, 0.78f, 0.49f) },
        };

        public enum State { Ground, Climbing, ClimbingOver }

        [Header("Identity")]
        public int profileIndex;

        [Header("References")]
        public Transform cameraRoot;
        public Animator animator;
        public Renderer bodyRenderer;                 // greybox capsule (only when no model)

        [Header("Movement (m/s before the character multiplier)")]
        public float walkSpeed = 2f;
        public float jogSpeed = 5f;
        public float sprintSpeed = 8f;
        public float acceleration = 14f;
        public float jumpHeight = 1.2f;
        public float gravity = -20f;
        public float turnSmoothTime = 0.08f;
        public float deepWaterDepth = 1.2f;

        [Header("Player sprint (Shift) — the AI keeps the values above, so the story's timings don't change")]
        public float playerSprintSpeed = 11f;
        public float playerSprintDrainPerSecond = 7f;     // ~14 s of full sprint
        public float playerEncumberedSprint = 6.5f;       // carrying the timber: a hurried jog, not a sprint

        [Header("Stamina (sprint)")]
        public float maxStamina = 100f;
        public float sprintDrainPerSecond = 18f;
        public float regenPerSecond = 22f;
        public float regenDelay = 0.8f;
        public float sprintResumeAt = 30f;

        [Header("Climbing (Aria)")]
        public float climbUpSpeed = 1.8f;
        public float climbSideSpeed = 1.3f;
        public float wallOffset = 0.45f;
        public float climbOverSeconds = 0.9f;

        [Header("Camera feel (only for the player's character)")]
        public float sprintCameraExtra = 1.1f;
        public float climbCameraExtra = 2.2f;

        public Profile Current => Profiles[Mathf.Clamp(profileIndex, 0, Profiles.Length - 1)];
        public State CurrentState { get; private set; }
        public float HorizontalSpeed { get; private set; }
        public float Stamina { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsGrounded { get; private set; }
        public ClimbFace CurrentFace => _face;

        /// <summary>Set every frame by this character's brain. One-shot flags are cleared after use.</summary>
        public MoveCommand Command;

        /// <summary>The player's camera rig, while the player controls this character (null otherwise).</summary>
        public CinemachineThirdPersonFollow CameraFollow
        {
            get => _camFollow;
            set
            {
                _camFollow = value;
                if (value != null) { _baseCamDistance = value.CameraDistance; _baseShoulderX = value.ShoulderOffset.x; }
            }
        }

        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int MotionSpeedHash = Animator.StringToHash("MotionSpeed");
        static readonly int GroundedHash = Animator.StringToHash("Grounded");
        static readonly int VerticalSpeedHash = Animator.StringToHash("VerticalSpeed");
        static readonly int JumpHash = Animator.StringToHash("Jump");
        static readonly int ClimbingHash = Animator.StringToHash("Climbing");
        static readonly int ClimbSpeedHash = Animator.StringToHash("ClimbSpeed");
        static readonly int ClimbOverHash = Animator.StringToHash("ClimbOver");

        CharacterController _cc;
        CinemachineThirdPersonFollow _camFollow;
        float _verticalVelocity, _turnVelocity, _speed, _sinceSprint, _baseCamDistance = 4.2f, _baseShoulderX = 0.7f;
        bool _exhausted;
        ClimbFace _face;
        float _climbSide, _climbY, _overT, _climbVertical;
        Vector3 _overFrom, _overTo;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            Stamina = maxStamina;
        }

        /// <summary>Busy with an action, caught in a snare, or trapped by the flood: commands are ignored.</summary>
        public bool Frozen { get; set; }
        /// <summary>Carrying something heavy (timber): no sprinting, a little slower.</summary>
        public bool Encumbered { get; set; }
        /// <summary>The player is controlling this body (Shift gives the player's faster, longer sprint).</summary>
        public bool PlayerControlled { get; set; }

        void Update()
        {
            var cmd = Command;
            Command.Jump = Command.Interact = false;
            if (Frozen) cmd = new MoveCommand { Gait = Gait.Walk };
            if (Encumbered && cmd.Gait == Gait.Sprint && !PlayerControlled) cmd.Gait = Gait.Jog;
            switch (CurrentState)
            {
                case State.Ground: UpdateGround(cmd); break;
                case State.Climbing: UpdateClimbing(cmd); break;
                case State.ClimbingOver: UpdateClimbOver(); break;
            }
            UpdateStamina(cmd);
            UpdateAnimator();
            UpdateCameraFeel();
            if (transform.position.y < -3f) RespawnAtNearestPlace();
        }

        // ------------------------------------------------------------------ ground

        void UpdateGround(MoveCommand cmd)
        {
            if (Current.CanClimb && (cmd.Jump || cmd.Interact) && TryMountClimb()) return;

            var dir = new Vector3(cmd.Direction.x, 0, cmd.Direction.z);
            float amount = Mathf.Clamp01(dir.magnitude);
            if (amount > 0.01f) dir /= dir.magnitude;

            bool wantSprint = cmd.Gait == Gait.Sprint && amount > 0.01f && !_exhausted && Stamina > 0;
            IsSprinting = wantSprint && IsGrounded;
            float target = amount < 0.01f ? 0 :
                (IsSprinting ? SprintSpeedNow : cmd.Gait == Gait.Walk ? walkSpeed : jogSpeed) * amount;
            _speed = Mathf.MoveTowards(_speed, target, acceleration * Time.deltaTime);
            Vector3 horizontal = (amount > 0.01f ? dir : transform.forward) * _speed * Current.SpeedMultiplier * (Encumbered ? 0.85f : 1f);
            if (amount < 0.01f && _speed < 0.05f) horizontal = Vector3.zero;

            if (horizontal.sqrMagnitude > 0.01f && GroundHeight(transform.position + horizontal.normalized * 0.8f) < -deepWaterDepth)
            {
                horizontal = Vector3.zero;
                _speed = 0;
            }

            IsGrounded = _cc.isGrounded || Physics.SphereCast(transform.position + Vector3.up * 0.5f, _cc.radius * 0.9f,
                Vector3.down, out _, 0.25f, ~0, QueryTriggerInteraction.Ignore);
            if (IsGrounded && _verticalVelocity < 0)
            {
                _verticalVelocity = -2f;
                if (cmd.Jump)
                {
                    _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                    if (animator) animator.SetTrigger(JumpHash);
                }
            }
            _verticalVelocity += gravity * Time.deltaTime;

            _cc.Move((horizontal + Vector3.up * _verticalVelocity) * Time.deltaTime);
            HorizontalSpeed = new Vector2(_cc.velocity.x, _cc.velocity.z).magnitude;

            if (amount > 0.01f)
            {
                float yawTarget = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float y = Mathf.SmoothDampAngle(transform.eulerAngles.y, yawTarget, ref _turnVelocity, turnSmoothTime);
                transform.rotation = Quaternion.Euler(0, y, 0);
            }
        }

        // ------------------------------------------------------------------ climbing

        bool TryMountClimb()
        {
            var pos = transform.position;
            foreach (var f in ClimbFace.All)
            {
                float side = f.SideOffset(pos);
                if (Mathf.Abs(side) > f.width / 2 + 0.6f) continue;
                float d = f.DistanceFromPlane(pos);
                if (d > -0.2f && d < 1.8f && pos.y > f.bottomY - 1f && pos.y < f.bottomY + 2.5f)
                {
                    StartClimb(f, side, Mathf.Max(pos.y, f.bottomY));
                    return true;
                }
                var exit = f.TopExit(side);
                var flat = new Vector2(pos.x - exit.x, pos.z - exit.z);
                if (flat.magnitude < 2.2f && Mathf.Abs(pos.y - f.topY) < 2.5f)
                {
                    StartClimb(f, side, f.topY - 1.9f);
                    return true;
                }
            }
            return false;
        }

        void StartClimb(ClimbFace f, float side, float y)
        {
            _face = f;
            _climbSide = Mathf.Clamp(side, -f.width / 2, f.width / 2);
            _climbY = y;
            _cc.enabled = false;
            _verticalVelocity = 0;
            _speed = 0;
            CurrentState = State.Climbing;
            PlaceOnFace();
        }

        void PlaceOnFace()
        {
            transform.SetPositionAndRotation(
                _face.PointOnFace(_climbSide, _climbY) + _face.Normal * wallOffset,
                Quaternion.LookRotation(-_face.Normal));
        }

        void UpdateClimbing(MoveCommand cmd)
        {
            if (cmd.Jump) { LetGo(); return; }
            _climbVertical = cmd.Stick.y;
            _climbY += cmd.Stick.y * climbUpSpeed * Current.SpeedMultiplier * 0.8f * Time.deltaTime;
            _climbSide += cmd.Stick.x * climbSideSpeed * Time.deltaTime;
            _climbSide = Mathf.Clamp(_climbSide, -_face.width / 2, _face.width / 2);

            if (_climbY >= _face.topY - 1.6f && cmd.Stick.y > 0.1f)
            {
                _overFrom = transform.position;
                _overTo = _face.TopExit(_climbSide);
                _overTo.y = SurfaceHeight(_overTo, _face.topY + 3f) + 0.05f;
                _overT = 0;
                CurrentState = State.ClimbingOver;
                if (animator) animator.SetTrigger(ClimbOverHash);
                return;
            }
            if (_climbY <= _face.bottomY)
            {
                _climbY = _face.bottomY;
                if (cmd.Stick.y < -0.1f) { LetGo(); return; }
            }
            PlaceOnFace();
            HorizontalSpeed = 0;
        }

        void UpdateClimbOver()
        {
            _overT += Time.deltaTime / climbOverSeconds;
            float t = Mathf.Clamp01(_overT);
            var up = Vector3.Lerp(_overFrom, new Vector3(_overFrom.x, _overTo.y + 0.3f, _overFrom.z), Mathf.SmoothStep(0, 1, t * 1.6f));
            transform.position = Vector3.Lerp(up, _overTo, Mathf.SmoothStep(0, 1, (t - 0.45f) / 0.55f));
            if (t >= 1f) EndClimb(_overTo, -_face.Normal);
        }

        void LetGo()
        {
            if (_face == null) { CurrentState = State.Ground; return; }
            EndClimb(transform.position + _face.Normal * 0.4f, _face.Normal);
        }

        void EndClimb(Vector3 position, Vector3 facing)
        {
            facing.y = 0;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing : transform.forward));
            _cc.enabled = true;
            _face = null;
            _verticalVelocity = 0;
            CurrentState = State.Ground;
        }

        // ------------------------------------------------------------------ stamina, animator, camera

        float SprintSpeedNow => !PlayerControlled ? sprintSpeed : Encumbered ? playerEncumberedSprint : playerSprintSpeed;
        /// <summary>Stamina 0..1 (the HUD's sprint bar).</summary>
        public float Stamina01 => maxStamina > 0 ? Stamina / maxStamina : 1;
        public bool Exhausted => _exhausted;

        void UpdateStamina(MoveCommand cmd)
        {
            if (IsSprinting && CurrentState == State.Ground)
            {
                Stamina = Mathf.Max(0, Stamina - (PlayerControlled ? playerSprintDrainPerSecond : sprintDrainPerSecond) * Time.deltaTime);
                _sinceSprint = 0;
                if (Stamina <= 0) _exhausted = true;
            }
            else
            {
                _sinceSprint += Time.deltaTime;
                if (_sinceSprint > regenDelay) Stamina = Mathf.Min(maxStamina, Stamina + regenPerSecond * Time.deltaTime);
                if (_exhausted && Stamina >= sprintResumeAt) _exhausted = false;
            }
            if (cmd.Gait != Gait.Sprint) IsSprinting = false;
        }

        void UpdateAnimator()
        {
            if (animator == null) return;
            bool climbing = CurrentState != State.Ground;
            animator.SetFloat(SpeedHash, HorizontalSpeed / Current.SpeedMultiplier, 0.08f, Time.deltaTime);
            // faster than the sprint clip's own pace (the player's sprint): play it faster so the feet keep up
            float sp = HorizontalSpeed / Current.SpeedMultiplier;
            animator.SetFloat(MotionSpeedHash, Current.SpeedMultiplier * Mathf.Max(1f, sp / sprintSpeed));
            animator.SetBool(GroundedHash, climbing || IsGrounded);
            animator.SetFloat(VerticalSpeedHash, _verticalVelocity);
            animator.SetBool(ClimbingHash, climbing);
            animator.SetFloat(ClimbSpeedHash, CurrentState == State.Climbing ? _climbVertical : 0);
        }

        void UpdateCameraFeel()
        {
            if (_camFollow == null) return;
            float extra = CurrentState != State.Ground ? climbCameraExtra : IsSprinting ? sprintCameraExtra : 0;
            _camFollow.CameraDistance = Mathf.Lerp(_camFollow.CameraDistance, _baseCamDistance + extra, 3f * Time.deltaTime);
            var sh = _camFollow.ShoulderOffset;
            sh.x = Mathf.Lerp(sh.x, CurrentState != State.Ground ? 0.2f : _baseShoulderX, 3f * Time.deltaTime);
            _camFollow.ShoulderOffset = sh;
        }

        // ------------------------------------------------------------------ helpers

        public void Teleport(Vector3 position, float yawDegrees)
        {
            if (CurrentState != State.Ground) { _face = null; CurrentState = State.Ground; }
            _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yawDegrees, 0));
            _cc.enabled = true;
            _verticalVelocity = 0;
            _speed = 0;
        }

        public void RespawnAtNearestPlace()
        {
            var here = new Vector2(transform.position.x, transform.position.z);
            var best = IslandLayout.Places[0];
            foreach (var p in IslandLayout.Places)
                if (Vector2.Distance(here, p.XZ) < Vector2.Distance(here, best.XZ)) best = p;
            var pos = IslandLayout.ToWorld(best.XZ, 0);
            pos.y = GroundHeight(pos) + 1f;
            Teleport(pos, transform.eulerAngles.y);
        }

        /// <summary>Top of whatever solid surface is below <paramref name="fromY"/> at this spot (rock, deck, terrain).</summary>
        public static float SurfaceHeight(Vector3 world, float fromY)
        {
            var origin = new Vector3(world.x, fromY, world.z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return GroundHeight(world);
        }

        public static float GroundHeight(Vector3 world)
        {
            var t = Terrain.activeTerrain;
            return t == null ? 0 : t.SampleHeight(world) + t.transform.position.y;
        }
    }
}
