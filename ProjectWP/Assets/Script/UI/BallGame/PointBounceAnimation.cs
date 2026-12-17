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

/// <summary>ポイントの取得元</summary>
public enum PopupSourceMode
{
    Test,   // テスト用：Points の値で再生
    Game    // ゲーム用：TMP の数字を読み取って再生（見た目・グラデーションもそのTMPからコピー）
}

/// <summary>
/// 指定キーを押すと「+」→「1」の順に出現し、
/// 0 の位置から「上に20 → 0 → 上に10 → 0 → 上に5 → 0」と跳ねてフェードして消えるアニメーション。
/// テキストは1つの TMP（"+1" のまま）で、グラデーションなどは文字列全体にかかる。
/// アニメーションは TMP のメッシュ（頂点）を文字ごとに動かして行う。
/// 空の GameObject（Canvas 配下の RectTransform）にアタッチして使う。
/// 高さの単位は px（Canvas上）。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class PointBounceAnimation : MonoBehaviour
{
    [Header("モード / ポイントの取得元")]
    [Tooltip("Test = Points の値で再生\nGame = TMP に書かれている数字を読み取って再生")]
    public PopupSourceMode mode = PopupSourceMode.Test;
    [Tooltip("【テスト用】獲得ポイント（マイナスなら - が付く）")]
    public int points = 1;
    [Tooltip("【ゲーム用】数字が書かれている TMP。数字の読み取りと、フォント・マテリアル・色・グラデーションのコピー元になる（\"1\" や \"+10\" や \"-5\" など）")]
    public TMP_Text pointsSourceText;

    [Header("見た目（テスト用）")]
    public TMP_FontAsset font;
    public float fontSize = 120f;
    public Color textColor = Color.white;
    public Color outlineColor = new Color(0.15f, 0.3f, 0.8f, 1f);
    [Range(0f, 1f)] public float outlineWidth = 0.25f;
    [Tooltip("文字の間隔（TMP の Character Spacing と同じ単位）")]
    public float letterSpacing = 0f;

    [Header("再生キー")]
    [Tooltip("このキーを押すとアニメーション再生（プルダウンで選択）")]
    public KeyCode playKey = KeyCode.Space;

    [Header("表示タイミング（秒）")]
    [Tooltip("「+」が出てから最初の数字が出るまでの待ち時間")]
    public float plusToFirstDigitDelay = 0.15f;
    [Tooltip("数字どうしが出てくる間隔")]
    public float digitInterval = 0.12f;

    [Header("バウンド")]
    [Tooltip("跳ねる高さ（px）。0 の位置から上に上がって 0 に戻る動きを、上から順に繰り返す。要素数を増減すれば回数も変えられる")]
    public float[] bounceHeights = { 20f, 10f, 5f };
    [Tooltip("1回目のバウンド（0 → 上 → 0）にかかる時間")]
    public float bounceDuration = 0.2f;
    [Tooltip("ON: 低いバウンドほど短い時間で跳ねる（自然な跳ね方） / OFF: すべて同じ時間")]
    public bool scaleDurationByHeight = true;

    [Header("フェード")]
    [Tooltip("フェードインの時間")]
    public float fadeInDuration = 0.1f;
    [Tooltip("動きが終わってから消え始めるまでの待ち時間")]
    public float holdTime = 0.3f;
    [Tooltip("フェードアウトの時間。長めがおすすめ")]
    public float fadeOutDuration = 0.6f;

    [Header("合計ポイントに加算")]
    [Tooltip("ON にすると、ポイント獲得に連動して合計ポイントがそのまま増える（飛んでいく動きは無し）。増えるときは、上のバウンドと同じ動きで合計ポイントが跳ねる")]
    public bool addToTotal = false;
    [Tooltip("合計ポイントの TMP。再生のたびに、ここの数字に獲得ポイントを足す")]
    public TMP_Text totalScoreText;
    [Tooltip("跳ねさせる対象。未設定なら合計ポイントの TMP 自体。枠ごと跳ねさせたいときは枠の RectTransform を指定")]
    public RectTransform totalBounceTarget;
    [Tooltip("合計ポイントの表示形式。\"00\" なら 05 のように2桁表示")]
    public string totalFormat = "00";
    [Tooltip("獲得ポイントが出てから、合計に加算するまでの待ち時間（秒）。0 なら同時")]
    public float totalAddDelay = 0f;
    [Tooltip("合計ポイントが跳ねる高さの倍率（1 = 獲得ポイントのバウンドと同じ高さ）")]
    public float totalBounceHeightScale = 1f;

    [Header("その他")]
    public bool playOnStart = false;
    [Tooltip("【ゲーム用】ゲーム起動時に Points Source Text をアルファ0（透明）にする。アニメーションのフェードインで初めて見えるようにするため")]
    public bool hideSourceTextOnAwake = true;

    private TextMeshProUGUI _tmp;
    private float _timer;
    private bool _playing;
    private Color _sourceColor = Color.white; // Points Source Text の元の色（アルファ0にする前の値）

    // 合計ポイントへの加算用
    private Coroutine _totalRoutine;
    private Vector2 _totalBasePos;
    private int _pendingAdd;
    private bool _hasPending;

    private RectTransform GetTotalBounceTarget()
    {
        if (totalBounceTarget != null) return totalBounceTarget;
        return totalScoreText != null ? totalScoreText.rectTransform : null;
    }

    private void Awake()
    {
        // 跳ねさせる対象の元の位置を覚えておく（跳ねたあと、必ずここに戻す）
        var bounceTarget = GetTotalBounceTarget();
        if (bounceTarget != null) _totalBasePos = bounceTarget.anchoredPosition;

        if (mode != PopupSourceMode.Game || pointsSourceText == null) return;

        // 見た目コピー用に、アルファ0にする前の色を保存しておく
        _sourceColor = pointsSourceText.color;

        // ゲーム起動時は元の文字を透明にしておく（フェードインで現れるように）
        if (hideSourceTextOnAwake)
            pointsSourceText.alpha = 0f;
    }

    private void Start()
    {
        if (playOnStart) Play();
    }

    /// <summary>PointBounceTester など外部のスクリプトが再生を管理するときは、個別の再生キーを無効にする</summary>
    [HideInInspector] public bool keyHandledExternally;

    private void Update()
    {
        if (!keyHandledExternally && IsPlayKeyPressed()) Play();
    }

    // TMP が自分でメッシュを作り直した後に頂点をいじるため LateUpdate で行う
    private void LateUpdate()
    {
        if (!_playing || _tmp == null) return;

        _timer += Time.deltaTime;
        bool anyActive = ApplyAnimation();

        if (!anyActive)
        {
            Clear();
            _playing = false;
        }
    }

    private bool IsPlayKeyPressed()
    {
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

    /// <summary>現在のモードに応じたポイントで再生</summary>
    [ContextMenu("Play")]
    public void Play()
    {
        if (TryGetCurrentPoints(out int value))
            Play(value);
    }

    /// <summary>ポイントを指定して再生（他スクリプトから呼べる）</summary>
    public void Play(int value)
    {
        Clear();
        string text = (value >= 0 ? "+" : "-") + Mathf.Abs(value);
        BuildText(text);
        _timer = 0f;
        _playing = true;
        ApplyAnimation(); // 初期状態（見えない）を即反映

        // 合計ポイントに加算（飛ばさず、そのまま増える）
        if (addToTotal && totalScoreText != null)
        {
            FinishTotalNow(); // 前の加算が途中なら、先に確定させる
            _pendingAdd = value;
            _hasPending = true;
            _totalRoutine = StartCoroutine(AddToTotalRoutine(value));
        }
        else if (addToTotal)
        {
            Debug.LogWarning("[PointBounceAnimation] 合計ポイントへの加算が ON ですが Total Score Text が未設定です。", this);
        }
    }

    /// <summary>実行中の加算があれば、最終の数字・元の位置にして終わらせる</summary>
    private void FinishTotalNow()
    {
        if (_totalRoutine != null)
        {
            StopCoroutine(_totalRoutine);
            _totalRoutine = null;
        }

        if (_hasPending && totalScoreText != null)
        {
            // まだ足していなかった分も、ここで必ず足す
            int current = ParseInt(totalScoreText.text);
            totalScoreText.text = (current + _pendingAdd).ToString(totalFormat);
        }
        _pendingAdd = 0;
        _hasPending = false;

        var target = GetTotalBounceTarget();
        if (target != null) target.anchoredPosition = _totalBasePos;
    }

    /// <summary>待ち時間のあと、合計に加算して、獲得ポイントと同じバウンドで跳ねる</summary>
    private IEnumerator AddToTotalRoutine(int value)
    {
        if (totalAddDelay > 0f) yield return new WaitForSeconds(totalAddDelay);

        // 現在の表示を読み取って足す（ゲーム側で合計が変わっていても、ずれない）
        int current = ParseInt(totalScoreText.text);
        totalScoreText.text = (current + value).ToString(totalFormat);
        _pendingAdd = 0;
        _hasPending = false;

        // 獲得ポイントと同じ「上に上がって下がる」バウンド
        var target = GetTotalBounceTarget();
        float duration = GetMotionDuration();
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float y = EvaluateBounce(t) * totalBounceHeightScale;
            if (target != null) target.anchoredPosition = _totalBasePos + new Vector2(0f, y);
            yield return null;
        }

        if (target != null) target.anchoredPosition = _totalBasePos;
        _totalRoutine = null;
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

    private bool TryGetCurrentPoints(out int value)
    {
        if (mode == PopupSourceMode.Test)
        {
            value = points;
            return true;
        }

        value = 0;
        if (pointsSourceText == null)
        {
            Debug.LogWarning("[PointBounceAnimation] ゲームモードですが Points Source Text が未設定です。", this);
            return false;
        }

        // リッチテキストのタグを除いた表示文字列から、数字・符号だけを取り出す
        string raw = pointsSourceText.GetParsedText();
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw)
        {
            if (char.IsDigit(c) || c == '-' || c == '+') sb.Append(c);
            else if (c == '－' || c == '−') sb.Append('-');                          // 全角マイナス
            else if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));    // 全角数字
        }

        if (!int.TryParse(sb.ToString(), System.Globalization.NumberStyles.AllowLeadingSign,
                          System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            Debug.LogWarning("[PointBounceAnimation] TMP から数字を読み取れませんでした: \"" + raw + "\"", this);
            return false;
        }
        return true;
    }

    /// <summary>
    /// 再生中の演出をすべて止めて消す（獲得ポイントの表示・合計への加算の途中経過・跳ねた位置）。
    /// まだ足していない加算は取り消す。
    /// </summary>
    public void StopAndClear()
    {
        if (_totalRoutine != null)
        {
            StopCoroutine(_totalRoutine);
            _totalRoutine = null;
        }
        _pendingAdd = 0;
        _hasPending = false;

        var target = GetTotalBounceTarget();
        if (target != null) target.anchoredPosition = _totalBasePos;

        Clear();
        _playing = false;
    }

    /// <summary>演出を止めて消し、合計ポイントを指定の値に戻す（テストのリセット用）</summary>
    public void ResetTotal(int value = 0)
    {
        StopAndClear();
        if (totalScoreText != null) totalScoreText.text = value.ToString(totalFormat);
    }

    private void Clear()
    {
        if (_tmp != null) Destroy(_tmp.gameObject);
        _tmp = null;
    }

    /// <summary>文字列全体を1つの TMP として生成する</summary>
    private void BuildText(string text)
    {
        var go = new GameObject("PopupText", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        _tmp = go.AddComponent<TextMeshProUGUI>();

        // ゲーム用：見た目は pointsSourceText から取得 / テスト用：インスペクターの値を使用
        bool useSource = mode == PopupSourceMode.Game && pointsSourceText != null;
        float size;

        if (useSource)
        {
            // フォント・マテリアル（アウトライン/グロー/影など）・色・サイズ・スタイルをコピー
            _tmp.font = pointsSourceText.font;
            _tmp.fontSharedMaterial = pointsSourceText.fontSharedMaterial;
            _tmp.fontStyle = pointsSourceText.fontStyle;
            _tmp.fontSize = size = pointsSourceText.fontSize;
            _tmp.color = _sourceColor; // アルファ0にする前の色を使う
            _tmp.characterSpacing = pointsSourceText.characterSpacing;

            // 頂点グラデーション（Color Gradient）もコピー → 文字列全体にかかる
            _tmp.enableVertexGradient = pointsSourceText.enableVertexGradient;
            _tmp.colorGradient = pointsSourceText.colorGradient;
            _tmp.colorGradientPreset = pointsSourceText.colorGradientPreset;
        }
        else
        {
            if (font != null) _tmp.font = font;
            _tmp.fontSize = size = fontSize;
            _tmp.color = textColor;
            _tmp.outlineColor = outlineColor;
            _tmp.outlineWidth = outlineWidth;
            _tmp.characterSpacing = letterSpacing;
        }

        // ゲーム用：元の TMP のリッチテキスト（<size=30>+</size> など）を、文字ごとに引き継ぐ
        if (useSource) text = ApplySourceStyles(text, pointsSourceText.text);

        _tmp.text = text;
        _tmp.alignment = TextAlignmentOptions.Center;
        _tmp.textWrappingMode = TextWrappingModes.NoWrap;
        _tmp.raycastTarget = false;

        var rt = _tmp.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        Vector2 preferred = _tmp.GetPreferredValues(text);
        rt.sizeDelta = new Vector2(preferred.x, size * 1.3f);
    }

    // 元の TMP の1文字ぶんのタグ情報
    private struct CharStyle
    {
        public string open;   // 例: "<size=30>"
        public string close;  // 例: "</size>"
    }

    /// <summary>
    /// 表示する文字列（例: "+10"）の各文字を、元の TMP の対応する文字のタグで包んで返す。
    /// 例: 元が "&lt;size=30&gt;+&lt;/size&gt;5" のとき、"+10" → "&lt;size=30&gt;+&lt;/size&gt;10"
    /// 元の文字より桁が多いときは、最後の文字（数字）のスタイルを使う。
    /// タグは文字として数えられないので、アニメーションの文字番号はずれない。
    /// </summary>
    private static string ApplySourceStyles(string text, string rawSource)
    {
        var styles = ParseSourceStyles(rawSource, out string visible);
        if (styles.Count == 0) return text;

        bool sourceHasSign = visible.Length > 0 &&
            (visible[0] == '+' || visible[0] == '-' || visible[0] == '＋' || visible[0] == '－');

        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            int idx = (i == 0) ? 0 : (sourceHasSign ? i : i - 1);
            idx = Mathf.Clamp(idx, 0, styles.Count - 1);
            sb.Append(styles[idx].open).Append(text[i]).Append(styles[idx].close);
        }
        return sb.ToString();
    }

    /// <summary>
    /// リッチテキストを読み取り、見える文字1つずつに「その文字にかかっているタグ」を対応づける。
    /// 例: "&lt;size=30&gt;+&lt;/size&gt;5" → [ "+" : size=30 のタグ ,  "5" : タグなし ]
    /// </summary>
    private static System.Collections.Generic.List<CharStyle> ParseSourceStyles(string raw, out string visible)
    {
        var result = new System.Collections.Generic.List<CharStyle>();
        var vis = new System.Text.StringBuilder();
        var stack = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>(); // (タグ名, 開きタグ全体)

        int i = 0;
        while (i < raw.Length)
        {
            if (raw[i] == '<')
            {
                int end = raw.IndexOf('>', i);
                if (end > i)
                {
                    string tag = raw.Substring(i, end - i + 1);
                    string inner = tag.Substring(1, tag.Length - 2).Trim();

                    if (inner.StartsWith("/"))
                    {
                        string closeName = inner.Substring(1).Trim().ToLowerInvariant();
                        for (int s = stack.Count - 1; s >= 0; s--)
                        {
                            if (stack[s].Key == closeName) { stack.RemoveAt(s); break; }
                        }
                        i = end + 1;
                        continue;
                    }

                    // タグ名（= や空白の手前まで）。<#ff0000> は color として扱う
                    int cut = inner.IndexOfAny(new[] { '=', ' ' });
                    string name = (cut >= 0 ? inner.Substring(0, cut) : inner).ToLowerInvariant();
                    if (name.StartsWith("#")) name = "color";

                    // 文字そのものにならない単発タグは無視
                    if (name == "br" || name == "sprite" || name == "space" || name == "page" || name == "nobr")
                    {
                        i = end + 1;
                        continue;
                    }

                    stack.Add(new System.Collections.Generic.KeyValuePair<string, string>(name, tag));
                    i = end + 1;
                    continue;
                }
            }

            // 見える文字：今開いているタグをそのまま記録
            var open = new System.Text.StringBuilder();
            var close = new System.Text.StringBuilder();
            foreach (var t in stack) open.Append(t.Value);
            for (int s = stack.Count - 1; s >= 0; s--) close.Append("</").Append(stack[s].Key).Append('>');

            result.Add(new CharStyle { open = open.ToString(), close = close.ToString() });
            vis.Append(raw[i]);
            i++;
        }

        visible = vis.ToString();
        return result;
    }

    /// <summary>各文字の位置とアルファを更新。まだ再生中なら true</summary>
    private bool ApplyAnimation()
    {
        if (_tmp == null) return false;

        // 毎フレームメッシュを作り直してから頂点を動かす（累積しないように）
        _tmp.ForceMeshUpdate();
        var textInfo = _tmp.textInfo;

        float fadeOutStart = GetMotionDuration() + holdTime;
        float charEnd = fadeOutStart + fadeOutDuration;
        bool anyActive = false;

        for (int i = 0; i < textInfo.characterCount; i++)
        {
            var info = textInfo.characterInfo[i];
            if (!info.isVisible) continue;

            // 「+」が先、少し遅れて数字が順番に出る
            float delay = (i == 0) ? 0f : plusToFirstDigitDelay + (i - 1) * digitInterval;
            float t = _timer - delay;

            float y, alpha;
            if (t < 0f)
            {
                y = 0f;
                alpha = 0f;
                anyActive = true;
            }
            else if (t >= charEnd)
            {
                y = 0f;
                alpha = 0f;
            }
            else
            {
                anyActive = true;
                y = EvaluateBounce(t);

                float aIn = fadeInDuration > 0f ? Mathf.Clamp01(t / fadeInDuration) : 1f;
                float aOut = 1f;
                if (t > fadeOutStart)
                    aOut = fadeOutDuration > 0f ? 1f - Mathf.Clamp01((t - fadeOutStart) / fadeOutDuration) : 0f;
                alpha = aIn * aOut;
            }

            int mi = info.materialReferenceIndex;
            int vi = info.vertexIndex;
            Vector3[] verts = textInfo.meshInfo[mi].vertices;
            Color32[] cols = textInfo.meshInfo[mi].colors32;
            Vector3 offset = new Vector3(0f, y, 0f);

            for (int j = 0; j < 4; j++)
            {
                verts[vi + j] += offset;

                // グラデーションの色はそのまま、アルファだけ掛ける
                Color32 c = cols[vi + j];
                c.a = (byte)Mathf.RoundToInt(c.a * alpha);
                cols[vi + j] = c;
            }
        }

        _tmp.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        return anyActive;
    }

    /// <summary>
    /// バウンドの高さ（0が元の位置）。
    /// 0 → 上に bounceHeights[0] → 0 → 上に bounceHeights[1] → 0 … と順に跳ねる。
    /// </summary>
    private float EvaluateBounce(float t)
    {
        if (bounceHeights == null || bounceHeights.Length == 0) return 0f;

        float start = 0f;
        for (int i = 0; i < bounceHeights.Length; i++)
        {
            float duration = GetBounceDuration(i);
            if (duration <= 0f) continue;

            if (t < start + duration)
            {
                float u = (t - start) / duration;
                return bounceHeights[i] * 4f * u * (1f - u); // 0 → 山なり → 0
            }
            start += duration;
        }
        return 0f;
    }

    /// <summary>i 回目のバウンドにかかる時間</summary>
    private float GetBounceDuration(int index)
    {
        if (!scaleDurationByHeight || bounceHeights[0] <= 0f)
            return bounceDuration;

        // 高さが低いほど短い時間（重力で跳ねる動きに近い）
        float ratio = Mathf.Clamp01(bounceHeights[index] / bounceHeights[0]);
        return bounceDuration * Mathf.Sqrt(ratio);
    }

    /// <summary>全バウンドにかかる時間の合計</summary>
    private float GetMotionDuration()
    {
        if (bounceHeights == null) return 0f;

        float total = 0f;
        for (int i = 0; i < bounceHeights.Length; i++)
            total += GetBounceDuration(i);
        return total;
    }
}

#if UNITY_EDITOR
/// <summary>
/// インスペクター表示用（同じファイル内なので Editor フォルダは不要）。
///   Test: Points と見た目（フォント・色・アウトラインなど）を表示
///   Game: Points Source Text だけを表示（見た目はそのTMPから取得）
/// </summary>
[CustomEditor(typeof(PointBounceAnimation))]
public class PointBounceAnimationInspector : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        bool isGame = serializedObject.FindProperty("mode").enumValueIndex == (int)PopupSourceMode.Game;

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

            // 合計ポイントへの加算が OFF のときは、関連する項目を隠す
            bool addTotal = serializedObject.FindProperty("addToTotal").boolValue;
            if (!addTotal && (prop.name == "totalScoreText" || prop.name == "totalBounceTarget" ||
                              prop.name == "totalFormat" || prop.name == "totalAddDelay" ||
                              prop.name == "totalBounceHeightScale"))
                continue;

            if (prop.name == "points" && isGame) continue;
            if (prop.name == "pointsSourceText" && !isGame) continue;

            if (isGame && (prop.name == "font" || prop.name == "fontSize" || prop.name == "textColor" ||
                           prop.name == "outlineColor" || prop.name == "outlineWidth" || prop.name == "letterSpacing"))
                continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif