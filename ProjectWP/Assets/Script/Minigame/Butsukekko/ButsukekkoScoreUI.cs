using System.Collections;
using UnityEngine;

/// <summary>
/// みんなでぶつけっこの点数を、画面の端の点数UI(PointCounter)と、机の上のスコア板(ButsukekkoScoreBoard)に出す。
/// MG_Butsukekko の ScoreCanvas(画面の端の点数UI)に付ける。
///
/// 点数が変わると、全員の端末で MinigameInfo.OnPlayerValueChanged が呼ばれるので、それを聞いて書き換えるだけ。
/// 点数そのものは ButsukekkoMinigame(サーバー)が決めている。
/// プレイヤーがいない枠のUIは隠す。
///
/// 隠すときは SetActive(false) ではなく、CanvasGroup で透明にする。
/// (背景の角丸を描く ProceduralUIComponent は、一度オフ→オンにすると角丸の見た目が戻らず、白い四角になってしまうため)
///
/// 「風」の出来事(ButsukekkoMinigame.WindEventName)が届いたら、点数を隠す。
///   画面の点数パネル : 回りながら画面の右へ飛ばされて消える
///   机の上のスコア板 : カードが舞い上がって飛んでいく(ButsukekkoScoreBoard.BlowAway)
/// ゲーム終了(GameEnd。フィニッシュ！の後の暗転中に変わる)で元に戻して、本当の点数を見せる。
/// 隠している間も点数の書き換えは続ける(戻したときに、最新の点数になっているように)。
/// </summary>
public class ButsukekkoScoreUI : MonoBehaviour
{
    [Tooltip("画面の端の点数の文字。上から 1P, 2P, 3P, 4P の順")]
    [SerializeField] private PointCounter[] counters = new PointCounter[4];

    [Tooltip("いない人の枠を隠すときに消すもの(Player1〜Player4 のパネル)。上から 1P, 2P, 3P, 4P の順")]
    [SerializeField] private GameObject[] panels = new GameObject[4];

    [Header("スマホ・タブレットのときの並び")]
    [Tooltip("スマホ・タブレットでは、点数パネルを全部画面の上に並べる(下の角はスティックとボタンで隠れるため)")]
    [SerializeField] private bool moveToTopOnTouchDevice = true;

    [Tooltip("上に並べるときの高さ(画面の上の端から。タイマーと同じ -38 にすると横一列にそろう)")]
    [SerializeField] private float touchTopY = -38f;

    [Tooltip("上に並べるときの横の位置(画面の真ん中から)。上から 1P, 2P, 3P, 4P の順。\n左右は PC のときと同じ側(1P・3P が左、2P・4P が右)。真ん中はタイマーがあるので空ける")]
    [SerializeField] private float[] touchPanelX = { -335f, 335f, -215f, 215f };

    [Header("風で飛ばされる(画面の点数パネル)")]
    [Tooltip("飛んでいって消えるまでの秒数")]
    [SerializeField] private float blowSeconds = 0.9f;

    [Tooltip("右へ飛ぶ距離(px)。画面の外まで行くようにする")]
    [SerializeField] private float blowDistance = 900f;

    [Tooltip("飛びながら上へ浮く高さ(px)")]
    [SerializeField] private float blowLift = 80f;

    [Tooltip("飛びながら回る角度(マイナス = 時計回り)")]
    [SerializeField] private float blowSpin = -540f;

    [Tooltip("風が画面の左から右へ通り過ぎる秒数。右にあるものほど、この分だけ遅れて飛ぶ")]
    [SerializeField] private float windSweepSeconds = 0.3f;

    [Header("点数を見せ直す(ゲーム終了のとき)")]
    [Tooltip("出た瞬間の大きさ(倍)")]
    [SerializeField] private float revealPopScale = 1.4f;

    [Tooltip("元の大きさに戻るまでの秒数")]
    [SerializeField] private float revealPopSeconds = 0.3f;

    // panels を透明にするためのもの(Awake で panels に付ける)
    private CanvasGroup[] panelGroups = new CanvasGroup[0];

    // 机の上のスコア板(シーンから自動で探す。ステージのプレハブの中にあるため)
    private ButsukekkoScoreBoard[] boards = new ButsukekkoScoreBoard[0];

    // パネルの元の位置・角度・大きさ(飛ばした後に戻すため)
    private RectTransform[] panelRects = new RectTransform[0];
    private Vector2[] panelPositions = new Vector2[0];
    private Quaternion[] panelRotations = new Quaternion[0];
    private Vector3[] panelScales = new Vector3[0];

    // 風で点数を隠している間 true
    private bool scoresHidden;

    private void Awake()
    {
        // スマホ・タブレットなら、先に上の並びにしておく(風で飛ばした後に戻す位置も、この並びになるように)
        if (moveToTopOnTouchDevice && TouchInput.IsTouchDevice) { ApplyTouchLayout(); }

        panelGroups = new CanvasGroup[panels.Length];
        panelRects = new RectTransform[panels.Length];
        panelPositions = new Vector2[panels.Length];
        panelRotations = new Quaternion[panels.Length];
        panelScales = new Vector3[panels.Length];
        for (int i = 0; i < panels.Length; i++)
        {
            if (panels[i] == null) { continue; }
            panelGroups[i] = panels[i].GetComponent<CanvasGroup>();
            if (panelGroups[i] == null) { panelGroups[i] = panels[i].AddComponent<CanvasGroup>(); }

            panelRects[i] = (RectTransform)panels[i].transform;
            panelPositions[i] = panelRects[i].anchoredPosition;
            panelRotations[i] = panelRects[i].localRotation;
            panelScales[i] = panelRects[i].localScale;
        }
    }

    // 点数パネルを画面の上の端に横一列で並べる(スマホ・タブレットのときだけ)。
    // 画面の縦横比が変わっても上の端にくっつくように、基準(アンカー)を画面の上の真ん中にする。
    // スマホのノッチ(画面の左右)にかかるときは、その分だけ内側へ寄せる
    private void ApplyTouchLayout()
    {
        const float PanelHalfWidth = 50f; // 点数パネル(scoreBack)の幅 100 の半分
        const float EdgeGap = 8f;         // 画面の端とのすき間

        RectTransform canvasRect = transform as RectTransform;
        float halfWidth = canvasRect != null && canvasRect.rect.width > 0f ? canvasRect.rect.width * 0.5f : 400f;

        // ノッチで隠れる幅(画面のピクセル → Canvas の基準の大きさに直す)
        Rect safe = Screen.safeArea;
        float toCanvas = Screen.width > 0 ? (halfWidth * 2f) / Screen.width : 1f;
        float leftInset = Mathf.Max(0f, safe.xMin) * toCanvas;
        float rightInset = Mathf.Max(0f, Screen.width - safe.xMax) * toCanvas;
        float[] placedX = new float[panels.Length];

        for (int i = 0; i < panels.Length && i < touchPanelX.Length; i++)
        {
            if (panels[i] == null) { continue; }
            RectTransform rect = (RectTransform)panels[i].transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);

            // DeviceUiScale で大きくなった分も含めた幅で、画面の端からはみ出さないようにする
            float panelHalf = PanelHalfWidth * Mathf.Abs(rect.localScale.x);
            float minX = -halfWidth + leftInset + panelHalf + EdgeGap;
            float maxX = halfWidth - rightInset - panelHalf - EdgeGap;
            float x = minX <= maxX ? Mathf.Clamp(touchPanelX[i], minX, maxX) : touchPanelX[i];

            // 内側のパネル(3P・4P)は、同じ側の外側のパネル(1P・2P)と重ならない所まで真ん中へ寄せる
            if (i >= 2 && panels[i - 2] != null)
            {
                float step = panelHalf * 2f + EdgeGap;
                x = touchPanelX[i] < 0f ? Mathf.Max(x, placedX[i - 2] + step) : Mathf.Min(x, placedX[i - 2] - step);
            }
            placedX[i] = x;
            rect.anchoredPosition = new Vector2(x, touchTopY);
        }
    }


    private void OnEnable()
    {
        MinigameInfo.OnPlayerValueChanged += HandlePlayerValueChanged;
        MinigameInfo.OnPhaseChanged += HandlePhaseChanged;
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
    }

    private void OnDisable()
    {
        MinigameInfo.OnPlayerValueChanged -= HandlePlayerValueChanged;
        MinigameInfo.OnPhaseChanged -= HandlePhaseChanged;
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        StopAllCoroutines();
    }

    private void Start()
    {
        boards = FindObjectsByType<ButsukekkoScoreBoard>(FindObjectsSortMode.None);
        ShowAllScores();
    }

    // 誰かの点数が変わった → その人の数字を書き換える
    private void HandlePlayerValueChanged(int slot, float delta, float newValue)
    {
        SetScore(slot, Mathf.RoundToInt(newValue));
    }

    // 段階が変わった(参加者がそろった・ラウンドが始まった など) → 全員分を出し直す
    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        // ゲーム終了(フィニッシュ！の後の暗転中) → 隠していた点数を見せる
        // 次のラウンドの準備・カウントダウン → 次のラウンドのために元に戻しておく(何ラウンドあっても大丈夫なように)
        bool reveal = phase == MinigamePhase.GameEnd;
        bool reset = phase == MinigamePhase.RoundReset || phase == MinigamePhase.Countdown;
        if (scoresHidden && (reveal || reset))
        {
            RestoreAll(reveal);
        }

        ShowAllScores();
    }

    // 「風」が吹いた → 点数を隠す
    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName == ButsukekkoMinigame.WindEventName) { BlowAwayAll(); }
    }

    // 画面の点数パネルと、机の上のスコア板を、風で飛ばす
    private void BlowAwayAll()
    {
        if (scoresHidden) { return; }
        scoresHidden = true;

        for (int i = 0; i < panelRects.Length; i++)
        {
            if (panelRects[i] == null || panelGroups[i] == null || panelGroups[i].alpha <= 0f) { continue; }
            StartCoroutine(BlowPanelRoutine(i, SweepDelay(panelRects[i].position)));
        }

        Camera cam = Camera.main;
        foreach (ButsukekkoScoreBoard board in boards)
        {
            if (board == null) { continue; }
            float delay = cam != null ? SweepDelay(cam.WorldToScreenPoint(board.transform.position)) : 0f;
            board.BlowAway(delay);
        }
    }

    // 画面の左にあるものほど早く、右にあるものほど遅く飛ぶ(風が左から右へ通り過ぎて見えるように)
    // (ScoreCanvas は Screen Space - Overlay なので、パネルの position はそのまま画面の座標)
    private float SweepDelay(Vector3 screenPosition)
    {
        return Mathf.Clamp01(screenPosition.x / Mathf.Max(1f, Screen.width)) * windSweepSeconds;
    }

    private IEnumerator BlowPanelRoutine(int i, float delay)
    {
        if (delay > 0f) { yield return new WaitForSeconds(delay); }

        RectTransform rect = panelRects[i];
        for (float t = 0f; t < blowSeconds; t += Time.deltaTime)
        {
            float k = t / blowSeconds;
            // 横へはだんだん速く(風に押される)、上へは最初にふわっと浮く
            rect.anchoredPosition = panelPositions[i] + new Vector2(blowDistance * k * k, blowLift * Mathf.Sin(k * Mathf.PI * 0.5f));
            rect.localRotation = panelRotations[i] * Quaternion.Euler(0f, 0f, blowSpin * k);
            // 最後の3割で透明にする(画面の外へ出きらなかったときも、ちゃんと消えるように)
            panelGroups[i].alpha = Mathf.Clamp01((1f - k) / 0.3f);
            yield return null;
        }
        panelGroups[i].alpha = 0f;
    }

    // 飛ばしたものを元に戻す。pop = true なら、パネルがポンと出る動きをつける
    private void RestoreAll(bool pop)
    {
        StopAllCoroutines();
        scoresHidden = false;

        for (int i = 0; i < panelRects.Length; i++)
        {
            if (panelRects[i] == null) { continue; }
            panelRects[i].anchoredPosition = panelPositions[i];
            panelRects[i].localRotation = panelRotations[i];
            panelRects[i].localScale = panelScales[i];
            if (pop) { StartCoroutine(PopPanelRoutine(i)); }
        }

        foreach (ButsukekkoScoreBoard board in boards)
        {
            if (board != null) { board.Restore(); }
        }
    }

    private IEnumerator PopPanelRoutine(int i)
    {
        RectTransform rect = panelRects[i];
        for (float t = 0f; t < revealPopSeconds; t += Time.deltaTime)
        {
            float k = t / revealPopSeconds;
            float eased = 1f - (1f - k) * (1f - k) * (1f - k); // 最初が速く、だんだんゆっくり
            rect.localScale = panelScales[i] * Mathf.Lerp(revealPopScale, 1f, eased);
            yield return null;
        }
        rect.localScale = panelScales[i];
    }

    // 今いる人の点数を全部出し直す。いない人の枠は隠す(風で隠している間は、誰の枠も出さない)
    private void ShowAllScores()
    {
        for (int slot = 0; slot < panelGroups.Length; slot++)
        {
            bool joined = MinigameInfo.IsActive && MinigameInfo.TryGetPlayerBySlot(slot, out _);
            if (panelGroups[slot] != null) { panelGroups[slot].alpha = joined && !scoresHidden ? 1f : 0f; }
        }

        if (!MinigameInfo.IsActive) { return; }
        foreach (MinigamePlayerState player in MinigameInfo.Players)
        {
            SetScore(player.SlotIndex, Mathf.RoundToInt(player.RoundValue));
        }
    }

    private void SetScore(int slot, int score)
    {
        if (slot >= 0 && slot < counters.Length && counters[slot] != null)
        {
            counters[slot].SetCount(score);
        }

        foreach (ButsukekkoScoreBoard board in boards)
        {
            if (board != null && board.SlotIndex == slot) { board.SetScore(score); }
        }
    }
}
