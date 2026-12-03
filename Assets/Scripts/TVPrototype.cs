using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

/// <summary>
/// TV Static prototype v2 (Tyler, Dec 3 2026).
///
/// A TV in the center of a portrait phone screen showing heavy animated
/// static. Three big buttons in a row under the TV:
///   POWER  (left)   - turns the TV off (black screen + red standby dot) and
///                     back on; powering on returns to static. While off the
///                     other two buttons are disabled.
///   STATIC (middle) - jumps straight to the animated static from any image.
///   IMAGE  (right)  - cycles to the next image in the catalogue after a
///                     short ~0.35s static burst.
///
/// The catalogue is the five built-in procedural channels (color bars,
/// sunset, ocean, night city, green field) PLUS any .jpg/.jpeg/.png files
/// the user drops into the public Pictures/TVStatic folder on the phone.
/// The folder is scanned fresh on every app launch (after a runtime media
/// permission request), so new images appear without rebuilding the APK.
/// User images are cover-cropped to the TV's 16:9 screen via uvRect (no
/// distortion, edges trimmed).
///
/// v2 input hardening (v1's single button was unreliable on Tyler's phone):
/// every decorative graphic has raycastTarget = false so only the three
/// buttons can receive touches, the buttons are large targets with
/// color-tint pressed states plus a press-scale effect, and the static
/// fill uses a cheap xorshift PRNG instead of per-pixel Random.Range so
/// the main thread stays responsive and quick taps are not dropped.
/// Everything is built in code; no scene authoring, no external assets.
/// </summary>
public class TVPrototype : MonoBehaviour
{
    private const int StaticW = 256;
    private const int StaticH = 144;
    private const int ChanW = 512;
    private const int ChanH = 288;
    private const float ScreenAspect = 16f / 9f;
    private const int MaxUserImages = 40;

    private class ChannelEntry
    {
        public Texture2D tex;   // null for the animated-static entry (index 0)
        public string name;
    }

    private RawImage screenImage;
    private Text channelLabel;
    private Image standbyDot;
    private Button staticButton;
    private Button imageButton;

    private Texture2D staticTex;
    private Color32[] staticPixels;
    private Texture2D blackTex;
    private uint rngState = 0x9E3779B9u;

    private readonly List<ChannelEntry> catalogue = new List<ChannelEntry>();
    private int channel = 0;          // index into catalogue; 0 = animated static
    private bool powerOn = true;
    private float burst = 0f;         // >0 while a channel-change static burst plays
    private int pendingChannel = 0;
    private float rollOffset = 0f;

    private IEnumerator Start()
    {
        Screen.orientation = ScreenOrientation.Portrait;
        BuildStaticTexture();
        BuildChannelTextures();
        BuildUI();
        ShowStatic();
#if UNITY_ANDROID && !UNITY_EDITOR
        yield return RequestPermissionAndScan();
#else
        yield return null;
#endif
    }

    // ---------------------------------------------------------------- UI build
    private void BuildUI()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        var canvasGo = new GameObject("TVCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // Dark room background (never raycasts).
        var bg = MakePanel(canvasGo.transform, "Background", new Color(0.04f, 0.04f, 0.07f, 1f));
        Stretch(bg.rectTransform, 0f, 0f, 1f, 1f);

        // TV frame: centered, ~88% of width, around the vertical middle.
        var framePanel = MakePanel(canvasGo.transform, "TVFrame", new Color(0.10f, 0.10f, 0.12f, 1f));
        var frt = framePanel.rectTransform;
        frt.anchorMin = new Vector2(0.06f, 0.44f);
        frt.anchorMax = new Vector2(0.94f, 0.44f + 0.88f * (1080f / 1920f) * (9f / 16f) + 0.035f);
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;

        // Screen inside the frame (small inset = bezel). raycastTarget is
        // false so the screen can NEVER swallow a touch meant for a button.
        var screenGo = new GameObject("TVScreen");
        screenGo.transform.SetParent(framePanel.transform, false);
        screenImage = screenGo.AddComponent<RawImage>();
        screenImage.raycastTarget = false;
        var srt = screenImage.rectTransform;
        srt.anchorMin = new Vector2(0.035f, 0.06f);
        srt.anchorMax = new Vector2(0.965f, 0.94f);
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;

        // Channel label in the top-left corner of the screen.
        channelLabel = MakeText(screenGo.transform, "ChannelLabel", "", 34, TextAnchor.UpperLeft,
            new Color(1f, 1f, 1f, 0.95f));
        var lrt = channelLabel.rectTransform;
        lrt.anchorMin = new Vector2(0.02f, 0.86f);
        lrt.anchorMax = new Vector2(0.70f, 0.99f);
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        channelLabel.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);

        // Standby dot in the bottom-right corner of the screen; only visible
        // while the TV is off.
        var dotGo = new GameObject("StandbyDot");
        dotGo.transform.SetParent(screenGo.transform, false);
        standbyDot = dotGo.AddComponent<Image>();
        standbyDot.sprite = MakeCircleSprite();
        standbyDot.color = new Color(0.92f, 0.12f, 0.10f, 1f);
        standbyDot.raycastTarget = false;
        var drt = standbyDot.rectTransform;
        drt.anchorMin = new Vector2(0.945f, 0.025f);
        drt.anchorMax = new Vector2(0.988f, 0.105f);
        drt.offsetMin = Vector2.zero;
        drt.offsetMax = Vector2.zero;
        dotGo.SetActive(false);

        // Small stand under the TV.
        var stand = MakePanel(canvasGo.transform, "TVStand", new Color(0.08f, 0.08f, 0.10f, 1f));
        var strt = stand.rectTransform;
        strt.anchorMin = new Vector2(0.38f, 0.415f);
        strt.anchorMax = new Vector2(0.62f, 0.44f);
        strt.offsetMin = Vector2.zero;
        strt.offsetMax = Vector2.zero;

        // Three big buttons in a row directly below the TV.
        MakeButton(canvasGo.transform, "PowerButton", "POWER", new Color(0.85f, 0.20f, 0.16f, 1f),
            0.06f, 0.34f, OnPower);
        staticButton = MakeButton(canvasGo.transform, "StaticButton", "STATIC", new Color(0.30f, 0.38f, 0.52f, 1f),
            0.36f, 0.64f, OnStatic);
        imageButton = MakeButton(canvasGo.transform, "ImageButton", "IMAGE", new Color(0.15f, 0.55f, 0.40f, 1f),
            0.66f, 0.94f, OnImage);

        // Discreet hint line under the buttons.
        var hint = MakeText(canvasGo.transform, "Hint",
            "Add your own images: put them in Pictures/TVStatic and reopen the app", 30,
            TextAnchor.MiddleCenter, new Color(0.55f, 0.55f, 0.62f, 1f));
        var hrt = hint.rectTransform;
        hrt.anchorMin = new Vector2(0.08f, 0.222f);
        hrt.anchorMax = new Vector2(0.92f, 0.282f);
        hrt.offsetMin = Vector2.zero;
        hrt.offsetMax = Vector2.zero;
    }

    private Button MakeButton(Transform parent, string name, string label, Color color,
        float x0, float x1, UnityAction onClick)
    {
        var btnGo = new GameObject(name);
        btnGo.transform.SetParent(parent, false);
        var btnImg = btnGo.AddComponent<Image>();
        btnImg.color = color;
        var brt = btnGo.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(x0, 0.298f);
        brt.anchorMax = new Vector2(x1, 0.393f);
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;

        var button = btnGo.AddComponent<Button>();
        button.targetGraphic = btnImg;
        button.transition = Button.Transition.ColorTint;
        var cb = button.colors;
        cb.normalColor = color;
        cb.highlightedColor = Color.Lerp(color, Color.white, 0.15f);
        cb.pressedColor = Color.Lerp(color, Color.black, 0.35f);
        cb.selectedColor = color;
        cb.disabledColor = new Color(0.32f, 0.32f, 0.36f, 1f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.05f;
        button.colors = cb;
        button.onClick.AddListener(onClick);
        btnGo.AddComponent<PressScale>();

        var btnText = MakeText(btnGo.transform, "ButtonLabel", label, 46, TextAnchor.MiddleCenter,
            Color.white);
        btnText.fontStyle = FontStyle.Bold;
        Stretch(btnText.rectTransform, 0f, 0f, 1f, 1f);
        return button;
    }

    private Image MakePanel(Transform parent, string name, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;   // decoration only; buttons are the only touch targets
        return img;
    }

    private Text MakeText(Transform parent, string name, string content, int size, TextAnchor anchor, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.raycastTarget = false;     // labels never block touches
        return t;
    }

    private static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private Sprite MakeCircleSprite()
    {
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        float c = (s - 1) * 0.5f;
        float r = s * 0.5f - 1f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x - c, dy = y - c;
                bool inside = dx * dx + dy * dy <= r * r;
                px[y * s + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
    }

    // ------------------------------------------------------------- static noise
    private void BuildStaticTexture()
    {
        staticTex = new Texture2D(StaticW, StaticH, TextureFormat.RGB24, false);
        staticTex.filterMode = FilterMode.Point;
        staticTex.wrapMode = TextureWrapMode.Clamp;
        staticPixels = new Color32[StaticW * StaticH];

        blackTex = new Texture2D(1, 1, TextureFormat.RGB24, false);
        blackTex.SetPixel(0, 0, Color.black);
        blackTex.Apply();
    }

    private uint NextRandom()
    {
        // xorshift32: same white-noise look as Random.Range snow, but cheap
        // enough per pixel that the main thread stays free for touch input.
        uint x = rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        rngState = x;
        return x;
    }

    private void UpdateStaticTexture()
    {
        // Occasional horizontal roll bar drifting down the screen.
        rollOffset += 90f * Time.deltaTime;
        if (rollOffset > StaticH) rollOffset -= StaticH;
        int rollY = (int)rollOffset;

        for (int y = 0; y < StaticH; y++)
        {
            int rollBoost = 0;
            int dy = Mathf.Abs(y - rollY);
            if (dy < 6) rollBoost = (6 - dy) * 14;
            int rowBase = y * StaticW;
            for (int x = 0; x < StaticW; x++)
            {
                int v = (int)(NextRandom() >> 24);
                // Slight per-pixel flicker, as in v1 (gain 0.82x..1.12x).
                int gainPct = 82 + (int)(NextRandom() % 31u);
                v = Mathf.Clamp(v * gainPct / 100 + rollBoost, 0, 255);
                byte b = (byte)v;
                staticPixels[rowBase + x] = new Color32(b, b, b, 255);
            }
        }
        staticTex.SetPixels32(staticPixels);
        staticTex.Apply(false);
    }

    // ---------------------------------------------------------------- channels
    private void BuildChannelTextures()
    {
        catalogue.Clear();
        catalogue.Add(new ChannelEntry { tex = null, name = "STATIC" });
        catalogue.Add(new ChannelEntry { tex = MakeColorBars(), name = "COLOR BARS" });
        catalogue.Add(new ChannelEntry { tex = MakeSunset(), name = "SUNSET" });
        catalogue.Add(new ChannelEntry { tex = MakeOcean(), name = "OCEAN" });
        catalogue.Add(new ChannelEntry { tex = MakeNightCity(), name = "NIGHT CITY" });
        catalogue.Add(new ChannelEntry { tex = MakeGreenField(), name = "GREEN FIELD" });
    }

    private Texture2D NewChannelTex()
    {
        var tex = new Texture2D(ChanW, ChanH, TextureFormat.RGB24, false);
        tex.filterMode = FilterMode.Bilinear;
        return tex;
    }

    private static void SetPx(Color32[] px, int x, int y, Color c)
    {
        if (x < 0 || x >= ChanW || y < 0 || y >= ChanH) return;
        px[y * ChanW + x] = c;
    }

    private static void FillGradient(Color32[] px, Color top, Color bottom)
    {
        for (int y = 0; y < ChanH; y++)
        {
            Color c = Color.Lerp(bottom, top, (float)y / (ChanH - 1));
            for (int x = 0; x < ChanW; x++) px[y * ChanW + x] = c;
        }
    }

    private static void DrawDisc(Color32[] px, int cx, int cy, int r, Color c)
    {
        for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) SetPx(px, x, y, c);
    }

    private static void DrawRect(Color32[] px, int x0, int y0, int w, int h, Color c)
    {
        for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++) SetPx(px, x, y, c);
    }

    private Texture2D MakeColorBars()
    {
        var tex = NewChannelTex();
        var px = new Color32[ChanW * ChanH];
        Color[] bars = {
            new Color(0.75f,0.75f,0.75f), new Color(0.75f,0.75f,0f), new Color(0f,0.75f,0.75f),
            new Color(0f,0.75f,0f), new Color(0.75f,0f,0.75f), new Color(0.75f,0f,0f), new Color(0f,0f,0.75f)
        };
        int bw = ChanW / bars.Length;
        for (int y = 0; y < ChanH; y++)
            for (int x = 0; x < ChanW; x++)
            {
                Color c;
                if (y < ChanH / 4)
                {
                    // Bottom strip: dark blue / white / purple / black blocks.
                    int seg = x / (ChanW / 6);
                    c = seg == 1 ? Color.white : seg == 2 ? new Color(0.3f, 0f, 0.5f) : seg == 3 ? Color.black
                        : seg == 4 ? new Color(0.1f, 0.1f, 0.1f) : new Color(0f, 0.1f, 0.3f);
                }
                else c = bars[Mathf.Min(x / bw, bars.Length - 1)];
                px[y * ChanW + x] = c;
            }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private Texture2D MakeSunset()
    {
        var tex = NewChannelTex();
        var px = new Color32[ChanW * ChanH];
        FillGradient(px, new Color(1f, 0.45f, 0.55f), new Color(1f, 0.75f, 0.25f));
        // Sun disc low in the sky (texture y=0 is bottom).
        DrawDisc(px, ChanW / 2, 92, 46, new Color(1f, 0.92f, 0.55f));
        DrawDisc(px, ChanW / 2, 92, 36, new Color(1f, 0.98f, 0.75f));
        // Mountain silhouettes.
        for (int x = 0; x < ChanW; x++)
        {
            int h1 = 58 + (int)(34f * Mathf.Sin(x * 0.021f) + 20f * Mathf.Sin(x * 0.008f + 2f));
            int h2 = 34 + (int)(20f * Mathf.Sin(x * 0.03f + 5f));
            for (int y = 0; y < h1; y++) SetPx(px, x, y, new Color(0.30f, 0.12f, 0.28f));
            for (int y = 0; y < h2; y++) SetPx(px, x, y, new Color(0.16f, 0.06f, 0.18f));
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private Texture2D MakeOcean()
    {
        var tex = NewChannelTex();
        var px = new Color32[ChanW * ChanH];
        // Sky on top third, sea below.
        for (int y = 0; y < ChanH; y++)
            for (int x = 0; x < ChanW; x++)
            {
                Color c;
                if (y > ChanH * 2 / 3)
                    c = Color.Lerp(new Color(0.65f, 0.85f, 1f), new Color(0.95f, 0.90f, 0.75f), (float)(y - ChanH * 2 / 3) / (ChanH / 3));
                else
                    c = Color.Lerp(new Color(0.02f, 0.20f, 0.45f), new Color(0.10f, 0.45f, 0.70f), (float)y / (ChanH * 2 / 3));
                px[y * ChanW + x] = c;
            }
        // Sun + reflection path.
        DrawDisc(px, 380, 232, 26, new Color(1f, 0.95f, 0.65f));
        for (int y = 30; y < ChanH * 2 / 3; y++)
        {
            int w = 8 + (ChanH * 2 / 3 - y) / 6;
            int cx = 380 + (int)(6f * Mathf.Sin(y * 0.35f));
            for (int x = cx - w; x < cx + w; x++)
                if (UnityEngine.Random.value < 0.75f) SetPx(px, x, y, new Color(1f, 0.9f, 0.6f));
        }
        // Wavy foam lines + sandy shore at the very bottom.
        for (int x = 0; x < ChanW; x++)
        {
            int shore = 16 + (int)(5f * Mathf.Sin(x * 0.05f));
            for (int y = 0; y < shore; y++) SetPx(px, x, y, new Color(0.93f, 0.85f, 0.62f));
            for (int k = 0; k < 3; k++)
            {
                int wy = 34 + k * 34 + (int)(4f * Mathf.Sin(x * 0.06f + k * 1.7f));
                SetPx(px, x, wy, new Color(0.9f, 0.97f, 1f));
                SetPx(px, x, wy + 1, new Color(0.9f, 0.97f, 1f));
            }
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private Texture2D MakeNightCity()
    {
        var tex = NewChannelTex();
        var px = new Color32[ChanW * ChanH];
        FillGradient(px, new Color(0.02f, 0.03f, 0.12f), new Color(0.10f, 0.12f, 0.30f));
        // Stars + moon.
        var rng = new System.Random(42);
        for (int i = 0; i < 160; i++) SetPx(px, rng.Next(ChanW), rng.Next(ChanH / 2, ChanH), Color.white);
        DrawDisc(px, 70, 238, 22, new Color(0.95f, 0.95f, 0.88f));
        DrawDisc(px, 80, 244, 19, new Color(0.10f, 0.12f, 0.30f)); // crescent shadow
        // Skyline: deterministic buildings with lit windows.
        int x = 0;
        while (x < ChanW)
        {
            int bw = 26 + rng.Next(30);
            int bh = 60 + rng.Next(130);
            Color building = new Color(0.03f, 0.03f, 0.06f);
            DrawRect(px, x, 0, bw, bh, building);
            for (int wy = 8; wy < bh - 8; wy += 12)
                for (int wx = 4; wx < bw - 5; wx += 9)
                    if (rng.NextDouble() < 0.45)
                        DrawRect(px, x + wx, wy, 5, 7, new Color(1f, 0.85f, 0.45f));
            x += bw + 2;
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private Texture2D MakeGreenField()
    {
        var tex = NewChannelTex();
        var px = new Color32[ChanW * ChanH];
        for (int y = 0; y < ChanH; y++)
            for (int x = 0; x < ChanW; x++)
            {
                Color c;
                if (y > ChanH / 2)
                    c = Color.Lerp(new Color(0.35f, 0.65f, 0.95f), new Color(0.70f, 0.88f, 1f), (float)(y - ChanH / 2) / (ChanH / 2));
                else
                {
                    // Rolling hills: two sine layers of green.
                    int hill = ChanH / 2 - 14 + (int)(16f * Mathf.Sin(x * 0.012f));
                    c = y > hill ? new Color(0.45f, 0.80f, 0.35f) : Color.Lerp(new Color(0.16f, 0.55f, 0.20f), new Color(0.30f, 0.70f, 0.25f), (float)y / (ChanH / 2));
                }
                px[y * ChanW + x] = c;
            }
        // Sun + clouds.
        DrawDisc(px, 440, 248, 24, new Color(1f, 0.96f, 0.65f));
        DrawCloud(px, 90, 242); DrawCloud(px, 250, 262); DrawCloud(px, 370, 226);
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private static void DrawCloud(Color32[] px, int cx, int cy)
    {
        DrawDisc(px, cx, cy, 16, Color.white);
        DrawDisc(px, cx + 18, cy - 3, 13, Color.white);
        DrawDisc(px, cx - 18, cy - 3, 12, Color.white);
        DrawDisc(px, cx + 4, cy + 6, 13, Color.white);
    }

    // ------------------------------------------------------- runtime catalogue
#if UNITY_ANDROID && !UNITY_EDITOR
    private IEnumerator RequestPermissionAndScan()
    {
        // Android 13+ splits media access out of external storage.
        string perm = AndroidSdkInt() >= 33
            ? "android.permission.READ_MEDIA_IMAGES"
            : "android.permission.READ_EXTERNAL_STORAGE";

        if (Permission.HasUserAuthorizedPermission(perm))
        {
            ScanUserImages();
            yield break;
        }

        bool finished = false;
        bool granted = false;
        var callbacks = new PermissionCallbacks();
        callbacks.PermissionGranted += p => { granted = true; finished = true; };
        callbacks.PermissionDenied += p => { finished = true; };
        callbacks.PermissionDeniedAndDontAskAgain += p => { finished = true; };
        Permission.RequestUserPermission(perm, callbacks);

        float waited = 0f;
        while (!finished && waited < 60f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (granted) ScanUserImages();
        else Debug.Log("TVStatic: media permission not granted; built-in channels only.");
    }

    private static int AndroidSdkInt()
    {
        try
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
            {
                return version.GetStatic<int>("SDK_INT");
            }
        }
        catch (Exception e)
        {
            Debug.Log("TVStatic: SDK_INT lookup failed: " + e.Message);
            return 0;
        }
    }

    private static string GetUserFolder()
    {
        try
        {
            using (var env = new AndroidJavaClass("android.os.Environment"))
            using (var dir = env.CallStatic<AndroidJavaObject>("getExternalStoragePublicDirectory", "Pictures"))
            {
                return Path.Combine(dir.Call<string>("getAbsolutePath"), "TVStatic");
            }
        }
        catch (Exception e)
        {
            Debug.Log("TVStatic: Pictures lookup failed (" + e.Message + "); using fallback path.");
            return "/storage/emulated/0/Pictures/TVStatic";
        }
    }

    private void ScanUserImages()
    {
        try
        {
            string folder = GetUserFolder();
            if (!Directory.Exists(folder))
            {
                Debug.Log("TVStatic: no user folder at " + folder);
                return;
            }

            var files = new List<string>();
            foreach (var f in Directory.GetFiles(folder))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".jpg" || ext == ".jpeg" || ext == ".png") files.Add(f);
            }
            files.Sort(StringComparer.OrdinalIgnoreCase);

            int added = 0;
            foreach (var f in files)
            {
                if (added >= MaxUserImages) break;
                try
                {
                    byte[] bytes = File.ReadAllBytes(f);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    tex.wrapMode = TextureWrapMode.Clamp;
                    if (!tex.LoadImage(bytes))
                    {
                        Destroy(tex);
                        continue;
                    }
                    string name = Path.GetFileNameWithoutExtension(f).ToUpperInvariant();
                    if (name.Length > 20) name = name.Substring(0, 20);
                    catalogue.Add(new ChannelEntry { tex = tex, name = name });
                    added++;
                }
                catch (Exception e)
                {
                    Debug.Log("TVStatic: could not load " + f + ": " + e.Message);
                }
            }
            Debug.Log("TVStatic: user images added: " + added + "; catalogue size " + catalogue.Count);
        }
        catch (Exception e)
        {
            // Permission denied or folder unreadable: built-ins still work.
            Debug.Log("TVStatic: user image scan failed: " + e.Message);
        }
    }
#endif

    // ---------------------------------------------------------------- behaviour
    private void OnPower()
    {
        powerOn = !powerOn;
        burst = 0f;
        if (powerOn)
        {
            standbyDot.gameObject.SetActive(false);
            staticButton.interactable = true;
            imageButton.interactable = true;
            ShowStatic();
        }
        else
        {
            screenImage.texture = blackTex;
            screenImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            channelLabel.text = "";
            standbyDot.gameObject.SetActive(true);
            staticButton.interactable = false;
            imageButton.interactable = false;
        }
    }

    private void OnStatic()
    {
        if (!powerOn) return;
        burst = 0f;
        ShowStatic();
    }

    private void OnImage()
    {
        if (!powerOn) return;
        if (catalogue.Count <= 1) return;
        pendingChannel = (channel + 1) % catalogue.Count;
        burst = 0.35f;
    }

    private void ShowStatic()
    {
        channel = 0;
        screenImage.texture = staticTex;
        screenImage.uvRect = new Rect(0f, 0f, 1f, 1f);
        channelLabel.text = "CH --  •  STATIC";
    }

    private void ShowChannel(int index)
    {
        channel = index;
        var entry = catalogue[index];
        screenImage.texture = entry.tex;
        screenImage.uvRect = CoverCropRect(entry.tex);
        channelLabel.text = "CH " + (index + 1) + "  •  " + entry.name;
    }

    /// <summary>
    /// Cover-crop: returns the centered sub-rect of the texture that has the
    /// TV screen's 16:9 aspect, so the image fills the screen with no
    /// distortion and the overflow edges trimmed.
    /// </summary>
    private static Rect CoverCropRect(Texture2D tex)
    {
        float t = (float)tex.width / tex.height;
        if (t > ScreenAspect)
        {
            float w = ScreenAspect / t;
            return new Rect((1f - w) * 0.5f, 0f, w, 1f);
        }
        if (t < ScreenAspect)
        {
            float h = t / ScreenAspect;
            return new Rect(0f, (1f - h) * 0.5f, 1f, h);
        }
        return new Rect(0f, 0f, 1f, 1f);
    }

    private void Update()
    {
        if (!powerOn) return;
        if (burst > 0f)
        {
            burst -= Time.deltaTime;
            UpdateStaticTexture();
            screenImage.texture = staticTex;
            screenImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            if (burst <= 0f)
            {
                if (pendingChannel == 0) ShowStatic();
                else ShowChannel(pendingChannel);
            }
            return;
        }
        if (channel == 0)
        {
            // Heavy animated static: refresh every frame.
            UpdateStaticTexture();
            screenImage.texture = staticTex;
        }
    }
}

/// <summary>
/// Tactile feedback for the TV buttons: scales the button to 93% while a
/// finger is on it, so a registered press is visible immediately.
/// </summary>
public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    private Vector3 baseScale = Vector3.one;

    private void Awake()
    {
        baseScale = transform.localScale;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        transform.localScale = baseScale * 0.93f;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        transform.localScale = baseScale;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        transform.localScale = baseScale;
    }
}
