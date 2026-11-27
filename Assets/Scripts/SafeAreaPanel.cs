using UnityEngine;

/// <summary>
/// Fits its RectTransform to the device's safe area, so the on-screen
/// controls stay clear of notches and rounded corners. The scene builder
/// puts this on the root panel of the control canvas; it re-applies
/// whenever the safe area changes (rotation, foldables, etc.).
/// </summary>
public class SafeAreaPanel : MonoBehaviour
{
    private RectTransform rect;
    private Rect lastSafeArea;

    private void Awake()
    {
        rect = GetComponent<RectTransform>();
        Apply();
    }

    private void Update()
    {
        if (Screen.safeArea != lastSafeArea)
        {
            Apply();
        }
    }

    private void Apply()
    {
        if (rect == null || Screen.width <= 0 || Screen.height <= 0)
        {
            return;
        }
        Rect safe = Screen.safeArea;
        lastSafeArea = safe;
        Vector2 anchorMin = safe.position;
        Vector2 anchorMax = safe.position + safe.size;
        anchorMin.x /= Screen.width;
        anchorMin.y /= Screen.height;
        anchorMax.x /= Screen.width;
        anchorMax.y /= Screen.height;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
