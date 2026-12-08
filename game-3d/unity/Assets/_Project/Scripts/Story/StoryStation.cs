using UnityEngine;

namespace OffScript.Story
{
    /// <summary>A place where story actions happen: the bridge end, the temple door, the lighthouse door, the forest edge.</summary>
    public class StoryStation : MonoBehaviour
    {
        public string placeId;
        public string label;
        public StoryAction[] actions;
        public float radius = 4f;
        [Tooltip("For clear-route stations: the obstruction this clears.")]
        public Obstruction obstruction;

        public bool InReach(Vector3 p)
        {
            var d = p - transform.position;
            d.y = 0;
            return d.magnitude <= radius && Mathf.Abs(p.y - transform.position.y) < 6f;
        }
    }
}
