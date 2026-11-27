using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Assets/Scenes/GameBoard.unity from Tyler's sketch photo:
/// a thick pale slab (the game board) floating over a sea of clouds, with
/// four red landing spaces on top, near the corners.
///
/// Flat vs 3D split (Tyler's Nov 22, 2026 direction, matching the web
/// version he approved): the landing spaces and the drake stay FLAT —
/// each landing space (LandingSpace_1..4, formerly Piece_1..5) is now a
/// flat paper-style disc lying on the board top, a plane carrying a
/// procedurally drawn sticker texture (darker red lip ring, red band,
/// lighter red centre — the old puck colours) with an unlit material,
/// so it reads as a flat sticker version of the old stacked-cylinder
/// puck. Everything else stays 3D: the slab itself, and the clouds
/// background — the photo's own clouds (ink removed by
/// tools/make_cloud_textures.py) on two large single-texture planes in
/// 3D space, Wrap = Clamp, non-repeating, wired to ParallaxLayers,
/// which parallaxes them and drifts them slowly sideways (wrapping).
///
/// The drake (the player character) stands on the front-left landing
/// space, Paper Mario style: he is a flat sprite plane carrying Tyler's
/// pixel-art drake — the 8 direction views sliced from the generated
/// sheet into Assets/Sprites/directions/ (drake_N.png .. drake_NW.png),
/// one per DrakeController.DirectionFrames set, pivot at the feet.
/// DrakeController angles the sheet per direction, paper-flips it on
/// turns, and keeps a blob shadow under him. The primitive-built mallard
/// (grey body, green head, yellow bill, white neck ring) is still built
/// but left INACTIVE as a fallback.
///
/// Controls (web-version parity): a screen-space Canvas with a current-
/// space label and a chunky 3x3 on-screen D-pad (DPadButton components
/// wired to DrakeController.MoveInDirection / HopInPlace), inside a
/// SafeAreaPanel root. Tapping a landing space also hops there — that
/// input is handled in DrakeController itself.
///
/// Invoked from CI via: -executeMethod BuildGameBoardScene.Build
/// (GameBoardScreenshot.Capture calls this too, so the screenshot always
/// shows the scene exactly as this builder produces it.)
/// </summary>
public static class BuildGameBoardScene
{
    public const string ScenePath = "Assets/Scenes/GameBoard.unity";
    private const string FarTexturePath = "Assets/Textures/clouds.png";
    private const string NearTexturePath = "Assets/Textures/clouds_near.png";

    public static void Build()
    {
        ConfigureTextureImporter(FarTexturePath);
        ConfigureTextureImporter(NearTexturePath);

        var farTex = AssetDatabase.LoadAssetAtPath<Texture2D>(FarTexturePath);
        var nearTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NearTexturePath);
        if (farTex == null || nearTex == null)
        {
            Debug.LogError("BuildGameBoardScene: cloud textures missing under Assets/Textures/.");
            EditorApplication.Exit(1);
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // --- Lighting / atmosphere: soft sky ambient + one warm sun. ---
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.52f, 0.59f, 0.70f);
        RenderSettings.fog = false;

        var sun = new GameObject("Sun Light");
        var sunLight = sun.AddComponent<Light>();
        sunLight.type = LightType.Directional;
        sunLight.color = new Color(1.0f, 0.95f, 0.86f);
        sunLight.intensity = 1.15f;
        sunLight.shadows = LightShadows.None;
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        SceneManager.MoveGameObjectToScene(sun, scene);

        // --- Main camera: 3/4 view from front-above, like the sketch. ---
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.58f, 0.66f, 0.80f);
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 220f;
        camGo.transform.position = new Vector3(0f, 6.8f, -11.8f);
        camGo.transform.LookAt(new Vector3(0f, -0.2f, 0f));
        SceneManager.MoveGameObjectToScene(camGo, scene);

        // --- The board: one solid slab with a BoxCollider. Top at y = 0. ---
        var boardMat = new Material(Shader.Find("Standard"))
        {
            name = "BoardMat",
            color = new Color(0.93f, 0.94f, 0.96f)
        };
        boardMat.SetFloat("_Metallic", 0f);
        boardMat.SetFloat("_Glossiness", 0.15f);

        var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "GameBoard";
        board.transform.position = new Vector3(0f, -0.5f, 0f);
        board.transform.localScale = new Vector3(10f, 1f, 6.6f);
        board.GetComponent<MeshRenderer>().sharedMaterial = boardMat;
        // CreatePrimitive(Cube) already includes a BoxCollider: solid.
        SceneManager.MoveGameObjectToScene(board, scene);

        // --- The landing spaces: four FLAT paper-style discs lying on
        // the board top (formerly the stacked-cylinder pucks, and before
        // them the flat Piece_1..5 discs). ---
        // Per Tyler's Nov 22, 2026 direction the spaces stay flat like
        // the drake: each is a single Plane primitive carrying a
        // procedurally drawn sticker texture — transparent outside the
        // disc, a darker red outer ring / lip, a red band, and a lighter
        // red centre, in the old puck colours — under an unlit
        // transparent material, so there is no 3D shading on it at all:
        // a flat sticker version of the same puck. The disc floats a
        // hair above the board top (y = 0.011) to avoid z-fighting; its
        // effective thickness is the ~0.02 the drake's standHeight uses.
        // The group carries the oval scaling (1.15 x 0.80 in plan) and a
        // flat BoxCollider for tap raycasts; the disc stays circular in
        // local space.
        var spaceTex = MakeLandingSpaceTexture();
        var spaceMat = new Material(Shader.Find("Unlit/Transparent"))
        {
            name = "LandingSpaceMat",
            mainTexture = spaceTex
        };

        // Four spaces near the four corners, inset ~15-20% from the
        // edges — the notebook sketch's dot layout. Front pair sits
        // wider apart than the back pair, matching the perspective.
        var spacePositions = new[]
        {
            new Vector2(-2.7f, -1.9f),
            new Vector2(2.9f, -1.9f),
            new Vector2(-3.4f, 1.1f),
            new Vector2(3.6f, 1.1f)
        };

        var spaceTransforms = new List<Transform>();

        for (int i = 0; i < spacePositions.Length; i++)
        {
            // LandingSpace_1..4 (these were Piece_1..5 in the first build).
            var group = new GameObject("LandingSpace_" + (i + 1));
            spaceTransforms.Add(group.transform);
            group.transform.position = new Vector3(spacePositions[i].x, 0f, spacePositions[i].y);
            // Oval plan: 1.15 x 0.80 overall, applied once on the group.
            group.transform.localScale = new Vector3(1.15f, 1f, 0.80f);

            // One flat collider for the whole space, on the group (the
            // footprint is the unit square in local space, scaled oval
            // by the group) — this is what tap raycasts hit.
            var groupCollider = group.AddComponent<BoxCollider>();
            groupCollider.center = new Vector3(0f, 0.03f, 0f);
            groupCollider.size = new Vector3(1f, 0.06f, 1f);

            // The flat sticker disc itself. A Plane primitive lies in
            // the XZ plane facing +Y and spans 10x10, so a local scale
            // of 0.1 makes it exactly the unit footprint.
            var disc = GameObject.CreatePrimitive(PrimitiveType.Plane);
            disc.name = "LandingSpace_" + (i + 1) + "_Disc";
            var discCollider = disc.GetComponent<MeshCollider>();
            if (discCollider != null)
            {
                Object.DestroyImmediate(discCollider);
            }
            disc.transform.SetParent(group.transform, false);
            disc.transform.localPosition = new Vector3(0f, 0.011f, 0f);
            disc.transform.localScale = new Vector3(0.1f, 1f, 0.1f);
            disc.GetComponent<MeshRenderer>().sharedMaterial = spaceMat;
            SceneManager.MoveGameObjectToScene(group, scene);
        }

        // --- The drake: the player character, standing on the front-left
        // landing space (LandingSpace_3). Paper Mario style: the real
        // character is the flat DrakeSprite plane further below, carrying
        // the sliced pixel-art views. The primitive-built mallard here —
        // grey ellipsoid body, chestnut breast, green head, yellow bill,
        // white neck ring, orange feet, built facing -z (toward the
        // camera) — is kept as a fallback and left INACTIVE. ---
        var drakeStart = spacePositions[2]; // front-left space
        var drake = new GameObject("Drake");
        // The spaces are flat discs now, so he stands at disc height.
        drake.transform.position = new Vector3(drakeStart.x, 0.02f, drakeStart.y);
        SceneManager.MoveGameObjectToScene(drake, scene);

        var drakeModel = new GameObject("DrakeModel");
        drakeModel.transform.SetParent(drake.transform, false);

        var bodyMat = MakeStandard("DrakeBody", new Color(0.58f, 0.56f, 0.53f), 0.25f);
        var breastMat = MakeStandard("DrakeBreast", new Color(0.45f, 0.26f, 0.16f), 0.25f);
        var headMat = MakeStandard("DrakeHead", new Color(0.04f, 0.42f, 0.18f), 0.45f);
        var billMat = MakeStandard("DrakeBill", new Color(0.98f, 0.75f, 0.10f), 0.35f);
        var ringMat = MakeStandard("DrakeNeckRing", new Color(0.95f, 0.95f, 0.95f), 0.3f);
        var tailMat = MakeStandard("DrakeTail", new Color(0.25f, 0.24f, 0.23f), 0.25f);
        var feetMat = MakeStandard("DrakeFeet", new Color(0.95f, 0.50f, 0.08f), 0.3f);

        // Local space: root at the feet, -z is the facing direction.
        AddDrakePart(drakeModel.transform, PrimitiveType.Sphere, "Body",
            new Vector3(0f, 0.34f, 0.04f), new Vector3(0.56f, 0.50f, 0.90f), bodyMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Sphere, "Breast",
            new Vector3(0f, 0.30f, -0.30f), new Vector3(0.40f, 0.36f, 0.28f), breastMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Cube, "Tail",
            new Vector3(0f, 0.44f, 0.48f), new Vector3(0.24f, 0.06f, 0.32f), tailMat,
            new Vector3(-25f, 0f, 0f));
        // White neck ring: a short, slightly wider cylinder at the neck —
        // the torus substitute.
        AddDrakePart(drakeModel.transform, PrimitiveType.Cylinder, "NeckRing",
            new Vector3(0f, 0.54f, -0.30f), new Vector3(0.34f, 0.07f, 0.34f), ringMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Sphere, "Head",
            new Vector3(0f, 0.68f, -0.34f), new Vector3(0.38f, 0.38f, 0.40f), headMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Cube, "Bill",
            new Vector3(0f, 0.63f, -0.56f), new Vector3(0.17f, 0.05f, 0.24f), billMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Cube, "Foot_L",
            new Vector3(-0.11f, 0.02f, -0.03f), new Vector3(0.10f, 0.04f, 0.18f), feetMat);
        AddDrakePart(drakeModel.transform, PrimitiveType.Cube, "Foot_R",
            new Vector3(0.11f, 0.02f, -0.03f), new Vector3(0.10f, 0.04f, 0.18f), feetMat);

        // The paper sprite is the look now: the primitive model is a
        // fallback only, so it starts inactive (DrakeController would
        // also switch it off, since sprite frames are assigned below).
        drakeModel.SetActive(false);

        // --- The paper drake: a flat sprite plane, Paper Mario style. ---
        // Load the 8 sliced direction views (Assets/Sprites/directions/)
        // as real Sprite assets — bottom-centre pivot so the feet plant
        // on the space top, per-texture pixels-per-unit so every view
        // stands the same height (~0.95 world units) — and give each
        // direction's frame set its view as its single (idle) frame.
        var drakeSprites = LoadDrakeDirectionSprites();

        var drakeSprite = new GameObject("DrakeSprite");
        drakeSprite.transform.SetParent(drake.transform, false);
        // Local y = 0 is the drake root, which sits on the space top;
        // the bottom-centre pivot plants the feet exactly there.
        drakeSprite.transform.localPosition = Vector3.zero;
        var spriteRenderer = drakeSprite.AddComponent<SpriteRenderer>();
        var southSprite = drakeSprites[(int)DrakeController.Direction.S];
        if (southSprite != null)
        {
            spriteRenderer.sprite = southSprite;
        }

        // Soft blob shadow: a flat dark translucent disc on the board
        // under the drake. DrakeController keeps it at board height
        // (and shrinks it slightly) while the drake hops.
        var blobShadow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        blobShadow.name = "DrakeBlobShadow";
        var shadowCollider = blobShadow.GetComponent<Collider>();
        if (shadowCollider != null)
        {
            Object.DestroyImmediate(shadowCollider);
        }
        var shadowBounds = blobShadow.GetComponent<MeshFilter>().sharedMesh.bounds;
        blobShadow.transform.localScale = new Vector3(
            0.7f / shadowBounds.size.x,
            0.02f / shadowBounds.size.y,
            0.7f / shadowBounds.size.z);
        blobShadow.transform.SetParent(drake.transform, false);
        blobShadow.transform.localPosition = new Vector3(0f, 0.012f, 0f);
        blobShadow.GetComponent<MeshRenderer>().sharedMaterial =
            MakeTransparent("DrakeBlobShadowMat", new Color(0f, 0f, 0f, 0.3f));

        var drakeController = drake.AddComponent<DrakeController>();
        drakeController.spaces = spaceTransforms.ToArray();
        drakeController.currentSpaceIndex = 2;
        drakeController.standHeight = 0.02f;
        drakeController.placeholderModel = drakeModel.transform;
        drakeController.spriteObject = drakeSprite;
        drakeController.blobShadow = blobShadow.transform;

        var frameSets = DrakeController.CreateDefaultFrameSets();
        for (int i = 0; i < frameSets.Length; i++)
        {
            if (drakeSprites[i] != null)
            {
                frameSets[i].frames = new[] { drakeSprites[i] };
            }
        }
        drakeController.directionFrames = frameSets;

        // --- On-screen controls: D-pad + current-space label. ---
        BuildControls(drakeController, scene);

        // --- Clouds background: two large planes, one texture each, no tiling. ---
        var farMat = new Material(Shader.Find("Unlit/Texture"))
        {
            name = "CloudsFarMat",
            mainTexture = farTex,
            color = new Color(0.94f, 0.97f, 1.0f)
        };
        var farPlane = MakeCloudPlane("CloudsFar", farMat, scene);
        farPlane.transform.position = new Vector3(0f, 3f, 36f);
        farPlane.transform.localScale = new Vector3(7.2f, 1f, 4.0f); // 72 x 40 world units

        var nearMat = new Material(Shader.Find("Unlit/Transparent"))
        {
            name = "CloudsNearMat",
            mainTexture = nearTex,
            color = new Color(1.0f, 0.99f, 0.97f)
        };
        var nearPlane = MakeCloudPlane("CloudsNear", nearMat, scene);
        nearPlane.transform.position = new Vector3(0f, -8.5f, 22f);
        nearPlane.transform.localScale = new Vector3(6.0f, 1f, 1.9f); // 60 x 19 world units

        // --- Parallax wiring. ---
        var parallaxGo = new GameObject("Parallax");
        var parallax = parallaxGo.AddComponent<ParallaxLayers>();
        parallax.layers = new[]
        {
            new ParallaxLayers.Layer
            {
                target = farPlane.transform,
                depthFactor = 0.08f,
                driftSpeed = 0.021f,
                driftAmount = 1.2f,
                // Slow sideways scroll, wrapping over 6 units (a wrap
                // every ~2 minutes); sway + scroll stay inside the
                // plane's margin beyond the camera's view.
                scrollSpeed = 0.05f,
                scrollWrapRange = 6f
            },
            new ParallaxLayers.Layer
            {
                target = nearPlane.transform,
                depthFactor = 0.22f,
                driftSpeed = 0.037f,
                driftAmount = 1.1f,
                scrollSpeed = 0.09f,
                scrollWrapRange = 10f
            }
        };
        SceneManager.MoveGameObjectToScene(parallaxGo, scene);

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Debug.Log("BuildGameBoardScene: saved " + ScenePath);
    }

    /// <summary>
    /// Draws the flat landing-space sticker texture procedurally and
    /// saves it as Assets/Textures/landing_space.png: transparent
    /// outside the disc, then (outside in) a dark outline, the darker
    /// red lip ring, the main red band, and the lighter red centre —
    /// the old stacked-puck colours, flattened. The disc is drawn as a
    /// circle; the space group's oval scale (1.15 x 0.80) makes it an
    /// oval in the scene, same as the old pucks.
    /// </summary>
    private static Texture2D MakeLandingSpaceTexture()
    {
        const string path = "Assets/Textures/landing_space.png";
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var clear = new Color(0f, 0f, 0f, 0f);
        var outline = new Color(0.45f, 0.02f, 0.02f, 0.95f);
        var lip = new Color(0.72f, 0.05f, 0.05f, 0.95f);
        var main = new Color(1f, 0.08f, 0.08f, 0.95f);
        var centre = new Color(1f, 0.38f, 0.38f, 0.97f);
        float c = (size - 1) * 0.5f;
        float maxR = size * 0.5f - 1f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / maxR;
                Color col;
                if (d > 1f)
                {
                    col = clear;
                }
                else if (d > 0.94f)
                {
                    col = outline;
                }
                else if (d > 0.82f)
                {
                    col = lip;
                }
                else if (d > 0.60f)
                {
                    col = main;
                }
                else
                {
                    col = centre;
                }
                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply();

        Directory.CreateDirectory("Assets/Textures");
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        var loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (loaded == null)
        {
            Debug.LogWarning("BuildGameBoardScene: landing space texture failed to load: " + path);
        }
        return loaded;
    }

    /// <summary>
    /// Builds the on-screen controls (web-version parity): an
    /// EventSystem, a screen-space Canvas scaled for phones, a safe-area
    /// root holding a current-space label at the top and a chunky 3x3
    /// D-pad at the bottom-right. Each D-pad button carries a DPadButton
    /// component whose serialized fields point at the drake — the
    /// component registers the actual click listener at runtime, since
    /// editor-added listeners would not survive the scene save. The
    /// centre button hops in place.
    /// </summary>
    private static void BuildControls(DrakeController drake, Scene scene)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        // EventSystem so the buttons receive touches and clicks.
        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<StandaloneInputModule>();
        SceneManager.MoveGameObjectToScene(eventSystem, scene);

        var canvasGo = new GameObject("GameCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        SceneManager.MoveGameObjectToScene(canvasGo, scene);

        // Safe-area root: its children keep clear of notches and
        // rounded corners (SafeAreaPanel fits it at runtime).
        var safe = new GameObject("SafeArea", typeof(RectTransform));
        safe.transform.SetParent(canvasGo.transform, false);
        var safeRect = safe.GetComponent<RectTransform>();
        safeRect.anchorMin = Vector2.zero;
        safeRect.anchorMax = Vector2.one;
        safeRect.offsetMin = Vector2.zero;
        safeRect.offsetMax = Vector2.zero;
        safe.AddComponent<SafeAreaPanel>();

        // Current-space label, top centre. DrakeController rewrites its
        // text whenever the drake arrives or turns.
        var labelGo = new GameObject("SpaceLabel", typeof(RectTransform));
        labelGo.transform.SetParent(safe.transform, false);
        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0.5f, 1f);
        labelRect.anchorMax = new Vector2(0.5f, 1f);
        labelRect.pivot = new Vector2(0.5f, 1f);
        labelRect.anchoredPosition = new Vector2(0f, -18f);
        labelRect.sizeDelta = new Vector2(900f, 60f);
        var label = labelGo.AddComponent<Text>();
        label.font = font;
        label.fontSize = 36;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = "Front-left space · Facing south";
        label.raycastTarget = false;
        var labelOutline = labelGo.AddComponent<Outline>();
        labelOutline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        labelOutline.effectDistance = new Vector2(2f, -2f);
        drake.spaceLabel = label;

        // D-pad: 3x3 grid of chunky touch targets, bottom-right.
        var padGo = new GameObject("DPad", typeof(RectTransform));
        padGo.transform.SetParent(safe.transform, false);
        var padRect = padGo.GetComponent<RectTransform>();
        padRect.anchorMin = new Vector2(1f, 0f);
        padRect.anchorMax = new Vector2(1f, 0f);
        padRect.pivot = new Vector2(1f, 0f);
        padRect.anchoredPosition = new Vector2(-20f, 20f);
        padRect.sizeDelta = new Vector2(284f, 284f);
        var grid = padGo.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(88f, 88f);
        grid.spacing = new Vector2(10f, 10f);
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.MiddleCenter;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;

        // Grid order: NW N NE / W centre E / SW S SE.
        var buttons = new[]
        {
            new { Dir = DrakeController.Direction.NW, Glyph = "↖", Center = false },
            new { Dir = DrakeController.Direction.N, Glyph = "↑", Center = false },
            new { Dir = DrakeController.Direction.NE, Glyph = "↗", Center = false },
            new { Dir = DrakeController.Direction.W, Glyph = "←", Center = false },
            new { Dir = DrakeController.Direction.S, Glyph = "●", Center = true },
            new { Dir = DrakeController.Direction.E, Glyph = "→", Center = false },
            new { Dir = DrakeController.Direction.SW, Glyph = "↙", Center = false },
            new { Dir = DrakeController.Direction.S, Glyph = "↓", Center = false },
            new { Dir = DrakeController.Direction.SE, Glyph = "↘", Center = false }
        };
        foreach (var spec in buttons)
        {
            string btnName = "DPadButton_" + (spec.Center ? "Center" : spec.Dir.ToString());
            var btnGo = new GameObject(btnName, typeof(RectTransform));
            btnGo.transform.SetParent(padGo.transform, false);
            var img = btnGo.AddComponent<Image>();
            img.color = spec.Center
                ? new Color(1f, 0.38f, 0.38f, 0.75f)
                : new Color(0.08f, 0.10f, 0.14f, 0.55f);
            var btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = img;

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(btnGo.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            var txt = textGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = spec.Center ? 30 : 42;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.text = spec.Glyph;
            txt.raycastTarget = false;

            var pad = btnGo.AddComponent<DPadButton>();
            pad.drake = drake;
            pad.direction = spec.Dir;
            pad.hopInPlace = spec.Center;
        }
    }

    /// <summary>Transparent Standard material in an arbitrary colour.</summary>
    private static Material MakeTransparent(string name, Color color)
    {
        var mat = new Material(Shader.Find("Standard")) { name = name };
        mat.color = color;
        mat.SetFloat("_Mode", 3f); // Transparent
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
        return mat;
    }

    /// <summary>
    /// Loads the 8 sliced drake direction views from
    /// Assets/Sprites/directions/ as Sprite assets, indexed by
    /// (int)DrakeController.Direction (enum order N, NE, E, SE, S, SW,
    /// W, NW). Each texture's importer is set to Sprite (Single) with a
    /// bottom-centre pivot (feet planted) and Point filtering (crisp
    /// pixel art); pixels-per-unit is set per texture so every view
    /// stands ~0.95 world units tall despite the views' differing pixel
    /// sizes. Missing files log a warning and leave a null slot.
    /// </summary>
    private static Sprite[] LoadDrakeDirectionSprites()
    {
        var names = new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        var sprites = new Sprite[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string path = "Assets/Sprites/directions/drake_" + names[i] + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("BuildGameBoardScene: drake sprite missing: " + path);
                continue;
            }
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePivot = new Vector2(0.5f, 0f);
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null)
            {
                Debug.LogWarning("BuildGameBoardScene: drake texture failed to load: " + path);
                continue;
            }
            float ppu = tex.height / 0.95f;
            if (Mathf.Abs(importer.spritePixelsPerUnit - ppu) > 0.01f)
            {
                importer.spritePixelsPerUnit = ppu;
                importer.SaveAndReimport();
            }
            sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprites[i] == null)
            {
                Debug.LogWarning("BuildGameBoardScene: drake sprite failed to load: " + path);
            }
        }
        return sprites;
    }

    /// <summary>Plain opaque Standard material for the placeholder drake.</summary>
    private static Material MakeStandard(string name, Color color, float glossiness)
    {
        var mat = new Material(Shader.Find("Standard")) { name = name };
        mat.color = color;
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Glossiness", glossiness);
        return mat;
    }

    /// <summary>
    /// One part of the placeholder drake: a primitive scaled from its real
    /// mesh bounds to exactly the requested size, collider removed,
    /// parented under the drake model at the given local position.
    /// </summary>
    private static GameObject AddDrakePart(Transform parent, PrimitiveType type, string name,
        Vector3 localPos, Vector3 size, Material mat)
    {
        return AddDrakePart(parent, type, name, localPos, size, mat, Vector3.zero);
    }

    private static GameObject AddDrakePart(Transform parent, PrimitiveType type, string name,
        Vector3 localPos, Vector3 size, Material mat, Vector3 euler)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        var collider = part.GetComponent<Collider>();
        if (collider != null)
        {
            Object.DestroyImmediate(collider);
        }
        var bounds = part.GetComponent<MeshFilter>().sharedMesh.bounds;
        part.transform.localScale = new Vector3(
            size.x / bounds.size.x,
            size.y / bounds.size.y,
            size.z / bounds.size.z);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = Quaternion.Euler(euler);
        part.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return part;
    }

    /// <summary>
    /// A 10x10 Plane primitive rotated to face the camera (-Z), collider removed.
    /// The texture spans the whole plane exactly once (UV 0..1, Clamp wrap).
    /// </summary>
    private static GameObject MakeCloudPlane(string name, Material mat, Scene scene)
    {
        var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = name;
        var collider = plane.GetComponent<MeshCollider>();
        if (collider != null)
        {
            Object.DestroyImmediate(collider);
        }
        // Plane's normal is +Y; rotating -90 about X turns it to face -Z.
        plane.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        plane.GetComponent<MeshRenderer>().sharedMaterial = mat;
        SceneManager.MoveGameObjectToScene(plane, scene);
        return plane;
    }

    /// <summary>Non-repeating background: force Clamp wrap on the importer.</summary>
    private static void ConfigureTextureImporter(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning("BuildGameBoardScene: no importer for " + path);
            return;
        }
        if (importer.wrapMode != TextureWrapMode.Clamp)
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            Debug.Log("BuildGameBoardScene: set Wrap=Clamp on " + path);
        }
    }
}
