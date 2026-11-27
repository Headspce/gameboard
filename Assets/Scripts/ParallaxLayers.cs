using UnityEngine;

/// <summary>
/// Two-layer cloud parallax. Each background layer follows a fraction of the
/// camera's movement (classic parallax), sways with a very slow sinusoidal
/// drift, and additionally scrolls gently sideways on its own, wrapping
/// within a fixed range — so the sky feels alive and dimensional even when
/// the camera is still. The cloud textures are single non-repeating images
/// (Wrap = Clamp), so the scroll moves the whole plane rather than the
/// texture: the planes are much wider than the camera's view, the wrap
/// range keeps their edges out of frame, and at these speeds a wrap comes
/// around only every few minutes.
/// </summary>
public class ParallaxLayers : MonoBehaviour
{
    [System.Serializable]
    public class Layer
    {
        public Transform target;

        [Range(0f, 1f)]
        [Tooltip("Fraction of the camera movement applied to this layer.")]
        public float depthFactor = 0.2f;

        [Tooltip("Speed of the slow automatic drift (radians/sec).")]
        public float driftSpeed = 0.05f;

        [Tooltip("Amplitude of the slow automatic drift (world units).")]
        public float driftAmount = 1.0f;

        [Tooltip("Continuous sideways scroll speed (world units/sec). The layer drifts this way forever, wrapping within scrollWrapRange.")]
        public float scrollSpeed = 0f;

        [Tooltip("Total sideways range the scroll wraps over (world units). Keep small enough that the plane's edges stay out of the camera's view.")]
        public float scrollWrapRange = 6f;

        [HideInInspector]
        public Vector3 basePosition;
    }

    public Layer[] layers = new Layer[0];

    private Camera cam;
    private Vector3 camStart;

    private void Start()
    {
        cam = Camera.main;
        if (cam != null)
        {
            camStart = cam.transform.position;
        }

        foreach (var layer in layers)
        {
            if (layer != null && layer.target != null)
            {
                layer.basePosition = layer.target.position;
            }
        }
    }

    private void LateUpdate()
    {
        if (cam == null)
        {
            return;
        }

        Vector3 delta = cam.transform.position - camStart;
        foreach (var layer in layers)
        {
            if (layer == null || layer.target == null)
            {
                continue;
            }

            float swayX = Mathf.Sin(Time.time * layer.driftSpeed) * layer.driftAmount;
            float swayY = Mathf.Cos(Time.time * layer.driftSpeed * 0.7f) * layer.driftAmount * 0.35f;
            // Continuous sideways scroll, wrapping within its range:
            // Repeat keeps the offset in [0, range), centred on zero, so
            // the plane endlessly drifts one way and loops back.
            float scroll = 0f;
            if (layer.scrollSpeed != 0f && layer.scrollWrapRange > 0.01f)
            {
                scroll = Mathf.Repeat(Time.time * layer.scrollSpeed, layer.scrollWrapRange)
                    - layer.scrollWrapRange * 0.5f;
            }
            layer.target.position = layer.basePosition + new Vector3(
                -delta.x * layer.depthFactor + swayX + scroll,
                -delta.y * layer.depthFactor + swayY,
                0f);
        }
    }
}
