using System;
using System.Collections;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// ミスしたときに合計ポイントを -1 して、「-1」を出すアニメーション。
///
///  1. 合計ポイントがすぐ -1 される（0 未満にしない設定もできる）
///  2. 「-1」が下から上へ、フェードインしながら出てくる
///  3. 数秒そのまま見せる
///  4. 上へフェードアウトしながら、左右にブルブル揺れて消える
///
/// 空の GameObject（Canvas 配下の RectTransform）にアタッチして使う。
/// ミスしたときに PlayMiss() を呼ぶ。プレイヤーごとに1つずつ用意する。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class PointMissAnimation : MonoBehaviour
{
    [Header("ミス時の点数")]
    [Tooltip("ミスしたときに合計ポイントに足す値（-1 なら 1 点減る）。画面にもこの値が出る")]
    public int missValue = -1;
    [Tooltip("合計ポイントの TMP。ミスするとここの数字が減る。未設定なら、アニメーションだけ出る")]
    public TMP_Text totalScoreText;
    [Tooltip("合計ポイントの表示形式。\"00\" なら 05 のように2桁表示")]
    public string totalFormat = "00";
    [Tooltip("ON：合計ポイントが下の値より小さくならないようにする")]
    public bool limitMinTotal = true;
    [Tooltip("合計ポイントの下限（通常は 0）")]
    public int minTotal = 0;

    [Header("見た目")]
    [Tooltip("設定すると、その TMP の見た目（フォント・マテリアル・色・グラデーション・サイズ）を使う。未設定なら下の値を使う")]
    public TMP_Text styleSource;
    [Tooltip("起動時に Style Source をアルファ0（透明）にする。見た目のコピー元として置いておくだけにしたいときに ON")]
    public bool hideSourceOnAwake = true;
    public TMP_FontAsset font;
    public float fontSize = 100f;
    public Color textColor = new Color(1f, 0.35f, 0.35f, 1f);
    public Color outlineColor = new Color(0.35f, 0.05f, 0.05f, 1f);
    [Range(0f, 1f)] public float outlineWidth = 0.25f;

    [Header("表示位置（キャラの位置に出す）")]
    [Tooltip("数字を出す対象のキャラ（3Dオブジェクトでも、UI の RectTransform でもOK）。未設定なら、このオブジェクトの位置に出る")]
    public Transform characterTarget;
    [Tooltip("3Dキャラを指定した場合に使うカメラ。未設定なら Camera.main")]
    public Camera worldCamera;
    [Tooltip("キャラの位置からのずれ（px）。頭の上に出したいときは Y をプラスにする")]
    public Vector2 characterOffset = new Vector2(0f, 80f);

    [Header("タイミング（秒）")]
    [Tooltip("下から上へフェードインする時間")]
    public float fadeInDuration = 0.25f;
    [Tooltip("フェードインしてから、消え始めるまで見せておく時間")]
    public float holdDuration = 1.5f;
    [Tooltip("上へフェードアウトしながら揺れる時間")]
    public float fadeOutDuration = 0.8f;

    [Header("動き")]
    [Tooltip("フェードイン前の位置が、どれだけ下か（px）。この位置から上がってくる")]
    public float riseFromBelow = 50f;
    [Tooltip("フェードアウトで、どれだけ上へ上がるか（px）")]
    public float riseOutDistance = 60f;
    [Tooltip("ブルブル揺れる幅（px）。左右に ±この値だけ動く")]
    public float shakeAmplitude = 10f;
    [Tooltip("ブルブル揺れる速さ（1秒間に何往復するか）。大きいほど細かく震える")]
    public float shakeFrequency = 18f;

    [Header("再生キー")]
    [Tooltip("このキーを押すとミスのアニメーションを再生（プルダウンで選択）。None ならキーでは再生しない")]
    public KeyCode playKey = KeyCode.M;

    /// <summary>PointGainGroup などの外部スクリプトが再生を管理するときは、個別の再生キーを無効にする</summary>
    [HideInInspector] public bool keyHandledExternally;

    private GameObject _textObject;
    private Coroutine _routine;
    private Color _sourceColor = Color.white; // Style Source の元の色（アルファ0にする前の値）

    private void Awake()
    {
        if (styleSource == null) return;

        // コピー用に、透明にする前の色を保存してから、元の文字を透明にする
        _sourceColor = styleSource.color;
        if (hideSourceOnAwake) styleSource.alpha = 0f;
    }

    private void Update()
    {
        if (!keyHandledExternally && IsPlayKeyPressed()) PlayMiss();
    }

    private bool IsPlayKeyPressed()
    {
        if (playKey == KeyCode.None) return false;

#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(playKey);
#elif ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        string name = playKey.ToString()
            .Replace("Alpha", "Digit")
            .Replace("Return", "Enter")
            .Replace("Keypad", "Numpad");
        if (Enum.TryParse(name, out Key key))
        {
            var control = Keyboard.current[key];
            return control != null && control.wasPressedThisFrame;
        }
        return false;
#else
        return false;
#endif
    }

    // ───────────────────────── 再生 ─────────────────────────

    /// <summary>ミスしたときに呼ぶ。合計ポイントを減らして、アニメーションを再生する</summary>
    [ContextMenu("Play Miss")]
    public void PlayMiss()
    {
        if (!EnsureActive()) return;

        StopAndClear();
        MoveToCharacter();

        // 合計ポイントをすぐに減らす
        ApplyToTotal();

        // 「-1」を出して、アニメーション開始
        BuildText();
        _routine = StartCoroutine(Run());
    }

    /// <summary>出ている演出を止めて消す（合計ポイントは戻さない）</summary>
    public void StopAndClear()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
            _routine = null;
        }
        if (_textObject != null)
        {
            Destroy(_textObject);
            _textObject = null;
        }
    }

    /// <summary>ラウンドごとにキャラが変わるときに差し替える（次の再生から反映）</summary>
    public void SetCharacter(Transform character)
    {
        characterTarget = character;
    }

    /// <summary>
    /// 非アクティブなら有効にする（非アクティブのままだとコルーチンが動かず、エラーになるため）。
    /// 親が非アクティブで有効にできないときは、警告を出して false を返す。
    /// </summary>
    private bool EnsureActive()
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);

        if (!gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[PointMissAnimation] 親のオブジェクトが非アクティブのため、再生できません: " + name, this);
            return false;
        }
        return true;
    }

    // ───────────────────────── 合計ポイント ─────────────────────────

    private void ApplyToTotal()
    {
        if (totalScoreText == null) return;

        // 現在の表示を読み取って足す（ゲーム側で合計が変わっていても、ずれない）
        int current = ParseInt(totalScoreText.text);
        int next = current + missValue;
        if (limitMinTotal) next = Mathf.Max(next, minTotal);

        totalScoreText.text = next.ToString(totalFormat);
    }

    private static int ParseInt(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in s)
        {
            if (char.IsDigit(c) || c == '-') sb.Append(c);
            else if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));
        }
        return int.TryParse(sb.ToString(), out int v) ? v : 0;
    }

    // ───────────────────────── 位置 ─────────────────────────

    private void MoveToCharacter()
    {
        if (characterTarget == null) return;

        var self = (RectTransform)transform;
        Vector3 worldPos;

        if (characterTarget is RectTransform uiTarget)
        {
            worldPos = uiTarget.position;
        }
        else
        {
            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null)
            {
                Debug.LogWarning("[PointMissAnimation] 3Dキャラの位置変換に使うカメラが見つかりません。", this);
                return;
            }

            Vector3 screen = cam.WorldToScreenPoint(characterTarget.position);
            var canvas = GetComponentInParent<Canvas>();
            Camera uiCam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
            RectTransform area = (self.parent as RectTransform) ?? self;
            if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(area, screen, uiCam, out worldPos))
                return;
        }

        self.position = worldPos;
        self.anchoredPosition += characterOffset;
    }

    // ───────────────────────── 表示 ─────────────────────────

    private void BuildText()
    {
        _textObject = new GameObject("MissText", typeof(RectTransform));
        _textObject.transform.SetParent(transform, false);

        // フェードは CanvasGroup で行う（文字色・グラデーション・アウトラインを一切いじらないため）
        var group = _textObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        var tmp = _textObject.AddComponent<TextMeshProUGUI>();
        float size;

        if (styleSource != null)
        {
            // フォント・マテリアル（アウトライン/グロー/影など）・色・サイズ・スタイルをコピー
            tmp.font = styleSource.font;
            tmp.fontSharedMaterial = styleSource.fontSharedMaterial;
            tmp.fontStyle = styleSource.fontStyle;
            tmp.fontSize = size = styleSource.fontSize;
            tmp.characterSpacing = styleSource.characterSpacing;
            tmp.color = _sourceColor; // 透明にする前の色を使う

            // 頂点グラデーション（Color Gradient）もコピー
            tmp.enableVertexGradient = styleSource.enableVertexGradient;
            tmp.colorGradient = styleSource.colorGradient;
            tmp.colorGradientPreset = styleSource.colorGradientPreset;
        }
        else
        {
            if (font != null) tmp.font = font;
            tmp.fontSize = size = fontSize;
            tmp.color = textColor;
            tmp.outlineColor = outlineColor;
            tmp.outlineWidth = outlineWidth;
        }

        string text = missValue.ToString(); // 例: "-1"
        tmp.text = text;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        var rt = tmp.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(tmp.GetPreferredValues(text).x, size * 1.3f);

        // 最初は、下にずらして見えない状態にしておく
        rt.anchoredPosition = new Vector2(0f, -riseFromBelow);
    }

    private IEnumerator Run()
    {
        var rt = (RectTransform)_textObject.transform;
        var group = _textObject.GetComponent<CanvasGroup>();

        // 1) 下から上へ、フェードインしながら出てくる
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.0001f, fadeInDuration);
            float k = Mathf.Clamp01(t);
            float e = 1f - (1f - k) * (1f - k); // だんだん減速して止まる
            rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-riseFromBelow, 0f, e));
            group.alpha = k;
            yield return null;
        }
        rt.anchoredPosition = Vector2.zero;
        group.alpha = 1f;

        // 2) 数秒、そのまま見せる
        if (holdDuration > 0f) yield return new WaitForSeconds(holdDuration);

        // 3) 上へフェードアウトしながら、左右にブルブル揺れる
        t = 0f;
        float elapsed = 0f;
        while (t < 1f)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            t += dt / Mathf.Max(0.0001f, fadeOutDuration);
            float k = Mathf.Clamp01(t);

            float y = riseOutDistance * k * k; // だんだん加速して上へ
            float x = Mathf.Sin(elapsed * shakeFrequency * Mathf.PI * 2f) * shakeAmplitude;
            rt.anchoredPosition = new Vector2(x, y);
            group.alpha = 1f - k;
            yield return null;
        }

        Destroy(_textObject);
        _textObject = null;
        _routine = null;
    }
}

#if UNITY_EDITOR
/// <summary>
/// インスペクター表示用（同じファイル内なので Editor フォルダは不要）。
///   Style Source を設定したとき：見た目の項目（フォント・色・アウトラインなど）を隠す
///   Style Source が未設定のとき：「起動時に透明にする」を隠す
/// </summary>
[CustomEditor(typeof(PointMissAnimation))]
public class PointMissAnimationInspector : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        bool hasSource = serializedObject.FindProperty("styleSource").objectReferenceValue != null;

        var prop = serializedObject.GetIterator();
        bool enterChildren = true;
        while (prop.NextVisible(enterChildren))
        {
            enterChildren = false;

            if (prop.propertyPath == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(prop, true);
                continue;
            }

            if (hasSource && (prop.name == "font" || prop.name == "fontSize" || prop.name == "textColor" ||
                              prop.name == "outlineColor" || prop.name == "outlineWidth"))
                continue;
            if (!hasSource && prop.name == "hideSourceOnAwake") continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif