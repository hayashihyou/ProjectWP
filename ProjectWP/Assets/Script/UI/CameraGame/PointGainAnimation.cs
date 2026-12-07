using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>ポイントの取得元</summary>
public enum PointSourceMode
{
    Test,   // テスト用：Points の値で再生
    Game    // ゲーム用：TMP の数字を読み取って再生
}

/// <summary>
/// マリパ風「ポイント獲得」アニメーション。
/// "+10" の場合、 "+" → "1" → "0" の順にフェードしながら出現し、
/// 各文字が「左斜め → バウンド → 右斜め → バウンド → 正面」と動く。
/// 空の GameObject（Canvas 配下の RectTransform）にアタッチして使う。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class PointGainAnimation : MonoBehaviour
{
    [Header("モード / ポイントの取得元")]
    [Tooltip("Test = テスト用（下の Points の値で再生）\nGame = ゲーム用（TMP に書かれている数字を読み取って再生）")]
    public PointSourceMode mode = PointSourceMode.Test;
    [Tooltip("【テスト用】獲得ポイント（マイナスの場合は - が付く）")]
    public int points = 10;
    [Tooltip("【ゲーム用】獲得ポイントが書かれている TMP。再生時にこの数字を読み取る（\"10\" や \"+10\" や \"-5\" など）")]
    public TMP_Text pointsSourceText;

    // ── 見た目（テスト用のみ表示。ゲーム用では Points Source Text の見た目をそのまま使う） ──
    [Header("見た目（テスト用）")]
    public TMP_FontAsset font;
    public float fontSize = 120f;
    public Color textColor = Color.white;
    public Color outlineColor = new Color(0.15f, 0.3f, 0.8f, 1f);
    [Range(0f, 1f)] public float outlineWidth = 0.25f;
    [Tooltip("文字の間隔（px）")]
    public float letterSpacing = 0f;

    [Header("再生キー")]
    [Tooltip("このキーを押すとアニメーション再生（プルダウンで選択）")]
    public KeyCode playKey = KeyCode.Space;

    [Header("タイミング（秒）")]
    [Tooltip("「+」が出てから最初の数字が出るまでの待ち時間。0 に近いほど「すぐ」出る")]
    public float plusToFirstDigitDelay = 0.05f;
    [Tooltip("数字どうしが出てくる間隔（ウェーブの速さ）")]
    public float digitInterval = 0.12f;
    [Tooltip("1文字あたりのフェードイン時間")]
    public float fadeDuration = 0.25f;
    [Tooltip("1回のバウンド（傾き替え）にかかる時間")]
    public float bounceDuration = 0.18f;

    [Header("動き")]
    [Tooltip("最初の傾き（プラス＝左に傾く）")]
    public float leftTiltAngle = 18f;
    [Tooltip("2番目の傾き（マイナス＝右に傾く）")]
    public float rightTiltAngle = -10f;
    [Tooltip("1回目のバウンドの高さ（px）")]
    public float bounceHeight = 40f;
    [Tooltip("2回目のバウンドの高さ倍率（1回目に対する比）")]
    [Range(0f, 1f)] public float secondBounceRatio = 0.5f;
    [Tooltip("出現時に下からせり上がる距離（px）")]
    public float appearRiseDistance = 20f;
    [Tooltip("出現時の開始スケール")]
    public float appearStartScale = 0.6f;

    [Header("終了")]
    public bool autoFadeOut = true;
    [Tooltip("全部出そろってから消え始めるまでの時間")]
    public float holdDuration = 0.8f;
    public float fadeOutDuration = 0.3f;

    [Header("その他")]
    public bool playOnStart = false;

    private readonly List<GameObject> _chars = new List<GameObject>();
    private readonly List<Coroutine> _running = new List<Coroutine>();

    // 元の TMP の本来のアルファ（起動時に 0 にする前の値）
    private float _sourceAlpha = 1f;

    private void Awake()
    {
        // ゲーム用：起動時に元の TMP を透明にしておく（アニメーションと二重に見えないように）
        if (mode == PointSourceMode.Game && pointsSourceText != null)
        {
            _sourceAlpha = pointsSourceText.color.a;
            if (_sourceAlpha < 0.001f) _sourceAlpha = 1f; // 最初から 0 の場合はコピー時に 1 として扱う

            Color c = pointsSourceText.color;
            c.a = 0f;
            pointsSourceText.color = c;
        }
    }

    private void Start()
    {
        if (playOnStart) Play();
    }

    private void Update()
    {
        if (IsPlayKeyPressed()) Play();
    }

    private bool IsPlayKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(playKey);
#elif ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        string name = playKey.ToString().Replace("Alpha", "Digit").Replace("Return", "Enter");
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

    /// <summary>
    /// 現在のモードに応じたポイントで再生。
    /// テスト: points の値 / ゲーム: pointsSourceText の数字
    /// </summary>
    [ContextMenu("Play")]
    public void Play()
    {
        if (TryGetCurrentPoints(out int value))
            Play(value);
    }

    private bool TryGetCurrentPoints(out int value)
    {
        if (mode == PointSourceMode.Test)
        {
            value = points;
            return true;
        }

        value = 0;
        if (pointsSourceText == null)
        {
            Debug.LogWarning("[PointGainAnimation] ゲームモードですが Points Source Text が未設定です。", this);
            return false;
        }

        // リッチテキストのタグを除いた表示文字列から、数字・符号だけを取り出す
        string raw = pointsSourceText.GetParsedText();
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw)
        {
            if (char.IsDigit(c) || c == '-' || c == '+') sb.Append(c);
            else if (c == '－' || c == '−') sb.Append('-'); // 全角マイナス
            else if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０'))); // 全角数字
        }

        if (!int.TryParse(sb.ToString(), System.Globalization.NumberStyles.AllowLeadingSign,
                          System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            Debug.LogWarning("[PointGainAnimation] TMP から数字を読み取れませんでした: \"" + raw + "\"", this);
            return false;
        }
        return true;
    }

    /// <summary>ポイントを指定して再生（他スクリプトから呼べる）</summary>
    public void Play(int value)
    {
        Clear();

        string text = (value >= 0 ? "+" : "-") + Mathf.Abs(value);
        BuildCharacters(text);
    }

    private void Clear()
    {
        foreach (var c in _running)
            if (c != null) StopCoroutine(c);
        _running.Clear();

        foreach (var go in _chars)
            if (go != null) Destroy(go);
        _chars.Clear();
    }

    private void BuildCharacters(string text)
    {
        // 1) 各文字を生成して幅を測る
        var tmps = new List<TextMeshProUGUI>();
        var widths = new List<float>();
        float totalWidth = 0f;

        // ゲーム用：見た目は pointsSourceText から取得 / テスト用：インスペクターの値を使用
        bool useSource = mode == PointSourceMode.Game && pointsSourceText != null;
        float size = useSource ? pointsSourceText.fontSize : fontSize;
        // TMP の Character Spacing は 1/100 em 単位なので px に換算
        float spacing = useSource ? pointsSourceText.characterSpacing * size * 0.01f : letterSpacing;

        for (int i = 0; i < text.Length; i++)
        {
            var go = new GameObject("Char_" + text[i], typeof(RectTransform));
            go.transform.SetParent(transform, false);

            // フェードは CanvasGroup で行う（文字色・グラデーション・アウトラインを一切いじらないため）
            go.AddComponent<CanvasGroup>();
            var tmp = go.AddComponent<TextMeshProUGUI>();

            if (useSource)
            {
                // フォント・マテリアル（アウトライン/グロー/影など）・色・サイズ・スタイルをコピー
                tmp.font = pointsSourceText.font;
                tmp.fontSharedMaterial = pointsSourceText.fontSharedMaterial;
                tmp.fontStyle = pointsSourceText.fontStyle;
                tmp.fontSize = size;
                // 元の TMP は起動時にアルファ 0 にしているので、本来のアルファに戻してコピー
                Color srcColor = pointsSourceText.color;
                srcColor.a = _sourceAlpha;
                tmp.color = srcColor;

                // 頂点グラデーション（Color Gradient）もコピー
                tmp.enableVertexGradient = pointsSourceText.enableVertexGradient;
                tmp.colorGradient = pointsSourceText.colorGradient;
                tmp.colorGradientPreset = pointsSourceText.colorGradientPreset;
            }
            else
            {
                if (font != null) tmp.font = font;
                tmp.fontSize = size;
                tmp.color = textColor;
                tmp.outlineColor = outlineColor;
                tmp.outlineWidth = outlineWidth;
            }

            tmp.text = text[i].ToString();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;

            float w = tmp.GetPreferredValues(text[i].ToString()).x;
            var rt = tmp.rectTransform;
            rt.sizeDelta = new Vector2(w, size * 1.3f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);

            tmps.Add(tmp);
            widths.Add(w);
            totalWidth += w;
            _chars.Add(go);
        }
        totalWidth += spacing * (text.Length - 1);

        // 2) 中央揃えで配置してアニメ開始
        float x = -totalWidth * 0.5f;
        for (int i = 0; i < tmps.Count; i++)
        {
            var rt = tmps[i].rectTransform;
            Vector2 basePos = new Vector2(x + widths[i] * 0.5f, 0f);
            x += widths[i] + spacing;

            float delay = (i == 0) ? 0f : plusToFirstDigitDelay + (i - 1) * digitInterval;
            _running.Add(StartCoroutine(AnimateChar(rt, tmps[i], basePos, delay)));
        }
    }

    private IEnumerator AnimateChar(RectTransform rt, TMP_Text tmp, Vector2 basePos, float delay)
    {
        // 初期状態（見えない）
        Apply(rt, tmp, basePos, 0f, -appearRiseDistance, leftTiltAngle, appearStartScale, 0f);

        if (delay > 0f) yield return new WaitForSeconds(delay);

        // --- 出現：フェードイン＋せり上がり（左斜めのまま） ---
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.0001f, fadeDuration);
            float k = Mathf.Clamp01(t);
            float e = 1f - (1f - k) * (1f - k); // easeOut
            Apply(rt, tmp, basePos, 0f,
                Mathf.Lerp(-appearRiseDistance, 0f, e),
                leftTiltAngle,
                Mathf.Lerp(appearStartScale, 1f, e),
                k);
            yield return null;
        }

        // --- バウンド1：左斜め → 右斜め ---
        yield return Hop(rt, tmp, basePos, leftTiltAngle, rightTiltAngle, bounceHeight);

        // --- バウンド2：右斜め → 正面 ---
        yield return Hop(rt, tmp, basePos, rightTiltAngle, 0f, bounceHeight * secondBounceRatio);

        // --- 消える ---
        if (autoFadeOut)
        {
            // 全文字が出そろうのを待つため、後ろの文字ほど長く待たせる必要はない。
            // 各文字が同じ holdDuration だけ保持してから順番に消える（出現順と同じ）。
            yield return new WaitForSeconds(holdDuration);

            t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.0001f, fadeOutDuration);
                Apply(rt, tmp, basePos, 0f, 0f, 0f, 1f, 1f - Mathf.Clamp01(t));
                yield return null;
            }
            Apply(rt, tmp, basePos, 0f, 0f, 0f, 1f, 0f);
        }
    }

    private IEnumerator Hop(RectTransform rt, TMP_Text tmp, Vector2 basePos, float fromAngle, float toAngle, float height)
    {
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.0001f, bounceDuration);
            float k = Mathf.Clamp01(t);
            float angle = Mathf.Lerp(fromAngle, toAngle, Mathf.SmoothStep(0f, 1f, k));
            float y = Mathf.Sin(k * Mathf.PI) * height; // 山なりに跳ねて着地
            Apply(rt, tmp, basePos, 0f, y, angle, 1f, 1f);
            yield return null;
        }
        Apply(rt, tmp, basePos, 0f, 0f, toAngle, 1f, 1f);
    }

    private static void Apply(RectTransform rt, TMP_Text tmp, Vector2 basePos,
                              float offsetX, float offsetY, float angleZ, float scale, float alpha)
    {
        rt.anchoredPosition = basePos + new Vector2(offsetX, offsetY);
        rt.localRotation = Quaternion.Euler(0f, 0f, angleZ);
        rt.localScale = Vector3.one * scale;

        // 色やマテリアルではなく CanvasGroup のアルファでフェード
        // （グラデーション・アウトライン・グローなどがそのまま一緒にフェードする）
        var group = rt.GetComponent<CanvasGroup>();
        if (group != null) group.alpha = alpha;
    }
}

#if UNITY_EDITOR
/// <summary>
/// インスペクター表示用（同じファイル内に置いているので、Editorフォルダは不要）。
/// モードに応じて表示を切り替える。
///   Test: Points と見た目（フォント・色・アウトラインなど）を表示
///   Game: Points Source Text だけを表示（見た目はそのTMPから取得）
/// </summary>
[CustomEditor(typeof(PointGainAnimation))]
public class PointGainAnimationInspector : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        bool isGame = serializedObject.FindProperty("mode").enumValueIndex == (int)PointSourceMode.Game;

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

            if (prop.name == "points" && isGame) continue;             // ゲーム用ではテスト用の数値を隠す
            if (prop.name == "pointsSourceText" && !isGame) continue;  // テスト用ではTMP参照を隠す

            // ゲーム用では見た目を Points Source Text から取得するので、見た目の項目は隠す
            if (isGame && (prop.name == "font" || prop.name == "fontSize" || prop.name == "textColor" ||
                           prop.name == "outlineColor" || prop.name == "outlineWidth" || prop.name == "letterSpacing"))
                continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif