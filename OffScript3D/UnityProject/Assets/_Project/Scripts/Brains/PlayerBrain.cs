using OffScript.Characters;
using OffScript.Story;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OffScript.Brains
{
    /// <summary>
    /// The player's brain: keyboard and mouse → commands for whichever character the player controls.
    /// WASD move · mouse look (click to capture; menus release it) · Shift sprint · Ctrl walk · Space jump/climb ·
    /// E climb · R respawn. Scripted input (tests) is added on top.
    /// </summary>
    [DefaultExecutionOrder(-10)]   // decide before the body moves
    public class PlayerBrain : MonoBehaviour
    {
        public CharacterBody body;
        public float lookSensitivity = 0.12f;
        public float minPitch = -35f;
        public float maxPitch = 70f;

        public bool InputEnabled { get; set; } = true;
        /// <summary>False in Watch Mode: the camera follows a character the player doesn't control.</summary>
        public bool Commanding { get; set; } = true;
        public string LastRefusal { get; private set; }
        public float LastRefusalTime { get; private set; } = -99;
        public float Yaw => _yaw;

        public Vector2 ScriptedMove { get; set; }
        public bool ScriptedSprint { get; set; }
        public bool ScriptedJumpOnce { get; set; }
        public bool ScriptedInteractOnce { get; set; }

        float _yaw, _pitch = 10f;

        public void SetBody(CharacterBody b, bool keepView)
        {
            body = b;
            if (!keepView && b != null) _yaw = b.transform.eulerAngles.y;
        }

        public void SetYaw(float yaw) => _yaw = yaw;

        void Update()
        {
            if (body == null) return;
            Vector2 move = ScriptedMove;
            bool sprint = ScriptedSprint, walk = false, jump = ScriptedJumpOnce, interact = ScriptedInteractOnce;
            ScriptedJumpOnce = ScriptedInteractOnce = false;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (InputEnabled && kb != null)
            {
                if (kb.wKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed) move.y -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
                sprint |= kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                walk = kb.leftCtrlKey.isPressed;
                jump |= kb.spaceKey.wasPressedThisFrame;
                interact |= kb.eKey.wasPressedThisFrame;
                if (kb.rKey.wasPressedThisFrame) body.RespawnAtNearestPlace();
            }
            if (InputEnabled && mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !OffScript.UI.GameMenus.PointerWanted) Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 d = mouse.delta.ReadValue() * lookSensitivity * OffScript.Core.GameSettings.Sensitivity;
                    if (OffScript.Core.GameSettings.InvertY) d.y = -d.y;
                    _yaw += d.x;
                    _pitch = Mathf.Clamp(_pitch - d.y, minPitch, maxPitch);
                }
            }
            move = Vector2.ClampMagnitude(move, 1f);
            LogInput(kb);
            if (!Commanding) { AutoFollowView(); return; }

            // Story actions come first: E acts on what's here (climbing only if there's nothing to do), X drops/gives, G signals.
            var acts = body.GetComponent<CharacterActions>();
            if (acts != null && InputEnabled && kb != null && StoryDirector.Instance != null)
            {
                if (interact)
                {
                    var options = StoryInteraction.Here(acts);
                    if (options.Count > 0)
                    {
                        interact = false;
                        if (!StoryInteraction.Run(acts, options[0], out var why)) Refuse(why);
                    }
                }
                if (kb.xKey.wasPressedThisFrame)
                {
                    var o = StoryInteraction.DropOrGive(acts);
                    if (o.HasValue && !StoryInteraction.Run(acts, o.Value, out var why)) Refuse(why);
                }
                if (kb.gKey.wasPressedThisFrame && !acts.TryStart(StoryAction.Signal, null, null, null, out var whyG)) Refuse(whyG);
            }
            var world = Quaternion.Euler(0, _yaw, 0) * new Vector3(move.x, 0, move.y);
            body.Command = new MoveCommand
            {
                Direction = world,
                Stick = move,
                Gait = sprint ? Gait.Sprint : walk ? Gait.Walk : Gait.Jog,
                Jump = jump,
                Interact = interact,
            };
        }

        // -inputDebug: once a second, log what the keyboard and the body are doing (checking Shift-to-run in a build)
        static readonly bool InputDebug = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inputDebug") >= 0;
        float _nextInputLog;
        void LogInput(Keyboard kb)
        {
            if (!InputDebug || Time.unscaledTime < _nextInputLog || body == null) return;
            _nextInputLog = Time.unscaledTime + 1f;
            Debug.Log($"[Input] W={kb?.wKey.isPressed} LShift={kb?.leftShiftKey.isPressed} RShift={kb?.rightShiftKey.isPressed} enabled={InputEnabled} " +
                      $"speed={body.HorizontalSpeed:0.0} sprinting={body.IsSprinting} stamina={body.Stamina01:0.00} player={body.PlayerControlled} encumbered={body.Encumbered} " +
                      $"| body={body.Current.Name} pos={body.transform.position.x:0},{body.transform.position.z:0} active={Party.Instance?.ActiveIndex} commanding={Commanding} " +
                      $"ai={body.GetComponent<AiBrain>()?.Active} order={body.GetComponent<AiBrain>()?.Order} planner={body.GetComponent<ScriptedBrain>()?.Strategy} " +
                      $"susp={body.GetComponent<ScriptedBrain>()?.Suspended} started={StoryDirector.Instance?.Started} mode={StoryDirector.Instance?.Mode}");
        }

        void Refuse(string why) { LastRefusal = why; LastRefusalTime = Time.unscaledTime; }

        /// <summary>Watch Mode: the camera swings slowly round behind whoever it follows.</summary>
        void AutoFollowView()
        {
            float target = body.transform.eulerAngles.y;
            _yaw = Mathf.LerpAngle(_yaw, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 0.8f));
            _pitch = Mathf.Lerp(_pitch, 14f, Time.unscaledDeltaTime);
        }

        void LateUpdate()
        {
            if (body != null && body.cameraRoot != null) body.cameraRoot.rotation = Quaternion.Euler(_pitch, _yaw, 0);
        }
    }
}
