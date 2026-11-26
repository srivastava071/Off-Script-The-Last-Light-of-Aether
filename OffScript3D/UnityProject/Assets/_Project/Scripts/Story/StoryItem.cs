using OffScript.Characters;
using OffScript.World;
using UnityEngine;

namespace OffScript.Story
{
    /// <summary>
    /// A story object that can lie on the ground or be carried: timber planks (heavy), the brass gear, Kabir's toolkit,
    /// the Sun Crystal. Carried items ride on the carrier (heavy ones on the shoulder).
    /// </summary>
    public class StoryItem : MonoBehaviour
    {
        public string id;
        public string displayName;
        public bool heavy;
        public bool portable = true;
        public Vector3 carryOffset = new Vector3(0.25f, 1.15f, 0.35f);
        public Vector3 carryEuler;

        public CharacterBody Holder { get; private set; }
        public bool Consumed { get; private set; }

        Collider[] _colliders;

        void Awake() => _colliders = GetComponentsInChildren<Collider>();

        public string PlaceId
        {
            get
            {
                var p = Holder != null ? Holder.transform.position : transform.position;
                return StoryDirector.PlaceAt(p);
            }
        }

        public void AttachTo(CharacterBody body)
        {
            Holder = body;
            foreach (var c in _colliders) if (c) c.enabled = false;
            transform.SetParent(body.transform, false);
            transform.localPosition = carryOffset;
            transform.localRotation = Quaternion.Euler(carryEuler);
        }

        public void DropAt(Vector3 position)
        {
            Holder = null;
            transform.SetParent(null, true);
            position.y = CharacterBody.SurfaceHeight(position, position.y + 2f) + 0.05f;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, transform.eulerAngles.y, 0));
            foreach (var c in _colliders) if (c) c.enabled = true;
        }

        /// <summary>Used up (timber into the bridge, gear into the mechanism) or fitted somewhere (crystal in the lamp).</summary>
        public void PlaceInto(Transform fixture, bool visible)
        {
            Holder = null;
            portable = false;
            Consumed = !visible;
            transform.SetParent(fixture, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            foreach (var c in _colliders) if (c) c.enabled = false;
            if (!visible) gameObject.SetActive(false);
        }
    }
}
