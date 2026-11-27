using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One button of the on-screen D-pad (web-version parity controls). The
/// scene builder adds this component to each D-pad button and sets its
/// serialized fields. Direction buttons call DrakeController.MoveInDirection;
/// the centre button (hopInPlace) hops on the spot instead.
///
/// Input fires on pointer DOWN, not on Button.onClick: the web version
/// uses pointerdown for thumb responsiveness, and a Unity click needs a
/// clean press-and-release on the same small target — thumb drift on a
/// phone cancels it, which is why the pad felt dead in the first APK
/// build (Tyler, 2026-11-27). Press() is public and debounced so the
/// three delivery paths (IPointerDownHandler here, Button.onClick, and
/// the DPadTouchPoller fallback) can never double-fire one touch.
/// </summary>
public class DPadButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [Tooltip("The drake this button controls (wired by the scene builder).")]
    public DrakeController drake;

    [Tooltip("Direction this button sends the drake. Ignored when hopInPlace is set.")]
    public DrakeController.Direction direction;

    [Tooltip("Centre button: hop in place instead of moving.")]
    public bool hopInPlace;

    private static readonly Color PressedBg = new Color(0.847f, 0.29f, 0.27f, 1f); // web --puck

    private Image bg;
    private Text glyph;
    private Color bgNormal;
    private Color glyphNormal;
    private float lastPressTime = -10f;
    private bool pressed;

    private void Awake()
    {
        bg = GetComponent<Image>();
        var label = transform.Find("Label");
        if (label != null)
        {
            glyph = label.GetComponent<Text>();
        }
        if (bg != null)
        {
            bgNormal = bg.color;
        }
        if (glyph != null)
        {
            glyphNormal = glyph.color;
        }
    }

    private void Start()
    {
        var button = GetComponent<Button>();
        if (button != null)
        {
            button.onClick.AddListener(Press);
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        Press();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        Release();
    }

    /// <summary>Fire this button's action (debounced across input paths).</summary>
    public void Press()
    {
        if (Time.unscaledTime - lastPressTime < 0.12f)
        {
            return;
        }
        lastPressTime = Time.unscaledTime;
        pressed = true;
        if (bg != null)
        {
            bg.color = PressedBg;
        }
        if (glyph != null)
        {
            glyph.color = Color.white;
        }
        if (drake == null)
        {
            return;
        }
        if (hopInPlace)
        {
            drake.HopInPlace();
        }
        else
        {
            drake.MoveInDirection(direction);
        }
    }

    private void Release()
    {
        if (!pressed)
        {
            return;
        }
        pressed = false;
        if (bg != null)
        {
            bg.color = bgNormal;
        }
        if (glyph != null)
        {
            glyph.color = glyphNormal;
        }
    }

    private void Update()
    {
        // Safety net: never stay visually pressed if a pointer-up was missed.
        if (pressed && Time.unscaledTime - lastPressTime > 0.35f)
        {
            Release();
        }
    }

    private void OnDisable()
    {
        Release();
    }
}
