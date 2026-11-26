using UnityEngine;

namespace OffScript.Story
{
    /// <summary>Something blocking a route (a fallen tree, a rockslide): Aria or Kabir can clear it.</summary>
    public class Obstruction : MonoBehaviour
    {
        public string routeId;
        public string description;
    }
}
