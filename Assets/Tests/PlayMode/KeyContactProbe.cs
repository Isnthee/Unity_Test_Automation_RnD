using System;
using UnityEngine;

namespace EllenQA
{
    // Observe the exact inventory trigger, independently of HasItem and policy goals.
    public sealed class KeyContactProbe : MonoBehaviour
    {
        public Collider2D Target;
        public Action Contact;
        void OnTriggerEnter2D(Collider2D other)
        {
            if (other != Target) return;
            Debug.Log($"ELLEN_QA CONTACT key=Key1 trigger={other.bounds.center} player={transform.position} frame={Time.frameCount}");
            Contact?.Invoke();
        }
    }
}
