using UnityEngine;

namespace EllenQA
{
    // Runtime-only probe on the player. Both InventoryItem components use one trigger.
    public sealed class WeaponContactProbe : MonoBehaviour
    {
        public Collider2D Target { private get; set; }
        internal string LogPrefix { private get; set; } = "ELLEN_QA";
        public bool Touched { get; private set; }
        public float PlatformRise { get; private set; }
        Component controller, platform;
        System.Type platformType;
        System.Reflection.PropertyInfo grounded, colliders;
        float firstHeight;

        public void TrackGround(Component source, System.Type movingPlatform)
        {
            controller = source;
            platformType = movingPlatform;
            grounded = source.GetType().GetProperty("IsGrounded");
            colliders = source.GetType().GetProperty("GroundColliders");
        }

        // Record supporting platform movement as context, independently of the pickup assertion.
        void FixedUpdate()
        {
            if (!controller) return;
            if (!(bool)grounded.GetValue(controller)) { platform = null; return; }
            foreach (var hit in (Collider2D[])colliders.GetValue(controller))
            {
                if (!hit) continue;
                var moving = hit.GetComponentInParent(platformType);
                if (!moving) continue;
                if (platform != moving)
                {
                    platform = moving;
                    firstHeight = moving.transform.position.y;
                    Debug.Log($"{LogPrefix} PLATFORM name={platform.name} firstContact={platform.transform.position}");
                }
                PlatformRise = Mathf.Max(PlatformRise, moving.transform.position.y - firstHeight);
                return;
            }
            platform = null;
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            if (other != Target || Touched) return;
            Touched = true;
            Debug.Log($"{LogPrefix} CONTACT pickup={other.name} frame={Time.frameCount} fixedTime={Time.fixedTime} player={transform.position}");
        }
    }
}
