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
        cam.backgroundColor = new Color(0.60f, 0.68f, 0.80f);
        cam.fieldOfView = 38f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 220f;
        // Closer and a touch lower than the first build, so the board
        // fills the frame the way it does in the web version's board
        // render (Tyler's phone screenshot, 2026-11-27, showed the board
        // small with a band of bare clear-colour under the clouds).
        camGo.transform.position = new Vector3(0f, 6.4f, -10.4f);
        camGo.transform.LookAt(new Vector3(0f, -0.3f, 0.2f));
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
        spaceMat.renderQueue = 3000;
        // Soft drop shadow under each space, like the pucks cast in the
        // web version's board render — a flat radial-gradient ellipse,
        // so the spaces still read flat but sit ON the board.
        var spaceShadowMat = new Material(Shader.Find("Unlit/Transparent"))
        {
            name = "LandingSpaceShadowMat",
            mainTexture = MakeSoftShadowTexture()
        };
        spaceShadowMat.renderQueue = 2999;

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

            // Soft shadow: a slightly larger gradient plane just under
            // the disc, offset a hair toward the camera-left, matching
            // the shadow the pucks cast in the web board render.
            var spaceShadow = GameObject.CreatePrimitive(PrimitiveType.Plane);
            spaceShadow.name = "LandingSpace_" + (i + 1) + "_Shadow";
            var spaceShadowCollider = spaceShadow.GetComponent<MeshCollider>();
            if (spaceShadowCollider != null)
            {
                Object.DestroyImmediate(spaceShadowCollider);
            }
            spaceShadow.transform.SetParent(group.transform, false);
            spaceShadow.transform.localPosition = new Vector3(-0.05f, 0.006f, 0.09f);
            spaceShadow.transform.localScale = new Vector3(0.135f, 1f, 0.135f);
            spaceShadow.GetComponent<MeshRenderer>().sharedMaterial = spaceShadowMat;
            SceneManager.MoveGameObjectToScene(group, scene);
        }

        // --- The drake: the player character, standing on the front-left
        // landing space (LandingSpace_1). Paper Mario style: the real
        // character is the flat DrakeSprite plane further below, carrying
        // the sliced pixel-art views. The primitive-built mallard here —
        // grey ellipsoid body, chestnut breast, green head, yellow bill,
        // white neck ring, orange feet, built facing -z (toward the
        // camera) — is kept as a fallback and left INACTIVE. ---
        var drakeStart = spacePositions[0]; // front-left space (near-left, as in the web version)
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
        // stands the same height (~1.15 world units) — and give each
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
            // Plant the feet on the space: the renderer hangs the sprite
            // from its pivot, so lift the plane by the pivot's height.
            // The importer is asked for a bottom pivot, but the committed
            // .meta files can win over that in CI — with a centre pivot
            // the drake rendered half-sunk into the board (seen in the
            // 2026-11-27 verification screenshot). Because each texture's
            // PPU is proportional to its height, this one lift is right
            // for every direction view.
            float pivotLift = southSprite.pivot.y / southSprite.pixelsPerUnit;
            drakeSprite.transform.localPosition = new Vector3(0f, pivotLift, 0f);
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
        drakeController.currentSpaceIndex = 0;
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

        // --- Current-space ring: a flat white ring on the drake's
        // space, as in the web version. DrakeController keeps it under
        // him (and moves it to the target space at hop start). ---
        var spaceRingMat = new Material(Shader.Find("Unlit/Transparent"))
        {
            name = "SpaceRingMat",
            mainTexture = MakeRingTexture()
        };
        spaceRingMat.renderQueue = 3001;
        var ring = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ring.name = "SpaceRing";
        var ringCollider = ring.GetComponent<MeshCollider>();
        if (ringCollider != null)
        {
            Object.DestroyImmediate(ringCollider);
        }
        ring.transform.position = new Vector3(drakeStart.x, 0.02f, drakeStart.y);
        // ~1.5x the disc footprint, with the disc's oval proportions.
        ring.transform.localScale = new Vector3(0.175f, 1f, 0.122f);
        ring.GetComponent<MeshRenderer>().sharedMaterial = spaceRingMat;
        SceneManager.MoveGameObjectToScene(ring, scene);
        drakeController.spaceRing = ring.transform;

        // --- On-screen controls: D-pad + current-space label. ---
        BuildControls(drakeController, scene);

        // --- Clouds background: two large planes, one texture each, no tiling. ---
        var farMat = new Material(Shader.Find("Unlit/Texture"))
        {
            name = "CloudsFarMat",
            mainTexture = farTex,
            color = Color.white
        };
        var farPlane = MakeCloudPlane("CloudsFar", farMat, scene);
        farPlane.transform.position = new Vector3(0f, 0f, 38f);
        farPlane.transform.localScale = new Vector3(11f, 1f, 6f); // 110 x 60 world units

        var nearMat = new Material(Shader.Find("Unlit/Transparent"))
        {
            name = "CloudsNearMat",
            mainTexture = nearTex,
            color = new Color(1.0f, 0.99f, 0.97f)
        };
        var nearPlane = MakeCloudPlane("CloudsNear", nearMat, scene);
        // Oversized on purpose: on wide phone aspects the first build's
        // planes ran out below the board, leaving a flat band of camera
        // clear colour across the bottom of the screen.
        nearPlane.transform.position = new Vector3(0f, -10f, 22f);
        nearPlane.transform.localScale = new Vector3(9f, 1f, 3f); // 90 x 30 world units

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
        // Web palette (board.png / CSS vars): --puck #d84a45, --puck-dark
        // #b23330, with a lighter salmon top face.
        var outline = new Color(0.55f, 0.10f, 0.09f, 0.95f);
        var lip = new Color(0.70f, 0.20f, 0.19f, 0.95f);
        var main = new Color(0.85f, 0.29f, 0.27f, 0.97f);
        var centre = new Color(0.95f, 0.52f, 0.47f, 0.97f);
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

        // Status chips, top-left (web version): a cream pill with a red
        // dot + the space name, then a second pill with the facing text.
        // DrakeController rewrites both whenever the drake arrives/turns.
        var rounded = MakeRoundedRectSprite();
        var circle = MakeCircleSprite();
        var chipBg = new Color(0.957f, 0.945f, 0.910f, 0.92f);
        var ink = new Color(0.17f, 0.20f, 0.25f);
        var inkSoft = new Color(0.35f, 0.40f, 0.46f);
        var puckRed = new Color(0.85f, 0.29f, 0.27f);

        var spaceChip = MakeChip(safe.transform, rounded,
            new Vector2(18f, -16f), new Vector2(350f, 58f), chipBg);
        var dotGo = new GameObject("Dot", typeof(RectTransform));
        dotGo.transform.SetParent(spaceChip.transform, false);
        var dotRect = dotGo.GetComponent<RectTransform>();
        dotRect.anchorMin = new Vector2(0f, 0.5f);
        dotRect.anchorMax = new Vector2(0f, 0.5f);
        dotRect.pivot = new Vector2(0f, 0.5f);
        dotRect.anchoredPosition = new Vector2(18f, 0f);
        dotRect.sizeDelta = new Vector2(18f, 18f);
        var dot = dotGo.AddComponent<Image>();
        dot.sprite = circle;
        dot.color = puckRed;
        dot.raycastTarget = false;
        var spaceText = MakeChipText(spaceChip.transform, font, 30, ink, 48f);
        spaceText.text = "Front-left space";
        drake.spaceLabel = spaceText;

        var facingChip = MakeChip(safe.transform, rounded,
            new Vector2(380f, -16f), new Vector2(280f, 58f), chipBg);
        var facingText = MakeChipText(facingChip.transform, font, 28, inkSoft, 22f);
        facingText.text = "Facing south";
        drake.facingLabel = facingText;

        // Caption above the pad (web version: "MOVE THE DRAKE").
        var captionGo = new GameObject("DPadCaption", typeof(RectTransform));
        captionGo.transform.SetParent(safe.transform, false);
        var captionRect = captionGo.GetComponent<RectTransform>();
        captionRect.anchorMin = new Vector2(1f, 0f);
        captionRect.anchorMax = new Vector2(1f, 0f);
        captionRect.pivot = new Vector2(1f, 0f);
        captionRect.anchoredPosition = new Vector2(-36f, 388f);
        captionRect.sizeDelta = new Vector2(336f, 34f);
        var caption = captionGo.AddComponent<Text>();
        caption.font = font;
        caption.fontSize = 24;
        caption.fontStyle = FontStyle.Bold;
        caption.alignment = TextAnchor.MiddleCenter;
        caption.color = new Color(0.30f, 0.36f, 0.44f);
        caption.text = "MOVE THE DRAKE";
        caption.raycastTarget = false;
        var captionOutline = captionGo.AddComponent<Outline>();
        captionOutline.effectColor = new Color(1f, 1f, 1f, 0.55f);
        captionOutline.effectDistance = new Vector2(1.5f, -1.5f);

        // D-pad: 3x3 grid of chunky cream buttons (web version),
        // bottom-right but pulled in from the corner — the first build's
        // small dark pad sat in the extreme corner, where phone edge
        // touch rejection and thumb drift made presses unreliable.
        var padGo = new GameObject("DPad", typeof(RectTransform));
        padGo.transform.SetParent(safe.transform, false);
        var padRect = padGo.GetComponent<RectTransform>();
        padRect.anchorMin = new Vector2(1f, 0f);
        padRect.anchorMax = new Vector2(1f, 0f);
        padRect.pivot = new Vector2(1f, 0f);
        padRect.anchoredPosition = new Vector2(-36f, 36f);
        padRect.sizeDelta = new Vector2(336f, 336f);
        var grid = padGo.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(104f, 104f);
        grid.spacing = new Vector2(8f, 8f);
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
        var pollerEntries = new List<DPadTouchPoller.Entry>();
        foreach (var spec in buttons)
        {
            string btnName = "DPadButton_" + (spec.Center ? "Center" : spec.Dir.ToString());
            var btnGo = new GameObject(btnName, typeof(RectTransform));
            btnGo.transform.SetParent(padGo.transform, false);
            var img = btnGo.AddComponent<Image>();
            img.sprite = spec.Center ? circle : rounded;
            img.type = spec.Center ? Image.Type.Simple : Image.Type.Sliced;
            img.color = spec.Center
                ? new Color(0.957f, 0.945f, 0.910f, 1f)
                : new Color(0.992f, 0.988f, 0.973f, 1f);
            var btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = img;
            // DPadButton drives the pressed colours itself (web parity:
            // red background, white glyph while pressed).
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(btnGo.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            var txt = textGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = spec.Center ? 36 : 46;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = spec.Center ? puckRed : new Color(0.22f, 0.26f, 0.31f);
            txt.text = spec.Glyph;
            txt.raycastTarget = false;

            var pad = btnGo.AddComponent<DPadButton>();
            pad.drake = drake;
            pad.direction = spec.Dir;
            pad.hopInPlace = spec.Center;

            pollerEntries.Add(new DPadTouchPoller.Entry
            {
                rect = btnGo.GetComponent<RectTransform>(),
                button = pad
            });
        }

        // Raw-touch fallback for the pad (see DPadTouchPoller): works
        // even if the EventSystem chain misbehaves on a device.
        var pollerGo = new GameObject("DPadTouchPoller");
        pollerGo.transform.SetParent(canvasGo.transform, false);
        var poller = pollerGo.AddComponent<DPadTouchPoller>();
        poller.entries = pollerEntries.ToArray();
    }

    /// <summary>A cream pill (status chip) anchored to the top-left.</summary>
    private static GameObject MakeChip(Transform parent, Sprite sprite,
        Vector2 anchoredPos, Vector2 size, Color bg)
    {
        var go = new GameObject("Chip", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Sliced;
        img.color = bg;
        return go;
    }

    /// <summary>Left-aligned text filling a chip, inset by leftPad.</summary>
    private static Text MakeChipText(Transform parent, Font font, int fontSize,
        Color color, float leftPad)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(leftPad, 0f);
        rect.offsetMax = new Vector2(-10f, 0f);
        var txt = go.AddComponent<Text>();
        txt.font = font;
        txt.fontSize = fontSize;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = color;
        txt.raycastTarget = false;
        return txt;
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

    /// <summary>Saves a procedurally drawn texture as a PNG asset and reloads it.</summary>
    private static Texture2D SavePngAsset(Texture2D tex, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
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
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Soft radial shadow gradient (black, alpha fading out).</summary>
    private static Texture2D MakeSoftShadowTexture()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - c) / c;
                float dy = (y - c) / c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * 0.34f;
                tex.SetPixel(x, y, new Color(0.05f, 0.07f, 0.10f, a));
            }
        }
        tex.Apply();
        return SavePngAsset(tex, "Assets/Textures/soft_shadow.png");
    }

    /// <summary>
    /// The web version's current-space ring: a soft white ring with a
    /// faint red outer glow and a whisper of white wash inside.
    /// </summary>
    private static Texture2D MakeRingTexture()
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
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
                    col = new Color(0f, 0f, 0f, 0f);
                }
                else if (d > 0.93f)
                {
                    // Outer glow: puck red fading out.
                    float a = (1f - d) / 0.07f * 0.40f;
                    col = new Color(0.85f, 0.29f, 0.27f, a);
                }
                else if (d > 0.80f)
                {
                    // The white ring band, soft on both edges.
                    float t = (d - 0.80f) / 0.13f;
                    float a = Mathf.Sin(t * Mathf.PI) * 0.35f + 0.55f;
                    col = new Color(1f, 1f, 1f, a);
                }
                else
                {
                    col = new Color(1f, 1f, 1f, 0.08f);
                }
                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply();
        return SavePngAsset(tex, "Assets/Textures/space_ring.png");
    }

    /// <summary>
    /// A white rounded-rectangle sprite asset (9-sliced) for the web
    /// version's cream UI chips and D-pad buttons. Tint via Image.color.
    /// </summary>
    private static Sprite MakeRoundedRectSprite()
    {
        const string path = "Assets/Textures/ui_rounded.png";
        const int size = 96;
        const float radius = 30f;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x, radius, size - 1 - radius);
                float cy = Mathf.Clamp(y, radius, size - 1 - radius);
                float dx = x - cx;
                float dy = y - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius - d + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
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
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = new Vector4(32f, 32f, 32f, 32f);
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>A white filled-circle sprite asset (soft edge), for the
    /// D-pad centre button and the status chip's red dot. Tint via Image.color.</summary>
    private static Sprite MakeCircleSprite()
    {
        const string path = "Assets/Textures/ui_circle.png";
        const int size = 96;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(c - d + 1f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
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
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>
    /// Loads the 8 sliced drake direction views from
    /// Assets/Sprites/directions/ as Sprite assets, indexed by
    /// (int)DrakeController.Direction (enum order N, NE, E, SE, S, SW,
    /// W, NW). Each texture's importer is set to Sprite (Single) with a
    /// bottom-centre pivot (feet planted) and Point filtering (crisp
    /// pixel art); pixels-per-unit is set per texture so every view
    /// stands ~1.15 world units tall despite the views' differing pixel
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
            float ppu = tex.height / 1.15f;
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
