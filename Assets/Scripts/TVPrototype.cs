using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// TV Static prototype (Tyler, Dec 2 2026): a TV in the center of a portrait
/// phone screen showing heavy animated static. One button directly below the
/// TV ("CHANGE CHANNEL") swaps the TV to a different procedurally drawn
/// channel image after a short static burst, cycling:
/// static -> color bars -> sunset -> ocean -> night city -> green field ->
/// back to static. Everything is built in code; no scene authoring, no
/// external assets.
/// </summary>
public class TVPrototype : MonoBehaviour
{
    private const int StaticW = 256;
    private const int StaticH = 144;
    private const int ChanW = 512;
    private const int ChanH = 288;

    private RawImage screenImage;
    private Text channelLabel;
    private Texture2D staticTex;
    private Color32[] staticPixels;
    private Texture2D[] channelTex;   // index 1..5 (0 = static, no texture)
    private string[] channelNames = { "STATIC", "COLOR BARS", "SUNSET", "OCEAN", "NIGHT CITY", "GREEN FIELD" };
    private int channel = 0;          // 0 = full static
    private float burst = 0f;         // >0 while a channel-change static burst plays
    private int pendingChannel = 0;
    private int frame = 0;
    private float rollOffset = 0f;

    private void Start()
    {
        Screen.orientation = ScreenOrientation.Portrait;
        BuildUI();
        BuildStaticTexture();
        BuildChannelTextures();
        ShowStatic();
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

        // Dark room background.
        var bg = MakePanel(canvasGo.transform, "Background", new Color(0.04f, 0.04f, 0.07f, 1f));
        Stretch(bg.rectTransform, 0f, 0f, 1f, 1f);

        // TV frame: centered, ~88% of width, around the vertical middle.
        var framePanel = MakePanel(canvasGo.transform, "TVFrame", new Color(0.10f, 0.10f, 0.12f, 1f));
        var frt = framePanel.rectTransform;
        frt.anchorMin = new Vector2(0.06f, 0.44f);
        frt.anchorMax = new Vector2(0.94f, 0.44f + 0.88f * (1080f / 1920f) * (9f / 16f) + 0.035f);
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;

        // Screen inside the frame (small inset = bezel).
        var screenGo = new GameObject("TVScreen");
        screenGo.transform.SetParent(framePanel.transform, false);
        screenImage = screenGo.AddComponent<RawImage>();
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

        // Small stand under the TV.
        var stand = MakePanel(canvasGo.transform, "TVStand", new Color(0.08f, 0.08f, 0.10f, 1f));
        var strt = stand.rectTransform;
        strt.anchorMin = new Vector2(0.38f, 0.415f);
        strt.anchorMax = new Vector2(0.62f, 0.44f);
        strt.offsetMin = Vector2.zero;
        strt.offsetMax = Vector2.zero;

        // The one button, directly below the TV.
        var btnGo = new GameObject("ChangeChannelButton");
        btnGo.transform.SetParent(canvasGo.transform, false);
        var btnImg = btnGo.AddComponent<Image>();
        btnImg.color = new Color(0.85f, 0.20f, 0.16f, 1f);
        var brt = btnGo.GetComponent<RectTransform>();
        brt.anchorMin = new Vector2(0.15f, 0.315f);
        brt.anchorMax = new Vector2(0.85f, 0.395f);
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        var button = btnGo.AddComponent<Button>();
        button.targetGraphic = btnImg;
        button.onClick.AddListener(OnChangeChannel);

        var btnText = MakeText(btnGo.transform, "ButtonLabel", "CHANGE CHANNEL", 52, TextAnchor.MiddleCenter,
            Color.white);
        Stretch(btnText.rectTransform, 0f, 0f, 1f, 1f);

        // Hint line under the button.
        var hint = MakeText(canvasGo.transform, "Hint", "Tap the button to change the channel", 32,
            TextAnchor.MiddleCenter, new Color(0.65f, 0.65f, 0.72f, 1f));
        var hrt = hint.rectTransform;
        hrt.anchorMin = new Vector2(0.1f, 0.25f);
        hrt.anchorMax = new Vector2(0.9f, 0.30f);
        hrt.offsetMin = Vector2.zero;
        hrt.offsetMax = Vector2.zero;
    }

    private Image MakePanel(Transform parent, string name, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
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
        return t;
    }

    private static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // ------------------------------------------------------------- static noise
    private void BuildStaticTexture()
    {
        staticTex = new Texture2D(StaticW, StaticH, TextureFormat.RGB24, false);
        staticTex.filterMode = FilterMode.Point;
        staticTex.wrapMode = TextureWrapMode.Clamp;
        staticPixels = new Color32[StaticW * StaticH];
    }

    private void UpdateStaticTexture()
    {
        // Occasional horizontal roll bar drifting down the screen.
        rollOffset += 90f * Time.deltaTime;
        if (rollOffset > StaticH) rollOffset -= StaticH;
        int rollY = (int)rollOffset;

        for (int y = 0; y < StaticH; y++)
        {
            float rollBoost = 0f;
            int dy = Mathf.Abs(y - rollY);
            if (dy < 6) rollBoost = (6 - dy) * 14f;
            for (int x = 0; x < StaticW; x++)
            {
                int v = Random.Range(0, 256);
                // Slight flicker: bias brightness randomly per frame.
                v = Mathf.Clamp((int)(v * Random.Range(0.82f, 1.12f) + rollBoost), 0, 255);
                staticPixels[y * StaticW + x] = new Color32((byte)v, (byte)v, (byte)v, 255);
            }
        }
        staticTex.SetPixels32(staticPixels);
        staticTex.Apply(false);
    }

    // ---------------------------------------------------------------- channels
    private void BuildChannelTextures()
    {
        channelTex = new Texture2D[6];
        channelTex[1] = MakeColorBars();
        channelTex[2] = MakeSunset();
        channelTex[3] = MakeOcean();
        channelTex[4] = MakeNightCity();
        channelTex[5] = MakeGreenField();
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
                if (Random.value < 0.75f) SetPx(px, x, y, new Color(1f, 0.9f, 0.6f));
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
        int b = 0;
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
            b++;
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

    // ---------------------------------------------------------------- behaviour
    private void OnChangeChannel()
    {
        pendingChannel = (channel + 1) % 6;
        burst = 0.35f;
    }

    private void ShowStatic()
    {
        screenImage.texture = staticTex;
        channelLabel.text = "CH --  •  STATIC";
    }

    private void Update()
    {
        frame++;
        if (burst > 0f)
        {
            burst -= Time.deltaTime;
            UpdateStaticTexture();
            screenImage.texture = staticTex;
            if (burst <= 0f)
            {
                channel = pendingChannel;
                if (channel == 0) ShowStatic();
                else
                {
                    screenImage.texture = channelTex[channel];
                    channelLabel.text = "CH " + (channel + 1) + "  •  " + channelNames[channel];
                }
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
