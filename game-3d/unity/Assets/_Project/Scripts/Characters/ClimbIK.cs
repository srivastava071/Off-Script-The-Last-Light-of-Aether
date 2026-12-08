using UnityEngine;

namespace OffScript.Characters
{
    /// <summary>
    /// Procedural climbing for the humanoid model: while the controller is on a ClimbFace, hands and feet reach for
    /// holds on the rock in an alternating rhythm driven by how far the climber has moved. The free animation
    /// libraries have no wall-climb loop, so the limbs are placed with IK on top of a hanging base pose.
    /// Needs "IK Pass" on the animator layer (the character builder sets it).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class ClimbIK : MonoBehaviour
    {
        public CharacterBody controller;
        public float handHeight = 1.75f;     // above the feet
        public float handSpread = 0.28f;
        public float footSpread = 0.18f;
        public float reach = 0.28f;          // how far a limb moves up and down per cycle
        public float strideLength = 0.55f;   // climb distance for one full hand-over-hand cycle
        public float blendSpeed = 6f;

        Animator _anim;
        float _weight, _phase;
        Vector3 _lastPos;

        void Awake() => _anim = GetComponent<Animator>();

        void Update()
        {
            bool climbing = controller != null && controller.CurrentState == CharacterBody.State.Climbing;
            _weight = Mathf.MoveTowards(_weight, climbing ? 1 : 0, blendSpeed * Time.deltaTime);
            if (climbing)
            {
                float moved = (transform.position - _lastPos).magnitude;
                _phase += moved / strideLength * Mathf.PI * 2;
            }
            _lastPos = transform.position;
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (_weight <= 0.001f || controller == null || controller.CurrentFace == null) return;
            var face = controller.CurrentFace;
            var root = transform.position;
            var right = transform.right;   // the climber's right (she faces the rock, so it is the face's left)
            // A hold: a point on the rock plane, beside/above the climber's feet.
            Vector3 Hold(float side, float up)
            {
                var p = root + right * side + Vector3.up * up;
                // project onto the face plane
                float d = face.DistanceFromPlane(p);
                return p - face.Normal * d + face.Normal * 0.06f;
            }

            float s = Mathf.Sin(_phase);
            Set(AvatarIKGoal.LeftHand, Hold(-handSpread, handHeight + reach * s));
            Set(AvatarIKGoal.RightHand, Hold(handSpread, handHeight - reach * s));
            Set(AvatarIKGoal.LeftFoot, Hold(-footSpread, 0.25f - reach * s));
            Set(AvatarIKGoal.RightFoot, Hold(footSpread, 0.25f + reach * s));
            var look = Quaternion.LookRotation(-face.Normal);
            _anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, _weight * 0.6f);
            _anim.SetIKRotationWeight(AvatarIKGoal.RightHand, _weight * 0.6f);
            _anim.SetIKRotation(AvatarIKGoal.LeftHand, look * Quaternion.Euler(-90, 0, 0));
            _anim.SetIKRotation(AvatarIKGoal.RightHand, look * Quaternion.Euler(-90, 0, 0));
            _anim.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, _weight);
            _anim.SetIKHintPositionWeight(AvatarIKHint.RightKnee, _weight);
            _anim.SetIKHintPosition(AvatarIKHint.LeftKnee, Hold(-0.35f, 0.7f) + face.Normal * 0.4f);
            _anim.SetIKHintPosition(AvatarIKHint.RightKnee, Hold(0.35f, 0.7f) + face.Normal * 0.4f);
            _anim.SetLookAtWeight(_weight * 0.5f);
            _anim.SetLookAtPosition(Hold(0, handHeight + 1f));
        }

        void Set(AvatarIKGoal goal, Vector3 pos)
        {
            _anim.SetIKPositionWeight(goal, _weight);
            _anim.SetIKPosition(goal, pos);
        }
    }
}
