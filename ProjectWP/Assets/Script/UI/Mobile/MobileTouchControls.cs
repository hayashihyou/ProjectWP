using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// スマホ用の画面操作(移動スティックとアクションボタン)。
///
/// シーンに置く必要はない。ゲーム起動時に自動で1つ作られ、シーンをまたいで使い続ける。
/// タッチ端末(TouchInput.IsTouchDevice)で、ミニゲームの遊んでいる間だけ表示される。
///
///   ・止めてジャスト!  : 「ストップ」ボタンだけ(移動なし)
///   ・ぶつけっこ        : 移動スティック + 「なげる」ボタン
///   ・カメラの中心に写れ : 移動スティック + 「パンチ」ボタン
///
/// 押した結果は TouchInput に書き込むだけで、実際の処理は今までどおり
/// PlayerMovement / PlayerMinigameInput / PlayerPunch が行う。
///
/// 当たり判定は EventSystem を使わず、自分でタッチの位置を見ている。
/// (スティックとボタンを同時に触る「マルチタッチ」に確実に対応するため。他のUIのクリックも邪魔しない)
///
/// スティックは画面の左半分のどこを触っても、その位置に出てくる(指を離すと元の位置に戻る)。
/// </summary>
public class MobileTouchControls : MonoBehaviour
{
    private enum ControlMode
    {
        Hidden,        // 表示しない
        StopButton,    // 止めてジャスト!
        MoveAndThrow,  // ぶつけっこ
        MoveAndPunch,  // カメラの中心に写れ!
    }

    // ===== 見た目の大きさ(CanvasScaler の基準 1920x1080 での大きさ) =====
    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;

    private const float StickBaseSize = 300f;   // スティックの土台の直径
    private const float StickKnobSize = 130f;   // スティックのつまみの直径
    private const float StickMaxTravel = 110f;  // つまみが動ける距離
    private const float StickDeadZone = 0.12f;  // これより小さい傾きは 0 にする

    private const float ButtonSizeLarge = 280f;  // ボタンだけのとき(ストップ)
    private const float ButtonSizeNormal = 250f; // スティックと一緒のとき
    private const float ButtonHitScale = 1.25f;   // 見た目より少し広く当たりにする

    // 画面の左下・右下からの位置
    private static readonly Vector2 StickHome = new Vector2(280f, 270f);
    private static readonly Vector2 ButtonHome = new Vector2(-280f, 270f);
    private static readonly Vector2 ButtonAnchor = new Vector2(1f, 0f); // スティックと一緒のとき:右下を基準にする

    // ストップボタン:画面の右端・縦の真ん中を基準にして、少し上に置く
    // (右下だと 4P の机のストップウォッチと重なるため。4P の頭より上、テレビより右の空いている所)
    private static readonly Vector2 LargeButtonAnchor = new Vector2(1f, 0.5f);
    private static readonly Vector2 LargeButtonHome = new Vector2(-210f, 120f);

    private const int MouseTouchId = -100; // エディタでマウスを指の代わりにするときの番号
    private const int NoTouch = int.MinValue;

    private static MobileTouchControls instance;

    private Canvas canvas;
    private RectTransform safeAreaRoot;
    private Rect appliedSafeArea;

    private RectTransform stickBase;
    private RectTransform stickKnob;
    private RectTransform actionButton;
    private Image actionFill;
    private TextMeshProUGUI actionLabel;
    private CanvasGroup buttonGroup;

    private ControlMode mode = ControlMode.Hidden;
    private bool built;

    private int stickTouchId = NoTouch;
    private float buttonPressedUntil;


    // ゲーム起動時に1つだけ作る
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInstance()
    {
        if (instance != null) return;

        GameObject go = new GameObject("MobileTouchControls");
        DontDestroyOnLoad(go);
        go.AddComponent<MobileTouchControls>();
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
        ApplyMode(ControlMode.Hidden);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            TouchInput.SetMove(Vector2.zero);
        }
    }

    private void Update()
    {
        if (!built) return;

        ControlMode newMode = DecideMode();
        if (newMode != mode) ApplyMode(newMode);

        if (mode == ControlMode.Hidden)
        {
            ReleaseStick();
            return;
        }

        ApplySafeArea();
        ProcessPointers();
        UpdateButtonVisual();
    }


    // ==================== 表示の切り替え ====================

    // 今の状況で、どの操作を出すか
    private ControlMode DecideMode()
    {
        if (!TouchInput.IsTouchDevice) return ControlMode.Hidden;
        if (GameInputLock.IsLocked) return ControlMode.Hidden; // 設定画面などを開いている
        if (!MinigameInfo.IsActive || !MinigameInfo.HasLocalPlayer) return ControlMode.Hidden;

        // 準備確認(準備OKボタンを押す間)・イントロ・結果の間は出さない
        switch (MinigameInfo.Phase)
        {
            case MinigamePhase.RoundIntro:
            case MinigamePhase.Countdown:
            case MinigamePhase.Playing:
            case MinigamePhase.RoundEnd:
            case MinigamePhase.RoundReset:
                break;
            default:
                return ControlMode.Hidden;
        }

        switch (MinigameInfo.CurrentType)
        {
            case MinigameType.TometeJust: return ControlMode.StopButton;
            case MinigameType.Butsukekko: return ControlMode.MoveAndThrow;
            case MinigameType.CameraCenter: return ControlMode.MoveAndPunch;
            default: return ControlMode.Hidden;
        }
    }

    private void ApplyMode(ControlMode newMode)
    {
        mode = newMode;
        ReleaseStick();
        buttonPressedUntil = 0f;

        bool visible = newMode != ControlMode.Hidden;
        safeAreaRoot.gameObject.SetActive(visible);
        if (!visible) return;

        bool useStick = newMode != ControlMode.StopButton;
        stickBase.gameObject.SetActive(useStick);

        float size = useStick ? ButtonSizeNormal : ButtonSizeLarge;
        actionButton.sizeDelta = new Vector2(size, size);
        Vector2 anchor = useStick ? ButtonAnchor : LargeButtonAnchor;
        actionButton.anchorMin = actionButton.anchorMax = anchor;
        actionButton.anchoredPosition = useStick ? ButtonHome : LargeButtonHome;

        switch (newMode)
        {
            case ControlMode.StopButton:
                actionLabel.text = "ストップ";
                actionFill.color = new Color(0.93f, 0.27f, 0.27f, 0.9f);
                actionLabel.fontSize = 64f;
                break;
            case ControlMode.MoveAndThrow:
                actionLabel.text = "なげる";
                actionFill.color = new Color(0.22f, 0.52f, 0.95f, 0.9f);
                actionLabel.fontSize = 60f;
                break;
            case ControlMode.MoveAndPunch:
                actionLabel.text = "パンチ";
                actionFill.color = new Color(1f, 0.58f, 0.12f, 0.9f);
                actionLabel.fontSize = 60f;
                break;
        }
    }

    // 押せないとき(まだ始まっていない・もう止めた等)は薄くする
    private void UpdateButtonVisual()
    {
        bool usable = mode == ControlMode.MoveAndPunch || MinigameInfo.CanControl;
        buttonGroup.alpha = usable ? 1f : 0.4f;

        float scale = Time.unscaledTime < buttonPressedUntil ? 0.88f : 1f;
        actionButton.localScale = new Vector3(scale, scale, 1f);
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


    // ==================== タッチの処理 ====================

    private void ProcessPointers()
    {
        bool stickStillHeld = false;

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                int id = touch.touchId.ReadValue();
                if (id == 0) continue; // 使われていない枠

                Vector2 position = touch.position.ReadValue();
                bool began = touch.press.wasPressedThisFrame;
                bool held = touch.press.isPressed;
                HandlePointer(id, position, began, held, ref stickStillHeld);
            }
        }

        // エディタでメニューから表示をオンにしたときは、マウスを指の代わりにする
        if (TouchInput.SimulateWithMouse && Mouse.current != null)
        {
            Mouse mouse = Mouse.current;
            HandlePointer(MouseTouchId, mouse.position.ReadValue(),
                mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed, ref stickStillHeld);
        }

        // スティックを触っていた指が離れたら、元に戻す
        if (stickTouchId != NoTouch && !stickStillHeld) ReleaseStick();
    }

    private void HandlePointer(int id, Vector2 position, bool began, bool held, ref bool stickStillHeld)
    {
        if (began) OnPointerDown(id, position);

        if (stickTouchId == id && held)
        {
            stickStillHeld = true;
            DragStick(position);
        }
    }

    private void OnPointerDown(int id, Vector2 position)
    {
        // ボタンが優先
        if (IsOnActionButton(position))
        {
            TouchInput.PressAction();
            buttonPressedUntil = Time.unscaledTime + 0.12f;
            return;
        }

        // 画面の左側を触ったら、そこにスティックを出す
        if (stickBase.gameObject.activeInHierarchy && stickTouchId == NoTouch && IsInStickZone(position))
        {
            stickTouchId = id;
            stickBase.position = ClampStickBase(position);
            DragStick(position);
        }
    }

    private bool IsOnActionButton(Vector2 screenPosition)
    {
        if (!actionButton.gameObject.activeInHierarchy) return false;

        // Screen Space Overlay なので、position がそのまま画面上の位置になる
        Vector2 center = actionButton.position;
        float radius = actionButton.rect.width * 0.5f * canvas.scaleFactor * ButtonHitScale;
        return (screenPosition - center).sqrMagnitude <= radius * radius;
    }

    private static bool IsInStickZone(Vector2 screenPosition)
    {
        return screenPosition.x < Screen.width * 0.5f && screenPosition.y < Screen.height * 0.8f;
    }

    // 土台が画面からはみ出さないようにする
    private Vector2 ClampStickBase(Vector2 screenPosition)
    {
        float radius = StickBaseSize * 0.5f * canvas.scaleFactor;
        screenPosition.x = Mathf.Max(screenPosition.x, radius);
        screenPosition.y = Mathf.Max(screenPosition.y, radius);
        return screenPosition;
    }

    private void DragStick(Vector2 screenPosition)
    {
        Vector2 center = stickBase.position;
        float maxTravel = StickMaxTravel * canvas.scaleFactor;
        Vector2 value = Vector2.ClampMagnitude((screenPosition - center) / maxTravel, 1f);

        stickKnob.anchoredPosition = value * StickMaxTravel;
        TouchInput.SetMove(value.magnitude < StickDeadZone ? Vector2.zero : value);
    }

    private void ReleaseStick()
    {
        if (stickTouchId == NoTouch && stickKnob != null && stickKnob.anchoredPosition == Vector2.zero) return;

        stickTouchId = NoTouch;
        if (stickBase != null) stickBase.anchoredPosition = StickHome;
        if (stickKnob != null) stickKnob.anchoredPosition = Vector2.zero;
        TouchInput.SetMove(Vector2.zero);
    }


    // ==================== UI を作る ====================

    private void BuildUi()
    {
        Sprite filled = CreateCircleSprite(256, 0f);
        Sprite ring = CreateCircleSprite(256, 0.05f);

        // Canvas(一番手前に出す。クリックの判定は自分でするので GraphicRaycaster は付けない)
        GameObject canvasObject = new GameObject("TouchCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.matchWidthOrHeight = 0.5f;

        safeAreaRoot = CreateRect("SafeArea", canvasObject.transform);
        safeAreaRoot.anchorMin = Vector2.zero;
        safeAreaRoot.anchorMax = Vector2.one;
        safeAreaRoot.offsetMin = Vector2.zero;
        safeAreaRoot.offsetMax = Vector2.zero;

        // ----- 移動スティック(左下) -----
        stickBase = CreateRect("MoveStick", safeAreaRoot);
        stickBase.anchorMin = stickBase.anchorMax = Vector2.zero;
        stickBase.sizeDelta = new Vector2(StickBaseSize, StickBaseSize);
        stickBase.anchoredPosition = StickHome;
        AddImage(stickBase.gameObject, filled, new Color(0f, 0f, 0f, 0.3f));

        RectTransform stickRing = CreateRect("Ring", stickBase);
        Stretch(stickRing);
        AddImage(stickRing.gameObject, ring, new Color(1f, 1f, 1f, 0.6f));

        stickKnob = CreateRect("Knob", stickBase);
        stickKnob.sizeDelta = new Vector2(StickKnobSize, StickKnobSize);
        AddImage(stickKnob.gameObject, filled, new Color(1f, 1f, 1f, 0.85f));

        // ----- アクションボタン(右下) -----
        actionButton = CreateRect("ActionButton", safeAreaRoot);
        actionButton.anchorMin = actionButton.anchorMax = new Vector2(1f, 0f);
        actionButton.sizeDelta = new Vector2(ButtonSizeNormal, ButtonSizeNormal);
        actionButton.anchoredPosition = ButtonHome;
        buttonGroup = actionButton.gameObject.AddComponent<CanvasGroup>();
        buttonGroup.blocksRaycasts = false;
        buttonGroup.interactable = false;
        actionFill = AddImage(actionButton.gameObject, filled, Color.white);

        RectTransform buttonRing = CreateRect("Ring", actionButton);
        Stretch(buttonRing);
        AddImage(buttonRing.gameObject, ring, new Color(1f, 1f, 1f, 0.9f));

        RectTransform labelRect = CreateRect("Label", actionButton);
        Stretch(labelRect);
        actionLabel = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
        if (actionLabel.font == null) actionLabel.font = TMP_Settings.defaultFontAsset; // 日本語は標準フォントのフォールバックで表示される
        actionLabel.alignment = TextAlignmentOptions.Center;
        actionLabel.fontStyle = FontStyles.Bold;
        actionLabel.color = Color.white;
        actionLabel.raycastTarget = false;
        actionLabel.fontSize = 60f;

        built = true;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Image AddImage(GameObject go, Sprite sprite, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // 丸の画像をその場で作る(ring が 0 なら塗りつぶし、0より大きければその太さの輪)
    private static Sprite CreateCircleSprite(int size, float ring)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        float radius = size * 0.5f;
        float inner = radius - ring * size;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                float alpha = Mathf.Clamp01(radius - distance); // 外側のふちをなめらかに
                if (ring > 0f) alpha *= Mathf.Clamp01(distance - inner); // 内側をくり抜く

                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }


#if UNITY_EDITOR
    // ===== エディタで試すためのメニュー =====
    private const string MenuPath = "Tools/スマホ操作/エディタでタッチUIを表示(マウスで操作)";

    [UnityEditor.MenuItem(MenuPath)]
    private static void ToggleForceShow()
    {
        bool value = !UnityEditor.EditorPrefs.GetBool(TouchInput.EditorForceKey, false);
        UnityEditor.EditorPrefs.SetBool(TouchInput.EditorForceKey, value);
    }

    [UnityEditor.MenuItem(MenuPath, true)]
    private static bool ToggleForceShowValidate()
    {
        UnityEditor.Menu.SetChecked(MenuPath, UnityEditor.EditorPrefs.GetBool(TouchInput.EditorForceKey, false));
        return true;
    }
#endif
}
