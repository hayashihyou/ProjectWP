using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ミニゲームのイントロ演出(最初のカメラ)を飛ばすための操作と表示。
///
/// シーンに置く必要はない。ゲーム起動時に自動で1つ作られ、シーンをまたいで使い続ける。
/// イントロの間(MinigameInfo.CanSkipIntro)だけ、画面の右上に「スキップ」を出す。
///
///   ・PC        : キーボードの A キー、またはゲームパッドの A ボタン(右上には「A:スキップ」と出る。クリックでも押せる)
///   ・スマホ/タブレット : 右上の「スキップ」ボタンをタッチ
///
/// 押した人の画面だけ、すぐにイントロが飛ぶ(MinigameInfo.SendSkipIntro)。ほかの人の演出はそのまま続く。
/// 参加している全員が押し終わったら、ゲームの進行も早めに次へ進む。
/// 当たり判定は MobileTouchControls と同じく、EventSystem を使わず自分でタッチの位置を見ている。
/// </summary>
public class MinigameIntroSkipUI : MonoBehaviour
{
    // CanvasScaler の基準(1920x1080)での大きさ・位置
    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;
    private static readonly Vector2 ButtonSize = new Vector2(300f, 96f);
    private static readonly Vector2 ButtonOffset = new Vector2(-40f, -40f); // 右上の角から
    private const float HitPadding = 30f; // 見た目より少し広く当たりにする

    private const float FadeSeconds = 0.2f;

    private static MinigameIntroSkipUI instance;

    private RectTransform safeAreaRoot;
    private Rect appliedSafeArea;
    private RectTransform button;
    private CanvasGroup group;
    private TextMeshProUGUI label;

    private bool sent;        // このイントロで、もうスキップを送ったか
    private float pressedUntil;
    private readonly List<Vector2> taps = new List<Vector2>();


    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInstance()
    {
        if (instance != null) return;

        GameObject go = new GameObject("MinigameIntroSkipUI");
        DontDestroyOnLoad(go);
        go.AddComponent<MinigameIntroSkipUI>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        BuildUi();
        SetVisible(false, true);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        // イントロでなくなったら、次のイントロのために戻しておく
        if (MinigameInfo.Phase != MinigamePhase.Intro) sent = false;

        bool show = MinigameInfo.CanSkipIntro && !sent && !GameInputLock.IsLocked;
        SetVisible(show, false);
        if (!show) return;

        ApplySafeArea();
        label.text = TouchInput.IsTouchDevice ? "スキップ" : "A:スキップ";

        if (WasSkipPressed())
        {
            sent = true;
            pressedUntil = Time.unscaledTime + 0.12f;
            MinigameInfo.SendSkipIntro();
        }

        float scale = Time.unscaledTime < pressedUntil ? 0.9f : 1f;
        button.localScale = new Vector3(scale, scale, 1f);
    }

    // スキップが押されたか(A キー / ゲームパッドの A / 画面のボタンをタッチ・クリック)
    private bool WasSkipPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.aKey.wasPressedThisFrame) return true;

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null && gamepad.buttonSouth.wasPressedThisFrame) return true;

        TouchInput.GetTapsThisFrame(taps);
        foreach (Vector2 tap in taps)
        {
            if (IsOnButton(tap)) return true;
        }
        return false;
    }

    private bool IsOnButton(Vector2 screenPosition)
    {
        // Screen Space Overlay なので、カメラは null
        Vector3[] corners = new Vector3[4];
        button.GetWorldCorners(corners);
        float pad = HitPadding * button.lossyScale.x;
        return screenPosition.x >= corners[0].x - pad && screenPosition.x <= corners[2].x + pad
            && screenPosition.y >= corners[0].y - pad && screenPosition.y <= corners[2].y + pad;
    }

    private void SetVisible(bool visible, bool immediate)
    {
        float target = visible ? 1f : 0f;
        group.alpha = immediate ? target : Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / FadeSeconds);
        bool active = group.alpha > 0f;
        if (safeAreaRoot.gameObject.activeSelf != active) safeAreaRoot.gameObject.SetActive(active);
    }

    // ノッチなどで隠れない範囲(セーフエリア)に合わせる
    private void ApplySafeArea()
    {
        Rect area = Screen.safeArea;
        if (area == appliedSafeArea || Screen.width <= 0 || Screen.height <= 0) return;
        appliedSafeArea = area;

        safeAreaRoot.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
        safeAreaRoot.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        safeAreaRoot.offsetMin = Vector2.zero;
        safeAreaRoot.offsetMax = Vector2.zero;
    }


    // ==================== UI を作る ====================

    private void BuildUi()
    {
        GameObject canvasObject = new GameObject("IntroSkipCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 510; // タッチ操作(500)より手前

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.matchWidthOrHeight = 0.5f;

        safeAreaRoot = CreateRect("SafeArea", canvasObject.transform);
        safeAreaRoot.anchorMin = Vector2.zero;
        safeAreaRoot.anchorMax = Vector2.one;
        safeAreaRoot.offsetMin = Vector2.zero;
        safeAreaRoot.offsetMax = Vector2.zero;
        group = safeAreaRoot.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // 右上の角丸ボタン
        button = CreateRect("SkipButton", safeAreaRoot);
        button.anchorMin = button.anchorMax = new Vector2(1f, 1f);
        button.pivot = new Vector2(1f, 1f);
        button.sizeDelta = ButtonSize;
        button.anchoredPosition = ButtonOffset;

        Sprite pill = CreatePillSprite(128, 64);
        Image fill = button.gameObject.AddComponent<Image>();
        fill.sprite = pill;
        fill.type = Image.Type.Sliced;
        fill.color = new Color(0f, 0f, 0f, 0.55f);
        fill.raycastTarget = false;

        RectTransform outline = CreateRect("Outline", button);
        outline.anchorMin = Vector2.zero;
        outline.anchorMax = Vector2.one;
        outline.offsetMin = Vector2.zero;
        outline.offsetMax = Vector2.zero;
        Image outlineImage = outline.gameObject.AddComponent<Image>();
        outlineImage.sprite = CreatePillSprite(128, 64, 4f);
        outlineImage.type = Image.Type.Sliced;
        outlineImage.color = new Color(1f, 1f, 1f, 0.85f);
        outlineImage.raycastTarget = false;

        RectTransform labelRect = CreateRect("Label", button);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
        if (label.font == null) label.font = TMP_Settings.defaultFontAsset;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.fontSize = 44f;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = "スキップ";
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // 角丸(左右が半円)の画像をその場で作る。ring が 0 なら塗りつぶし、0 より大きければその太さの枠
    private static Sprite CreatePillSprite(int width, int height, float ring = 0f)
    {
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        float radius = height * 0.5f;
        Color32[] pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float cx = Mathf.Clamp(px, radius, width - radius);
                float distance = Vector2.Distance(new Vector2(px, py), new Vector2(cx, radius));

                float alpha = Mathf.Clamp01(radius - distance);
                if (ring > 0f) alpha *= Mathf.Clamp01(distance - (radius - ring));
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        Vector4 border = new Vector4(radius, radius, radius, radius);
        return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }
}
