using UnityEngine;

/// <summary>
/// Fallback D-pad input that does not depend on the EventSystem at all:
/// polls raw touches (and the mouse, for editor testing) and hit-tests
/// them against the D-pad buttons' screen rects, calling
/// DPadButton.Press() — which is debounced, so this never double-fires
/// alongside the normal EventSystem path. Added after the first APK's
/// pad received no usable clicks on Tyler's phone (2026-11-27): whatever
/// a given device does to the UI event chain, the pad still works.
/// </summary>
public class DPadTouchPoller : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public RectTransform rect;
        public DPadButton button;
    }

    [Tooltip("The D-pad buttons to hit-test (wired by the scene builder).")]
    public Entry[] entries = new Entry[0];

    private void Update()
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began)
            {
                HitTest(touch.position);
            }
        }
        if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
        {
            HitTest(Input.mousePosition);
        }
    }

    private void HitTest(Vector2 screenPos)
    {
        if (entries == null)
        {
            return;
        }
        foreach (var entry in entries)
        {
            if (entry == null || entry.rect == null || entry.button == null)
            {
                continue;
            }
            if (RectTransformUtility.RectangleContainsScreenPoint(entry.rect, screenPos, null))
            {
                entry.button.Press();
                return;
            }
        }
    }
}
