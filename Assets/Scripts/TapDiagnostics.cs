using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// TEMPORARY diagnostic build aid (added 2026-11-27): proves where
/// Tyler's phone taps die. It polls input at the rawest level Unity
/// offers — TouchPhase.Began and Input.GetMouseButtonDown in Update,
/// no UI events, no pointer handlers — and for every tap it:
///   * fires a red ripple ring at the tap point (pure visual proof
///     the tap reached the game), and
///   * appends a line to the on-screen log (top-left, under the
///     chips): tap number, screen coordinates, which input channel
///     fired, what the scene raycast / board-plane fallback found,
///     and whether the EventSystem thought the tap was over UI.
/// It also logs flight starts and landings from DrakeController's
/// MoveStarted / MoveLanded events. If the ripple never appears, the
/// input never reaches Unity at all; if the ripple appears but the
/// drake does not move, the log line says which layer said no.
/// Remove once tap-to-move is confirmed working on Tyler's phone.
/// </summary>
public class TapDiagnostics : MonoBehaviour
{
    public DrakeController drake;
    public Text logText;
    public RectTransform rippleLayer;

    private const int MaxLines = 7;
    private readonly List<string> lines = new List<string>();
    private readonly List<Ripple> ripples = new List<Ripple>();
    private int tapCount;
    private Sprite ringSprite;

    private class Ripple
    {
        public RectTransform rect;
        public Image image;
        public float age;
    }

    private void Start()
    {
        Log("tap log ready");
        Log("touch supported: " + Input.touchSupported +
            ", mouse-sim: " + Input.simulateMouseWithTouches);
        if (drake != null)
        {
            drake.MoveStarted += OnMoveStarted;
            drake.MoveLanded += OnMoveLanded;
        }
    }

    private void OnDestroy()
    {
        if (drake != null)
        {
            drake.MoveStarted -= OnMoveStarted;
            drake.MoveLanded -= OnMoveLanded;
        }
    }

    private void OnMoveStarted(int index)
    {
        Log("-> flying to " + SpaceName(index));
    }

    private void OnMoveLanded(int index)
    {
        Log("landed: " + SpaceName(index));
    }

    private string SpaceName(int index)
    {
        return drake != null ? drake.GetSpaceDisplayName(index) : ("space " + index);
    }

    private void Update()
    {
        // Raw input polling: touch first (it is the phone's real
        // channel); the mouse channel only counts when no touch began
        // this frame, so one physical tap is never double-logged.
        Vector2 pos;
        string channel;
        int fingerId = -1;
        bool tapped = false;
        pos = Vector2.zero;
        channel = "";

        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began)
                {
                    pos = t.position;
                    fingerId = t.fingerId;
                    channel = "touch";
                    tapped = true;
                    break;
                }
            }
        }
        if (!tapped && Input.GetMouseButtonDown(0))
        {
            pos = Input.mousePosition;
            channel = "mouse";
            tapped = true;
        }

        if (tapped)
        {
            OnTap(pos, channel, fingerId);
        }

        UpdateRipples();
    }

    private void OnTap(Vector2 pos, string channel, int fingerId)
    {
        tapCount++;
        SpawnRipple(pos);

        string hitDesc = "no camera";
        bool overUI = false;
        if (EventSystem.current != null)
        {
            overUI = fingerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(fingerId)
                : EventSystem.current.IsPointerOverGameObject();
        }
        if (Camera.main != null && drake != null)
        {
            hitDesc = DescribeHit(Camera.main.ScreenPointToRay(pos));
        }
        Log("Tap " + tapCount + " @ (" + (int)pos.x + "," + (int)pos.y + ") " +
            channel + " -> " + hitDesc + (overUI ? " [over UI]" : ""));
    }

    /// <summary>Repeats DrakeController's hit logic for reporting:
    /// physics raycast first, then the board-plane nearest-space
    /// fallback, so the log shows what a tap on that spot would do.</summary>
    private string DescribeHit(Ray ray)
    {
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, 300f))
        {
            Transform t = hit.transform;
            while (t != null)
            {
                int idx = drake.IndexOfSpace(t);
                if (idx >= 0)
                {
                    return "hit: " + SpaceName(idx);
                }
                t = t.parent;
            }
            return "hit: " + hit.transform.name + " (not a space)";
        }
        if (Mathf.Abs(ray.direction.y) > 0.0001f)
        {
            float dist = -ray.origin.y / ray.direction.y;
            if (dist > 0f)
            {
                Vector3 p = ray.origin + ray.direction * dist;
                int best = drake.NearestSpaceIndex(p, 2.1f);
                if (best >= 0)
                {
                    return "near: " + SpaceName(best);
                }
            }
        }
        return "hit: nothing";
    }

    private void SpawnRipple(Vector2 screenPos)
    {
        if (rippleLayer == null)
        {
            return;
        }
        if (ringSprite == null)
        {
            ringSprite = MakeRingSprite();
        }
        var go = new GameObject("TapRipple", typeof(RectTransform));
        go.transform.SetParent(rippleLayer, false);
        var rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(46f, 46f);
        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rippleLayer, screenPos, null, out local))
        {
            rect.anchoredPosition = local;
        }
        var img = go.AddComponent<Image>();
        img.sprite = ringSprite;
        img.color = new Color(0.85f, 0.29f, 0.27f, 0.9f);
        img.raycastTarget = false;
        ripples.Add(new Ripple { rect = rect, image = img, age = 0f });
    }

    private void UpdateRipples()
    {
        for (int i = ripples.Count - 1; i >= 0; i--)
        {
            var r = ripples[i];
            r.age += Time.deltaTime;
            float t = Mathf.Clamp01(r.age / 0.45f);
            float size = Mathf.Lerp(46f, 120f, t);
            r.rect.sizeDelta = new Vector2(size, size);
            var c = r.image.color;
            c.a = Mathf.Lerp(0.9f, 0f, t);
            r.image.color = c;
            if (t >= 1f)
            {
                Destroy(r.rect.gameObject);
                ripples.RemoveAt(i);
            }
        }
    }

    /// <summary>A soft ring drawn pixel by pixel (no texture asset
    /// needed): transparent except for a band near the edge.</summary>
    private static Sprite MakeRingSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        Vector2 center = new Vector2(size / 2f, size / 2f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / (size / 2f);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.86f) / 0.14f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private void Log(string line)
    {
        lines.Add(line);
        while (lines.Count > MaxLines)
        {
            lines.RemoveAt(0);
        }
        if (logText != null)
        {
            logText.text = string.Join("\n", lines.ToArray());
        }
    }
}
