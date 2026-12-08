using System.Collections.Generic;
using UnityEngine;

namespace OffScript.World
{
    /// <summary>
    /// A marked rock face Aria can climb (DESIGN §5: only characters with the climb ability).
    /// The face is a vertical rectangle: centred on this transform horizontally, <see cref="width"/> wide,
    /// from <see cref="bottomY"/> to <see cref="topY"/> in world height. transform.forward points OUT of the
    /// rock, into open air. The top exit is the ground behind the wall's top edge.
    /// </summary>
    public class ClimbFace : MonoBehaviour
    {
        public static readonly List<ClimbFace> All = new List<ClimbFace>();

        public float width = 4f;
        public float bottomY;
        public float topY;
        [Tooltip("How far behind the top edge (into the rock) the climber steps out onto the ground.")]
        public float topExitDepth = 1.6f;

        public Vector3 Normal => transform.forward;
        public Vector3 Right => transform.right;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Point on the face plane at a given sideways offset and height.</summary>
        public Vector3 PointOnFace(float side, float y)
        {
            var p = transform.position + Right * Mathf.Clamp(side, -width / 2, width / 2);
            p.y = y;
            return p;
        }

        public float SideOffset(Vector3 world) => Vector3.Dot(world - transform.position, Right);
        public float DistanceFromPlane(Vector3 world) => Vector3.Dot(world - transform.position, Normal);

        public Vector3 TopExit(float side)
        {
            var p = PointOnFace(side, topY) - Normal * topExitDepth;
            return p;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
            var c = transform.position;
            c.y = (bottomY + topY) / 2;
            Gizmos.matrix = Matrix4x4.TRS(c, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, topY - bottomY, 0.1f));
            Gizmos.DrawLine(Vector3.zero, Vector3.forward * 1.5f);
        }
    }
}
