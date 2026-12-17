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

    [Header("表示位置（キャラの位置に出す）")]
    [Tooltip("数字を出す対象のキャラ（3Dオブジェクトでも、UI の RectTransform でもOK）。未設定ならこのオブジェクトの位置に出る。\nラウンドごとにキャラが変わる場合は SetCharacter() で差し替える")]
    public Transform characterTarget;
    [Tooltip("3Dキャラを指定した場合に使うカメラ。未設定なら Camera.main")]
    public Camera worldCamera;
    [Tooltip("キャラの位置からのずれ（px）。頭の上に出したいときは Y をプラスにする")]
    public Vector2 characterOffset = new Vector2(0f, 80f);

    [Header("合計ポイントへ飛ばす")]
    [Tooltip("ON にすると、出現後に消える代わりに合計ポイントへ飛んで加算される")]
    public bool enableFly = false;
    [Tooltip("飛び先（合計ポイント表示の位置）")]
    public RectTransform flyTarget;
    [Tooltip("合計ポイントの TMP。加算するとここの数字が増える")]
    public TMP_Text totalScoreText;
    [Tooltip("加算時にポンと跳ねさせる対象（枠など）。未設定なら合計ポイントの TMP 自体")]
    public Transform totalPunchTarget;
    [Tooltip("合計ポイントの表示形式。\"00\" なら 05 のように2桁表示")]
    public string totalFormat = "00";
    [Tooltip("飛ぶ前の溜め（縮んで膨らむ）の時間")]
    public float flyWindupDuration = 0.15f;
    [Tooltip("飛んでいる時間")]
    public float flyDuration = 0.5f;
    [Tooltip("文字ごとに飛び始めをずらす時間（0 で全部同時）")]
    public float flyStagger = 0.04f;
    [Tooltip("飛ぶ軌道の膨らみ（px）。0 で一直線")]
    public float flyArcHeight = 120f;
    [Tooltip("到着時のスケール")]
    public float flyEndScale = 0.35f;
    [Tooltip("合計ポイントがカウントアップする時間")]
    public float countUpDuration = 0.4f;
    [Tooltip("加算時に合計ポイントが跳ねる大きさ（倍率）")]
    public float totalPunchScale = 1.25f;
    [Tooltip("合計ポイントが跳ねる時間")]
    public float totalPunchDuration = 0.25f;

    [Header("その他")]
    public bool playOnStart = false;

    private readonly List<GameObject> _chars = new List<GameObject>();
    private readonly List<Coroutine> _running = new List<Coroutine>();

    // 飛行・加算用の状態
    private bool _flying;
    private float _flyStartTime;
    private int _charCount;
    private int _arrived;
    private int _total;
    private int _pendingAdd;
    private bool _hasPending;
    private Coroutine _countRoutine;
    private Vector3 _punchOrigScale = Vector3.one;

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

        // 合計ポイントの現在値を読み取る / 跳ねる対象の元スケールを覚える
        if (totalScoreText != null) _total = ParseInt(totalScoreText.text);
        var punch = GetPunchTarget();
        if (punch != null) _punchOrigScale = punch.localScale;
    }

    private Transform GetPunchTarget()
    {
        if (totalPunchTarget != null) return totalPunchTarget;
        return totalScoreText != null ? totalScoreText.transform : null;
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

    private void Start()
    {
        if (playOnStart) Play();
    }

    /// <summary>PointGainGroup に登録されている場合は、グループ側がキーを受け付けるので個別の再生キーは無効にする</summary>
    [HideInInspector] public bool keyHandledByGroup;

    private void Update()
    {
        if (!keyHandledByGroup && IsPlayKeyPressed()) Play();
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
        Clear(); // 前の演出が飛行中なら、ここで加算を確定させる

        MoveToCharacter(); // 再生した瞬間のキャラの位置を使う（アニメーション中は追従しない）

        _flying = enableFly && flyTarget != null && totalScoreText != null;
        if (enableFly && !_flying)
            Debug.LogWarning("[PointGainAnimation] 飛行が ON ですが Fly Target か Total Score Text が未設定です。", this);

        if (_flying)
        {
            _pendingAdd = value;
            _hasPending = true;
        }

        string text = (value >= 0 ? "+" : "-") + Mathf.Abs(value);
        BuildCharacters(text);
    }

    /// <summary>
    /// 出ている演出（数字・飛行中の文字）をすべて消す。
    /// 飛行の途中だった分は、合計ポイントに加算を確定させてから消える。
    /// </summary>
    public void StopAndClear()
    {
        Clear();
    }

    /// <summary>合計ポイントを指定の値に戻す（テストで繰り返し確認するときなど）</summary>
    public void ResetTotal(int value = 0)
    {
        Clear(); // 飛行中なら加算を確定させてから戻す

        if (_countRoutine != null)
        {
            StopCoroutine(_countRoutine);
            _countRoutine = null;
        }
        var punch = GetPunchTarget();
        if (punch != null) punch.localScale = _punchOrigScale;

        _total = value;
        if (totalScoreText != null) totalScoreText.text = _total.ToString(totalFormat);
    }

    /// <summary>ラウンドごとにキャラが変わるときに差し替える（次の再生から反映）</summary>
    public void SetCharacter(Transform character)
    {
        characterTarget = character;
    }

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
                Debug.LogWarning("[PointGainAnimation] 3Dキャラの位置変換に使うカメラが見つかりません。", this);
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

    private void Clear()
    {
        foreach (var c in _running)
            if (c != null) StopCoroutine(c);
        _running.Clear();

        foreach (var go in _chars)
            if (go != null) Destroy(go);
        _chars.Clear();

        // 飛行の途中で止められた場合も、獲得ポイントは必ず加算する
        if (_hasPending) CommitTotal(false);
    }

    /// <summary>獲得ポイントを合計に加算する。animate=true ならカウントアップ＋跳ねる</summary>
    private void CommitTotal(bool animate)
    {
        // 実行中のカウントアップがあれば、最終値にそろえて止める
        if (_countRoutine != null)
        {
            StopCoroutine(_countRoutine);
            _countRoutine = null;
            if (totalScoreText != null) totalScoreText.text = _total.ToString(totalFormat);
            var p = GetPunchTarget();
            if (p != null) p.localScale = _punchOrigScale;
        }

        int add = _pendingAdd;
        _pendingAdd = 0;
        _hasPending = false;

        if (totalScoreText == null) { _total += add; return; }

        int from = _total;
        _total += add;

        if (animate && gameObject.activeInHierarchy)
            _countRoutine = StartCoroutine(CountUp(from, _total));
        else
            totalScoreText.text = _total.ToString(totalFormat);
    }

    private IEnumerator CountUp(int from, int to)
    {
        var punch = GetPunchTarget();

        // 到着の瞬間にポンと跳ねさせる
        float t = 0f;
        float total = Mathf.Max(countUpDuration, totalPunchDuration);
        while (t < total)
        {
            t += Time.deltaTime;

            float k = Mathf.Clamp01(t / Mathf.Max(0.0001f, countUpDuration));
            int shown = Mathf.RoundToInt(Mathf.Lerp(from, to, k));
            totalScoreText.text = shown.ToString(totalFormat);

            if (punch != null)
            {
                float pk = Mathf.Clamp01(t / Mathf.Max(0.0001f, totalPunchDuration));
                float s = 1f + (totalPunchScale - 1f) * Mathf.Sin(pk * Mathf.PI); // 膨らんで戻る
                punch.localScale = _punchOrigScale * s;
            }
            yield return null;
        }

        totalScoreText.text = to.ToString(totalFormat);
        if (punch != null) punch.localScale = _punchOrigScale;
        _countRoutine = null;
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

        // ゲーム用：元の TMP に書かれたリッチテキスト（<size=30>+</size> など）を文字ごとに読み取る
        List<CharStyle> styles = null;
        bool sourceHasSign = false;
        if (useSource)
        {
            styles = ParseSourceStyles(pointsSourceText.text, out string visible);
            if (styles.Count == 0) styles = null;
            else sourceHasSign = visible.Length > 0 && (visible[0] == '+' || visible[0] == '-' || visible[0] == '＋' || visible[0] == '－');
        }
        var baselines = new List<float>();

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

            // この文字に対応する元のタグ（サイズ・色など）で包む。
            // 元の文字より桁が多いときは、最後の文字（数字）のスタイルを使う
            string charText = text[i].ToString();
            if (styles != null)
            {
                int idx = (i == 0) ? 0 : (sourceHasSign ? i : i - 1);
                idx = Mathf.Clamp(idx, 0, styles.Count - 1);
                charText = styles[idx].open + charText + styles[idx].close;
            }

            tmp.text = charText;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;

            float w = tmp.GetPreferredValues(charText).x;
            var rt = tmp.rectTransform;
            rt.sizeDelta = new Vector2(w, size * 1.3f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);

            // ベースライン（文字の下端の線）の位置を測る。サイズが違う文字を同じ線にそろえるため
            tmp.ForceMeshUpdate();
            baselines.Add(tmp.textInfo.characterCount > 0 ? tmp.textInfo.characterInfo[0].baseLine : 0f);

            tmps.Add(tmp);
            widths.Add(w);
            totalWidth += w;
            _chars.Add(go);
        }
        totalWidth += spacing * (text.Length - 1);

        // 飛行の開始時刻：全文字が出そろってから holdDuration 待つ
        _charCount = tmps.Count;
        _arrived = 0;
        float lastAppear = (tmps.Count > 1 ? plusToFirstDigitDelay + (tmps.Count - 2) * digitInterval : 0f)
                           + fadeDuration + bounceDuration * 2f;
        _flyStartTime = Time.time + lastAppear + holdDuration;

        // 2) 中央揃えで配置してアニメ開始
        float x = -totalWidth * 0.5f;
        float refBaseline = baselines.Count > 0 ? baselines[baselines.Count - 1] : 0f; // 最後の文字（数字）を基準にそろえる
        for (int i = 0; i < tmps.Count; i++)
        {
            var rt = tmps[i].rectTransform;
            Vector2 basePos = new Vector2(x + widths[i] * 0.5f, refBaseline - baselines[i]);
            x += widths[i] + spacing;

            float delay = (i == 0) ? 0f : plusToFirstDigitDelay + (i - 1) * digitInterval;
            _running.Add(StartCoroutine(AnimateChar(rt, tmps[i], basePos, delay, i)));
        }
    }

    // 元の TMP の1文字ぶんのタグ情報
    private struct CharStyle
    {
        public string open;   // 例: "<size=30>"
        public string close;  // 例: "</size>"
    }

    /// <summary>
    /// リッチテキストを読み取り、見える文字1つずつに「その文字にかかっているタグ」を対応づける。
    /// 例: "<size=30>+</size>5" → [ "+" : <size=30>…</size> ,  "5" : タグなし ]
    /// </summary>
    private static List<CharStyle> ParseSourceStyles(string raw, out string visible)
    {
        var result = new List<CharStyle>();
        var vis = new System.Text.StringBuilder();
        var stack = new List<KeyValuePair<string, string>>(); // (タグ名, 開きタグ全体)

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

                    stack.Add(new KeyValuePair<string, string>(name, tag));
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

    private IEnumerator AnimateChar(RectTransform rt, TMP_Text tmp, Vector2 basePos, float delay, int index)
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

        // --- 合計ポイントへ飛ぶ ---
        if (_flying)
        {
            float wait = _flyStartTime - Time.time + index * flyStagger;
            if (wait > 0f) yield return new WaitForSeconds(wait);

            yield return FlyToTotal(rt, basePos);

            _arrived++;
            if (_arrived >= _charCount && _hasPending) CommitTotal(true); // 全文字が着いたら加算
            yield break;
        }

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

    /// <summary>溜め → 弧を描いて合計ポイントへ飛ぶ</summary>
    private IEnumerator FlyToTotal(RectTransform rt, Vector2 basePos)
    {
        var group = rt.GetComponent<CanvasGroup>();
        Transform parent = rt.parent;

        Vector3 startLocal = rt.localPosition;
        // 飛び先（合計ポイントの中心）を、この文字の親のローカル座標に変換
        Vector3 targetWorld = flyTarget.TransformPoint(flyTarget.rect.center);
        Vector3 targetLocal = parent.InverseTransformPoint(targetWorld);
        targetLocal.z = startLocal.z;
        // 文字の並びを保ったまま小さくまとまって着く
        Vector3 endLocal = targetLocal + new Vector3(basePos.x, basePos.y, 0f) * flyEndScale;

        // 弧の頂点（進行方向に直交、上向きに膨らませる）
        Vector3 dir = endLocal - startLocal;
        Vector3 perp = new Vector3(-dir.y, dir.x, 0f).normalized;
        if (perp.y < 0f) perp = -perp;
        Vector3 control = (startLocal + endLocal) * 0.5f + perp * flyArcHeight;

        // 溜め：少し縮んでから膨らむ
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.0001f, flyWindupDuration);
            float k = Mathf.Clamp01(t);
            float s = k < 0.5f ? Mathf.Lerp(1f, 0.85f, k * 2f) : Mathf.Lerp(0.85f, 1.15f, (k - 0.5f) * 2f);
            rt.localScale = Vector3.one * s;
            yield return null;
        }

        // 飛行：ゆっくり始まって加速する
        t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(0.0001f, flyDuration);
            float k = Mathf.Clamp01(t);
            float e = k * k;

            Vector3 p = (1f - e) * (1f - e) * startLocal + 2f * (1f - e) * e * control + e * e * endLocal;
            rt.localPosition = p;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one * Mathf.Lerp(1.15f, flyEndScale, e);
            if (group != null) group.alpha = 1f - Mathf.Clamp01((k - 0.8f) / 0.2f); // 終わり際に消える
            yield return null;
        }

        if (group != null) group.alpha = 0f;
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

            // 飛行が OFF のときは、飛行用の項目を隠す。ON のときは「消える」用の項目を隠す
            bool fly = serializedObject.FindProperty("enableFly").boolValue;
            if (!fly && (prop.name == "flyTarget" || prop.name == "totalScoreText" || prop.name == "totalPunchTarget" ||
                         prop.name == "totalFormat" || prop.name == "flyWindupDuration" || prop.name == "flyDuration" ||
                         prop.name == "flyStagger" || prop.name == "flyArcHeight" || prop.name == "flyEndScale" ||
                         prop.name == "countUpDuration" || prop.name == "totalPunchScale" || prop.name == "totalPunchDuration"))
                continue;
            if (fly && (prop.name == "autoFadeOut" || prop.name == "fadeOutDuration")) continue;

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