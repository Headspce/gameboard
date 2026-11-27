using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The player character: a pixelated drake (mallard) standing on the game
/// board. The drake hops between the board's landing spaces; while it
/// moves it animates according to the direction of travel, in EIGHT
/// directions (N, NE, E, SE, S, SW, W, NW) derived from the one reference
/// image Tyler provided.
///
/// Controls (Tyler's call, 2026-11-27): tap-to-move only — the
/// on-screen D-pad was removed after its buttons would not fire on his
/// phone. Tapping any landing space flies the drake straight to it
/// from anywhere on the board (no adjacency rule; the flight's length
/// and arc scale with distance), and tapping his own space hops in
/// place. MoveInDirection still exists for keyboard control in the
/// editor: the drake turns to face the pressed direction, then hops to
/// the neighbouring space on the 2x2 grid, or bumps in place when
/// there is no space that way. UI chips name his current space and
/// facing direction.
///
/// Board axes: +z is "north" (the back of the board, up-screen), -z is "south"
/// (the front), +x is east, -x is west.
///
/// Animation is Animator-free: each direction has a set of sprite frames
/// (see DirectionFrames) that are cycled at ~8 fps on the DrakeSprite
/// object while moving; the first frame of the set is the idle frame
/// when standing still.
///
/// Presentation is Paper Mario style: the drake IS the flat sprite
/// plane. The plane stands upright on the board, feet planted, and
/// presents the drawn view for the current direction. Its yaw is not a
/// plain billboard: it eases toward the camera-facing yaw offset by the
/// facing direction's angle to the camera (clamped to +/-maxPlaneAngle),
/// so each direction gets its own plane angle and the sheet reads as
/// turning in the 3D world while staying flat. When the direction
/// octant changes, the sheet does a quick paper flip — it spins
/// edge-on around Y and swaps the drawn view at the midpoint. A soft
/// blob shadow stays on the board under the drake while he hops, and
/// the sheet wobbles a few degrees while walking. The primitive-built
/// placeholder drake remains as a fallback for when no sprite frames
/// are assigned. No external dependencies.
/// </summary>
public class DrakeController : MonoBehaviour
{
    public enum Direction
    {
        N = 0, NE = 1, E = 2, SE = 3, S = 4, SW = 5, W = 6, NW = 7
    }

    /// <summary>One direction's animation frames. frames[0] is the idle frame.</summary>
    [System.Serializable]
    public class DirectionFrames
    {
        public Direction direction;
        public Sprite[] frames;

        public DirectionFrames()
        {
        }

        public DirectionFrames(Direction dir)
        {
            direction = dir;
            frames = new Sprite[0];
        }
    }

    [Header("Board")]
    [Tooltip("The landing spaces the drake can hop between (LandingSpace_1..4).")]
    public Transform[] spaces = new Transform[0];

    [Tooltip("Index into spaces where the drake currently stands.")]
    public int currentSpaceIndex = 0;

    [Tooltip("Height of a landing space's top surface; the drake stands this far above a space's origin. The spaces are flat discs now, so this is just the disc's thickness.")]
    public float standHeight = 0.02f;

    [Header("Movement")]
    [Tooltip("Duration of one hop between spaces, in seconds — the web version's hop takes ~0.45s whatever the distance.")]
    public float hopDuration = 0.45f;

    [Tooltip("Height of the little hop arc while moving between spaces.")]
    public float hopHeight = 0.45f;

    [Tooltip("Amplitude of the walk-bob while moving.")]
    public float bobAmount = 0.05f;

    [Tooltip("Walk-bob frequency, in cycles per second.")]
    public float bobFrequency = 5.0f;

    [Header("Sprite animation (pixel art)")]
    [Tooltip("Frame sets, one per direction. Fill these in with the drake pixel-art frames; frames[0] of each set is its idle frame.")]
    public DirectionFrames[] directionFrames = CreateDefaultFrameSets();

    [Tooltip("The billboarded DrakeSprite object that shows the pixel-art frames.")]
    public GameObject spriteObject;

    [Tooltip("Sprite playback rate while moving, in frames per second.")]
    public float framesPerSecond = 8f;

    [Header("Paper Mario presentation")]
    [Tooltip("The flat sheet's yaw offsets from the camera-facing yaw by the facing direction's angle to the camera, clamped to this many degrees either way.")]
    public float maxPlaneAngle = 60f;

    [Tooltip("Duration of the paper flip when the drake changes direction, in seconds.")]
    public float flipDuration = 0.18f;

    [Tooltip("Side-to-side paper wobble while moving, in degrees.")]
    public float wobbleDegrees = 3f;

    [Tooltip("Soft blob shadow disc that stays on the board under the drake.")]
    public Transform blobShadow;

    [Header("Controls / UI (web-version parity)")]
    [Tooltip("On-screen label showing the current space and facing direction (wired by the scene builder).")]
    public Text spaceLabel;

    [Tooltip("Optional second chip showing only the facing direction (the web version has two chips).")]
    public Text facingLabel;

    [Tooltip("White ring marking the drake's current landing space (web-version parity).")]
    public Transform spaceRing;

    [Tooltip("Duration of the bump when a direction has no neighbouring space, in seconds.")]
    public float bumpDuration = 0.25f;

    [Tooltip("How far the bump nudges the drake toward the pressed direction, in world units.")]
    public float bumpDistance = 0.18f;

    [Header("Placeholder (used until sprite frames are assigned)")]
    [Tooltip("The primitive-built placeholder drake model.")]
    public Transform placeholderModel;

    /// <summary>Raised whenever the drake's facing direction changes.</summary>
    public System.Action<Direction> DirectionChanged;

    /// <summary>Fired when a flight to a space begins (space index).</summary>
    public System.Action<int> MoveStarted;

    /// <summary>Fired when a flight lands (the new current space index).</summary>
    public System.Action<int> MoveLanded;

    public Direction Facing { get; private set; }
    public bool IsMoving { get; private set; }

    private Vector3 moveStart;
    private Vector3 moveTarget;
    private float moveDistance;
    private float moveElapsed;
    private float moveDuration;
    private float moveHeight;
    private int targetSpaceIndex = -1;

    // Bump (pressed a direction with no neighbouring space) and
    // hop-in-place state, plus the 2x2 grid the spaces form, resolved
    // from their actual positions on first use.
    private bool bumping;
    private float bumpTimer;
    private Vector3 bumpBasePos;
    private Vector3 bumpDirVec;
    private bool hopInPlaceActive;
    private float hopInPlaceTimer;
    private float hopBaseY;
    private int[] spaceColumns;
    private int[] spaceRows;

    private bool spriteMode;
    private SpriteRenderer spriteRenderer;
    private float frameTimer;
    private int frameIndex;
    private Direction frameDirection;
    private float bobPhase;
    private Vector3 placeholderBaseLocalPos;
    private Vector3 spriteBaseLocalPos;

    // Paper Mario presentation state.
    private Direction displayedDirection;
    private float planeYaw;
    private bool planeYawInitialized;
    private float currentRoll;
    private bool flipping;
    private float flipTimer;
    private bool flipSwapped;
    private Vector3 spriteBaseLocalScale;
    private Vector3 shadowBaseScale;

    /// <summary>Eight empty frame sets, one per direction, in enum order.</summary>
    public static DirectionFrames[] CreateDefaultFrameSets()
    {
        var dirs = (Direction[])System.Enum.GetValues(typeof(Direction));
        var sets = new DirectionFrames[dirs.Length];
        for (int i = 0; i < dirs.Length; i++)
        {
            sets[i] = new DirectionFrames(dirs[i]);
        }
        return sets;
    }

    /// <summary>
    /// Maps a movement vector on the board plane to one of the eight
    /// directions. +z is north (away from the camera, up-screen), -z is
    /// south (toward the camera), +x is east.
    /// </summary>
    public static Direction DirectionFromVector(Vector3 v)
    {
        v.y = 0f;
        if (v.sqrMagnitude < 0.0001f)
        {
            return Direction.S;
        }
        // 0 degrees = north (+z), 90 = east (+x), 180 = south, 270 = west.
        float angle = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        if (angle < 0f)
        {
            angle += 360f;
        }
        int octant = Mathf.RoundToInt(angle / 45f) % 8;
        return (Direction)octant;
    }

    /// <summary>The index of the space whose transform is t, or -1.</summary>
    public int IndexOfSpace(Transform t)
    {
        if (spaces == null || t == null)
        {
            return -1;
        }
        for (int i = 0; i < spaces.Length; i++)
        {
            if (spaces[i] == t)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The index of the space nearest to a board-plane point,
    /// or -1 when none is within maxDist world units.</summary>
    public int NearestSpaceIndex(Vector3 boardPoint, float maxDist)
    {
        if (spaces == null)
        {
            return -1;
        }
        int best = -1;
        float bestSqr = maxDist * maxDist;
        for (int i = 0; i < spaces.Length; i++)
        {
            if (spaces[i] == null)
            {
                continue;
            }
            Vector3 d = spaces[i].position - boardPoint;
            d.y = 0f;
            if (d.sqrMagnitude < bestSqr)
            {
                bestSqr = d.sqrMagnitude;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Hop to the landing space with the given index into spaces.</summary>
    public void MoveToSpace(int index)
    {
        if (spaces == null || index < 0 || index >= spaces.Length || spaces[index] == null)
        {
            return;
        }
        targetSpaceIndex = index;
        Vector3 p = spaces[index].position;
        BeginMove(new Vector3(p.x, standHeight, p.z));
    }

    /// <summary>Hop to an arbitrary point on the board (y is set from standHeight).</summary>
    public void MoveTo(Vector3 boardPosition)
    {
        targetSpaceIndex = -1;
        BeginMove(new Vector3(boardPosition.x, standHeight, boardPosition.z));
    }

    /// <summary>
    /// D-pad move (web-version parity): turn to face the given direction,
    /// then hop to the neighbouring landing space that way. The spaces
    /// form a 2x2 grid resolved from their actual positions: N/S switch
    /// rows, E/W switch columns, diagonals jump corner-to-corner. If
    /// there is no space that way, the drake bumps — a quick nudge
    /// toward the direction and back — while still turning to face it.
    /// </summary>
    public void MoveInDirection(Direction dir)
    {
        SetFacing(dir);
        if (IsMoving)
        {
            return;
        }
        int neighbor = ResolveNeighbor(dir);
        if (neighbor >= 0)
        {
            MoveToSpace(neighbor);
        }
        else
        {
            StartBump(dir);
        }
    }

    /// <summary>Hop on the spot (the D-pad centre button, or tapping his own space).</summary>
    public void HopInPlace()
    {
        if (IsMoving || bumping)
        {
            return;
        }
        hopInPlaceActive = true;
        hopInPlaceTimer = 0f;
        hopBaseY = transform.position.y;
    }

    /// <summary>
    /// Index of the neighbouring space in the given direction on the
    /// 2x2 grid, or -1 if the drake is already at that edge. Column and
    /// row steps are applied independently and clamped to the grid, so
    /// e.g. NW from the front-left space still hops north to the
    /// back-left space, while W from there has nowhere to go.
    /// </summary>
    private int ResolveNeighbor(Direction dir)
    {
        if (spaces == null || currentSpaceIndex < 0 || currentSpaceIndex >= spaces.Length)
        {
            return -1;
        }
        EnsureGrid();
        if (spaceColumns == null || spaceRows == null)
        {
            return -1;
        }
        Vector3 dv = DirectionVector(dir);
        int colStep = dv.x > 0.5f ? 1 : (dv.x < -0.5f ? -1 : 0);
        int rowStep = dv.z > 0.5f ? 1 : (dv.z < -0.5f ? -1 : 0);
        int targetCol = Mathf.Clamp(spaceColumns[currentSpaceIndex] + colStep, 0, 1);
        int targetRow = Mathf.Clamp(spaceRows[currentSpaceIndex] + rowStep, 0, 1);
        if (targetCol == spaceColumns[currentSpaceIndex] && targetRow == spaceRows[currentSpaceIndex])
        {
            return -1;
        }
        for (int i = 0; i < spaces.Length; i++)
        {
            if (spaceColumns[i] == targetCol && spaceRows[i] == targetRow)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Works out each space's column (0 = left, 1 = right) and row
    /// (0 = front/near the camera, 1 = back/far) from the spaces' actual
    /// positions, by splitting both axes at their median. Runs once, lazily.
    /// </summary>
    private void EnsureGrid()
    {
        if (spaceColumns != null)
        {
            return;
        }
        if (spaces == null || spaces.Length == 0)
        {
            return;
        }
        int n = spaces.Length;
        var xs = new float[n];
        var zs = new float[n];
        for (int i = 0; i < n; i++)
        {
            if (spaces[i] == null)
            {
                return;
            }
            xs[i] = spaces[i].position.x;
            zs[i] = spaces[i].position.z;
        }
        float medX = Median(xs);
        float medZ = Median(zs);
        spaceColumns = new int[n];
        spaceRows = new int[n];
        for (int i = 0; i < n; i++)
        {
            spaceColumns[i] = spaces[i].position.x <= medX ? 0 : 1;
            spaceRows[i] = spaces[i].position.z <= medZ ? 0 : 1;
        }
    }

    private static float Median(float[] values)
    {
        var sorted = (float[])values.Clone();
        System.Array.Sort(sorted);
        int mid = sorted.Length / 2;
        if (sorted.Length % 2 == 0)
        {
            return (sorted[mid - 1] + sorted[mid]) * 0.5f;
        }
        return sorted[mid];
    }

    /// <summary>Friendly name for a space, e.g. "Front-left space".</summary>
    public string GetSpaceDisplayName(int index)
    {
        EnsureGrid();
        if (spaceColumns == null || spaceRows == null ||
            index < 0 || index >= spaceColumns.Length)
        {
            return "Space " + (index + 1);
        }
        string row = spaceRows[index] == 0 ? "Front" : "Back";
        string col = spaceColumns[index] == 0 ? "left" : "right";
        return row + "-" + col + " space";
    }

    private static string DirectionDisplayName(Direction dir)
    {
        switch (dir)
        {
            case Direction.N: return "north";
            case Direction.NE: return "north-east";
            case Direction.E: return "east";
            case Direction.SE: return "south-east";
            case Direction.S: return "south";
            case Direction.SW: return "south-west";
            case Direction.W: return "west";
            case Direction.NW: return "north-west";
            default: return "south";
        }
    }

    private void UpdateSpaceLabel()
    {
        if (spaceLabel != null)
        {
            if (facingLabel != null)
            {
                spaceLabel.text = GetSpaceDisplayName(currentSpaceIndex);
                facingLabel.text = "Facing " + DirectionDisplayName(Facing);
            }
            else
            {
                spaceLabel.text = GetSpaceDisplayName(currentSpaceIndex) +
                    " · Facing " + DirectionDisplayName(Facing);
            }
        }
        UpdateSpaceRing();
    }

    /// <summary>Keeps the white current-space ring on the space the drake
    /// is on — or, mid-hop, on the space he is heading to (web parity).</summary>
    private void UpdateSpaceRing()
    {
        if (spaceRing == null || spaces == null || spaces.Length == 0)
        {
            return;
        }
        int idx = targetSpaceIndex >= 0 ? targetSpaceIndex : currentSpaceIndex;
        if (idx < 0 || idx >= spaces.Length || spaces[idx] == null)
        {
            return;
        }
        Vector3 p = spaces[idx].position;
        spaceRing.position = new Vector3(p.x, 0.02f, p.z);
    }

    private void StartBump(Direction dir)
    {
        // Keep the original base position if a bump is already running,
        // so mashing an edge direction can't walk him off his space.
        if (!bumping)
        {
            bumpBasePos = transform.position;
        }
        bumping = true;
        bumpTimer = 0f;
        bumpDirVec = DirectionVector(dir);
    }

    /// <summary>
    /// Tap-a-space: a pointer press that is not over UI raycasts into
    /// the scene; hitting a landing space's collider hops there (or hops
    /// in place if it is the space he is already on).
    /// </summary>
    private void HandleTapInput()
    {
        if (Camera.main == null || spaces == null)
        {
            return;
        }
        // Unified tap detection: a real touch (TouchPhase.Began) is
        // the phone's channel — poll it directly instead of relying on
        // mouse emulation, which a project setting can switch off.
        // The emulated/real mouse covers the editor and is only used
        // when no touch began this frame, so a tap never fires twice.
        Vector2 tapPos;
        int fingerId = -1;
        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            if (t.phase != TouchPhase.Began)
            {
                return;
            }
            tapPos = t.position;
            fingerId = t.fingerId;
        }
        else if (Input.GetMouseButtonDown(0))
        {
            tapPos = Input.mousePosition;
        }
        else
        {
            return;
        }
        if (EventSystem.current != null)
        {
            if (fingerId >= 0)
            {
                if (EventSystem.current.IsPointerOverGameObject(fingerId))
                {
                    return;
                }
            }
            else if (EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }
        }
        Ray ray = Camera.main.ScreenPointToRay(tapPos);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, 300f))
        {
            Transform t = hit.transform;
            while (t != null)
            {
                for (int i = 0; i < spaces.Length; i++)
                {
                    if (spaces[i] == t)
                    {
                        TapSpace(i);
                        return;
                    }
                }
                t = t.parent;
            }
        }
        // Fallback: project the tap onto the board plane and take the
        // nearest space within a generous radius. A phone tap should
        // still register when the ray slips past a collider edge or
        // lands on the board just beside a puck.
        if (Mathf.Abs(ray.direction.y) > 0.0001f)
        {
            float dist = -ray.origin.y / ray.direction.y;
            if (dist > 0f)
            {
                Vector3 p = ray.origin + ray.direction * dist;
                int best = NearestSpaceIndex(p, 2.1f);
                if (best >= 0)
                {
                    TapSpace(best);
                }
            }
        }
    }

    /// <summary>What a tap on a space means: fly there from anywhere on
    /// the board (no adjacency rule) — or hop in place when it is the
    /// space he is already standing on.</summary>
    private void TapSpace(int i)
    {
        if (i == currentSpaceIndex && !IsMoving)
        {
            HopInPlace();
        }
        else
        {
            MoveToSpace(i);
        }
    }

    private void BeginMove(Vector3 target)
    {
        // Cancel any bump / hop-in-place cleanly before starting out.
        if (bumping)
        {
            transform.position = bumpBasePos;
            bumping = false;
        }
        if (hopInPlaceActive)
        {
            hopInPlaceActive = false;
            Vector3 p = transform.position;
            p.y = standHeight;
            transform.position = p;
        }
        moveStart = transform.position;
        moveTarget = target;
        UpdateSpaceRing();
        Vector3 flat = moveTarget - moveStart;
        flat.y = 0f;
        moveDistance = flat.magnitude;
        moveElapsed = 0f;
        // Flight scales with distance: a short hop stays quick and low,
        // while the long diagonal across the board gets a proper little
        // flight — longer airtime, higher arc.
        moveDuration = Mathf.Clamp(0.40f + 0.065f * moveDistance, 0.45f, 0.95f);
        moveHeight = Mathf.Clamp(0.35f + 0.10f * moveDistance, 0.5f, 1.15f);
        if (moveDistance < 0.001f)
        {
            transform.position = moveTarget;
            IsMoving = false;
            return;
        }
        SetFacing(DirectionFromVector(flat));
        IsMoving = true;
        if (MoveStarted != null)
        {
            MoveStarted(targetSpaceIndex);
        }
    }

    private void Start()
    {
        if (placeholderModel != null)
        {
            placeholderBaseLocalPos = placeholderModel.localPosition;
        }
        if (spriteObject != null)
        {
            spriteBaseLocalPos = spriteObject.transform.localPosition;
            spriteBaseLocalScale = spriteObject.transform.localScale;
            spriteRenderer = spriteObject.GetComponent<SpriteRenderer>();
        }
        if (blobShadow != null)
        {
            shadowBaseScale = blobShadow.localScale;
        }
        Facing = Direction.S;
        displayedDirection = Facing;
        frameDirection = Facing;
        RefreshSpriteMode();
        ShowIdleFrame();
        UpdateSpaceLabel();
    }

    /// <summary>
    /// Switches between the sprite and the placeholder model: if any
    /// direction frame set has frames and a sprite object is assigned,
    /// the pixel-art sprite takes over; otherwise the placeholder shows.
    /// Call again after assigning frames at runtime.
    /// </summary>
    public void RefreshSpriteMode()
    {
        spriteMode = spriteObject != null && spriteRenderer != null && HasAnyFrames();
        if (spriteObject != null)
        {
            spriteObject.SetActive(spriteMode);
            if (spriteMode)
            {
                var mesh = spriteObject.GetComponent<MeshRenderer>();
                if (mesh != null)
                {
                    mesh.enabled = false;
                }
                spriteRenderer.enabled = true;
            }
        }
        if (placeholderModel != null)
        {
            placeholderModel.gameObject.SetActive(!spriteMode);
        }
    }

    private bool HasAnyFrames()
    {
        if (directionFrames == null)
        {
            return false;
        }
        foreach (var set in directionFrames)
        {
            if (set != null && set.frames != null && set.frames.Length > 0)
            {
                return true;
            }
        }
        return false;
    }

    private Sprite[] GetFrames(Direction dir)
    {
        if (directionFrames != null)
        {
            foreach (var set in directionFrames)
            {
                if (set != null && set.direction == dir)
                {
                    return set.frames;
                }
            }
        }
        return null;
    }

    private void SetFacing(Direction dir)
    {
        if (dir == Facing)
        {
            return;
        }
        Facing = dir;
        frameTimer = 0f;
        frameIndex = 0;
        if (DirectionChanged != null)
        {
            DirectionChanged(dir);
        }
        // Paper flip: turning to a new octant flips the sheet over; the
        // drawn view swaps at the flip's midpoint (see UpdateSprite).
        if (spriteMode && !flipping && dir != displayedDirection)
        {
            flipping = true;
            flipTimer = 0f;
            flipSwapped = false;
        }
        UpdateSpaceLabel();
    }

    private void Update()
    {
        float bobOffset = 0f;

        HandleTapInput();

        if (IsMoving)
        {
            Vector3 flat = moveTarget - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f)
            {
                SetFacing(DirectionFromVector(flat));
            }

            // Duration-based progress over this move's own flight time
            // and arc height (set in BeginMove from the distance).
            moveElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(moveElapsed / Mathf.Max(0.01f, moveDuration));
            Vector3 pos = Vector3.Lerp(moveStart, moveTarget, t);
            pos.y = moveTarget.y + Mathf.Sin(t * Mathf.PI) * moveHeight;

            bobPhase += Time.deltaTime * bobFrequency * Mathf.PI * 2f;
            bobOffset = Mathf.Abs(Mathf.Sin(bobPhase)) * bobAmount;

            transform.position = pos;

            if (t >= 1f)
            {
                IsMoving = false;
                transform.position = moveTarget;
                if (targetSpaceIndex >= 0)
                {
                    currentSpaceIndex = targetSpaceIndex;
                    targetSpaceIndex = -1;
                    UpdateSpaceLabel();
                    if (MoveLanded != null)
                    {
                        MoveLanded(currentSpaceIndex);
                    }
                }
                ShowIdleFrame();
            }
        }
        else if (bumping)
        {
            // Edge bump: a quick nudge toward the pressed direction and
            // back — out in the first half, home in the second. The
            // drake has already turned to face that way (SetFacing).
            bumpTimer += Time.deltaTime;
            float t = Mathf.Clamp01(bumpTimer / Mathf.Max(0.01f, bumpDuration));
            transform.position = bumpBasePos +
                bumpDirVec * (Mathf.Sin(t * Mathf.PI) * bumpDistance);
            if (t >= 1f)
            {
                transform.position = bumpBasePos;
                bumping = false;
            }
        }
        else if (hopInPlaceActive)
        {
            hopInPlaceTimer += Time.deltaTime;
            float t = Mathf.Clamp01(hopInPlaceTimer / Mathf.Max(0.01f, hopDuration));
            Vector3 pos = transform.position;
            pos.y = hopBaseY + Mathf.Sin(t * Mathf.PI) * hopHeight * 0.6f;
            transform.position = pos;
            if (t >= 1f)
            {
                hopInPlaceActive = false;
                pos.y = hopBaseY;
                transform.position = pos;
                ShowIdleFrame();
            }
        }

        UpdatePlaceholderFacing(bobOffset);
        UpdateSprite(bobOffset);
    }

    private void UpdatePlaceholderFacing(float bobOffset)
    {
        if (spriteMode || placeholderModel == null)
        {
            return;
        }
        // The placeholder model is built facing -z (toward the camera);
        // yaw it so that forward lines up with the facing direction.
        Vector3 dir = DirectionVector(Facing);
        float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + 180f;
        float yaw = Mathf.LerpAngle(transform.eulerAngles.y, targetYaw, 1f - Mathf.Exp(-12f * Time.deltaTime));
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        Vector3 p = placeholderBaseLocalPos;
        p.y += bobOffset;
        placeholderModel.localPosition = p;
    }

    private void UpdateSprite(float bobOffset)
    {
        if (!spriteMode || spriteRenderer == null)
        {
            return;
        }

        Vector3 p = spriteBaseLocalPos;
        p.y += bobOffset;
        spriteObject.transform.localPosition = p;

        // Paper flip: the sheet spins edge-on around Y (its width dips
        // to zero at the midpoint); the drawn view swaps while it is
        // edge-on, so the turn reads as flipping a sheet of paper.
        if (flipping)
        {
            flipTimer += Time.deltaTime;
            float phase = Mathf.Clamp01(flipTimer / Mathf.Max(0.01f, flipDuration));
            if (!flipSwapped && phase >= 0.5f)
            {
                flipSwapped = true;
                displayedDirection = Facing;
                frameDirection = Facing;
                frameTimer = 0f;
                frameIndex = 0;
            }
            if (phase >= 1f)
            {
                flipping = false;
                spriteObject.transform.localScale = spriteBaseLocalScale;
                if (displayedDirection != Facing)
                {
                    // Direction changed again mid-flip: flip once more.
                    flipping = true;
                    flipTimer = 0f;
                    flipSwapped = false;
                }
            }
            else
            {
                Vector3 s = spriteBaseLocalScale;
                s.x = spriteBaseLocalScale.x * Mathf.Abs(Mathf.Cos(phase * Mathf.PI));
                spriteObject.transform.localScale = s;
            }
        }

        Sprite[] frames = GetFrames(displayedDirection);
        if (frames == null || frames.Length == 0)
        {
            return;
        }

        if (displayedDirection != frameDirection)
        {
            frameDirection = displayedDirection;
            frameTimer = 0f;
            frameIndex = 0;
        }

        if (IsMoving && frames.Length > 1)
        {
            frameTimer += Time.deltaTime;
            float frameDuration = 1f / Mathf.Max(1f, framesPerSecond);
            while (frameTimer >= frameDuration)
            {
                frameTimer -= frameDuration;
                frameIndex = (frameIndex + 1) % frames.Length;
            }
        }
        else
        {
            frameIndex = 0;
        }
        spriteRenderer.sprite = frames[frameIndex];
    }

    private void ShowIdleFrame()
    {
        if (!spriteMode || spriteRenderer == null)
        {
            return;
        }
        Sprite[] frames = GetFrames(displayedDirection);
        if (frames != null && frames.Length > 0)
        {
            frameIndex = 0;
            frameDirection = displayedDirection;
            spriteRenderer.sprite = frames[0];
        }
    }

    private void LateUpdate()
    {
        if (spriteMode && spriteObject != null && Camera.main != null)
        {
            Vector3 toCam = Camera.main.transform.position - spriteObject.transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.0001f)
            {
                // Paper Mario plane angle: start from the yaw that faces
                // the sheet squarely at the camera, then offset it by
                // the facing direction's signed angle to the camera
                // (clamped), so each direction presents the sheet at its
                // own angle — angled toward the way he is heading, never
                // fully edge-on. Eased, and held when idle (Facing keeps
                // the last direction), so the sheet never jitters.
                float cameraYaw = Mathf.Atan2(toCam.x, toCam.z) * Mathf.Rad2Deg;
                Vector3 camForward = -toCam.normalized;
                Vector3 facing = DirectionVector(Facing);
                float signed = Mathf.Atan2(
                    camForward.z * facing.x - camForward.x * facing.z,
                    camForward.x * facing.x + camForward.z * facing.z) * Mathf.Rad2Deg;
                float targetYaw = cameraYaw - Mathf.Clamp(signed, -maxPlaneAngle, maxPlaneAngle);
                if (!planeYawInitialized)
                {
                    planeYaw = targetYaw;
                    planeYawInitialized = true;
                }
                else
                {
                    planeYaw = Mathf.LerpAngle(planeYaw, targetYaw,
                        1f - Mathf.Exp(-10f * Time.deltaTime));
                }

                // Paper wobble: a few degrees of roll around the sheet's
                // facing axis while walking, easing back to flat at rest.
                float targetRoll = IsMoving ? Mathf.Sin(bobPhase) * wobbleDegrees : 0f;
                currentRoll = Mathf.Lerp(currentRoll, targetRoll,
                    1f - Mathf.Exp(-12f * Time.deltaTime));

                spriteObject.transform.rotation =
                    Quaternion.AngleAxis(planeYaw, Vector3.up) *
                    Quaternion.AngleAxis(currentRoll, Vector3.forward);
            }
        }

        // Blob shadow: stays flat on the board surface under the drake
        // while he hops (it is a child, so its local height cancels the
        // hop), and shrinks slightly at the top of the hop.
        if (blobShadow != null)
        {
            float hop = Mathf.Clamp01(
                (transform.position.y - standHeight) / Mathf.Max(0.01f, hopHeight));
            Vector3 lp = blobShadow.localPosition;
            lp.x = 0f;
            lp.z = 0f;
            lp.y = standHeight - transform.position.y + 0.012f;
            blobShadow.localPosition = lp;
            float shrink = 1f - 0.25f * hop;
            blobShadow.localScale = new Vector3(
                shadowBaseScale.x * shrink, shadowBaseScale.y, shadowBaseScale.z * shrink);
        }
    }

    /// <summary>Unit vector on the board plane for a direction.</summary>
    public static Vector3 DirectionVector(Direction dir)
    {
        switch (dir)
        {
            case Direction.N: return new Vector3(0f, 0f, 1f);
            case Direction.NE: return new Vector3(0.7071f, 0f, 0.7071f);
            case Direction.E: return new Vector3(1f, 0f, 0f);
            case Direction.SE: return new Vector3(0.7071f, 0f, -0.7071f);
            case Direction.S: return new Vector3(0f, 0f, -1f);
            case Direction.SW: return new Vector3(-0.7071f, 0f, -0.7071f);
            case Direction.W: return new Vector3(-1f, 0f, 0f);
            case Direction.NW: return new Vector3(-0.7071f, 0f, 0.7071f);
            default: return Vector3.zero;
        }
    }
}
