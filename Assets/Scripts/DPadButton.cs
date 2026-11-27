using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One button of the on-screen D-pad (web-version parity controls). The
/// scene builder adds this component to each D-pad button and sets its
/// serialized fields; the click listener is registered here at runtime,
/// because listeners added by an editor script would not survive the
/// scene save. Direction buttons call DrakeController.MoveInDirection;
/// the centre button (hopInPlace) hops on the spot instead.
/// </summary>
public class DPadButton : MonoBehaviour
{
    [Tooltip("The drake this button controls (wired by the scene builder).")]
    public DrakeController drake;

    [Tooltip("Direction this button sends the drake. Ignored when hopInPlace is set.")]
    public DrakeController.Direction direction;

    [Tooltip("Centre button: hop in place instead of moving.")]
    public bool hopInPlace;

    private void Start()
    {
        var button = GetComponent<Button>();
        if (button != null)
        {
            button.onClick.AddListener(OnClick);
        }
    }

    private void OnClick()
    {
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
}
