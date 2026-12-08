using UnityEngine;

namespace OffScript.World
{
    /// <summary>Greybox place-name label that always faces the camera.</summary>
    public class BillboardLabel : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
        }
    }
}
