using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ の点数の表示(全員の端末で動く)。MG_CameraCenter の ScoreCanvas に付ける。
///
///   画面の四隅の点数パネル : 各プレイヤーの合計点を出す。いない人の枠は隠す
///   得点の「+N」          : 「得点」の出来事が届いたら、写真に写っているその人の頭の上に「+N」を出し、
///                            四隅の合計点へ飛ばして足す(PointGainGroup / PointGainAnimation の演出)
///
/// 点数そのものはサーバー(CameraCenterMinigame)が決めて、全員に同期している。
/// 演出で足した数字と、サーバーから届く本当の合計がずれないように、演出が終わったら本当の合計にそろえ直す
/// (途中から参加した人や、演出の途中で次のラウンドに進んだときも、正しい合計になるように)。
///
/// 隠すときは SetActive(false) ではなく、CanvasGroup で透明にする。
/// (背景の角丸を描く ProceduralUIComponent は、一度オフ→オンにすると角丸の見た目が戻らず、白い四角になってしまうため)
/// </summary>
public class CameraCenterScoreUI : MonoBehaviour
{
    [Header("四隅の点数パネル")]
    [Tooltip("合計点の文字。上から 1P, 2P, 3P, 4P の順")]
    [SerializeField] private PointCounter[] counters = new PointCounter[4];

    [Tooltip("いない人の枠を隠すときに消すもの(Player1〜Player4 のパネル)。上から 1P, 2P, 3P, 4P の順")]
    [SerializeField] private GameObject[] panels = new GameObject[4];

    [Header("得点の演出(+N)")]
    [Tooltip("4人分の「+N」の演出をまとめたもの。players は 1P, 2P, 3P, 4P の順にする")]
    [SerializeField] private PointGainGroup gainGroup;

    [Tooltip("この端末で撮った写真を持っている係(写真のどこに誰が写ったかを使う)")]
    [SerializeField] private CameraCenterRoundView roundView;

    [Tooltip("写真を表示している係(写真が画面のどこに出ているかを使う)")]
    [SerializeField] private CameraCenterPhotoView photoView;

    [Tooltip("「+N」を出してから、合計点をサーバーの本当の値にそろえ直すまでの秒数。" +
             "演出(出る → 止まる → 飛ぶ → 合計点が跳ねる。約2.4秒)が終わるより少し長くする")]
    [SerializeField, Min(0f)] private float syncDelaySeconds = 2.5f;

    // 「+N」を出す位置の目印(人数分。写真の上の頭の位置に動かして、演出にキャラクターの位置として渡す)
    private RectTransform[] anchors = new RectTransform[0];

    // panels を透明にするためのもの(Awake で panels に付ける)
    private CanvasGroup[] panelGroups = new CanvasGroup[0];

    // 届いたけれど、まだ演出を出していない得点(同じフレームに届いた人の分をまとめて出す)
    private int[] pendingPoints = new int[0];
    private bool hasPending;

    // 演出中の人は、この時刻まで合計点を書き換えない(-1 = 演出中ではない)
    private float[] animatingUntil = new float[0];

    // ===== ほかのスクリプトへの知らせ(音など。この端末の画面の演出に合わせて呼ばれる) =====

    /// <summary>「+N」が出た(1人以上。0点の人しかいないラウンドでは呼ばれない)</summary>
    public event System.Action PointsShown;

    private void Awake()
    {
        int count = panels.Length;
        panelGroups = new CanvasGroup[count];
        anchors = new RectTransform[count];
        pendingPoints = new int[count];
        animatingUntil = new float[count];

        for (int i = 0; i < count; i++)
        {
            animatingUntil[i] = -1f;

            if (panels[i] != null)
            {
                panelGroups[i] = panels[i].GetComponent<CanvasGroup>();
                if (panelGroups[i] == null) { panelGroups[i] = panels[i].AddComponent<CanvasGroup>(); }
            }

            // 「+N」を出す位置の目印を作る(見た目は無い、ただの位置)
            GameObject anchor = new GameObject($"PointAnchor{i + 1}P", typeof(RectTransform));
            anchors[i] = (RectTransform)anchor.transform;
            anchors[i].SetParent(transform, false);
        }

        // 合計点の文字は、演出(PointGainAnimation)が書き換えるので、確認用のキー操作は切っておく
        foreach (PointCounter counter in counters)
        {
            if (counter != null) { counter.useUpArrowTest = false; }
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
    }

    private void Start()
    {
        ShowAllScores();
    }

    private void Update()
    {
        // 演出が終わった人の合計点を、サーバーの本当の値にそろえる
        for (int slot = 0; slot < animatingUntil.Length; slot++)
        {
            if (animatingUntil[slot] >= 0f && Time.time >= animatingUntil[slot])
            {
                animatingUntil[slot] = -1f;
                SyncTotal(slot);
            }
        }
    }

    private void LateUpdate()
    {
        // このフレームに届いた得点を、まとめて演出に出す(全員の「+N」が同時に出るように)
        if (hasPending)
        {
            hasPending = false;
            PlayPendingPoints();
        }
    }

    // 「得点」の出来事 → その人の得点を覚えておく(このフレームの終わりにまとめて出す)
    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName != CameraCenterMinigame.ScoreEventName) { return; }
        if (slot < 0 || slot >= pendingPoints.Length) { return; }

        pendingPoints[slot] = value.IntValue;
        hasPending = true;
    }

    // 誰かの点数が変わった → 演出中でなければ、その人の合計点をそろえる
    // (演出中は、飛んできた数字が足されるのを待つ。終わったら Update でそろえる)
    private void HandlePlayerValueChanged(int slot, float delta, float newValue)
    {
        if (slot < 0 || slot >= animatingUntil.Length) { return; }
        if (animatingUntil[slot] >= 0f) { return; }

        // サーバーは「点数を足す → 得点の出来事を送る」の順なので、点数の変化が先に届く。
        // ここで合計を新しい値にすると、後から飛んでくる「+N」の分が二重に足されてしまうので、
        // ラウンドの終わり(撮影〜得点)の間は、すぐにはそろえずに演出を待つ
        // (演出が出なかったときも、syncDelaySeconds 後には Update でそろう)
        if (MinigameInfo.Phase == MinigamePhase.RoundEnd)
        {
            animatingUntil[slot] = Time.time + syncDelaySeconds;
            return;
        }
        SyncTotal(slot);
    }

    // 段階が変わった(参加者がそろった・ラウンドが始まった など) → 枠の表示と合計点を出し直す
    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        ShowAllScores();
    }

    // 覚えておいた得点で「+N」を出す。0点の人は出さない(PointGainGroup の skipZero)
    private void PlayPendingPoints()
    {
        if (gainGroup == null) { return; }

        int[] values = new int[pendingPoints.Length];
        Transform[] targets = new Transform[pendingPoints.Length];
        bool shownAny = false;
        for (int slot = 0; slot < pendingPoints.Length; slot++)
        {
            values[slot] = pendingPoints[slot];
            pendingPoints[slot] = 0;

            // 「+N」を出す位置 : 写真に写っているなら頭の上、写真が無ければその人の点数パネルの上
            targets[slot] = PlaceAnchor(slot) ? anchors[slot] : (panels[slot] != null ? panels[slot].transform : null);

            if (values[slot] != 0)
            {
                animatingUntil[slot] = Time.time + syncDelaySeconds;
                shownAny = true;
            }
        }

        gainGroup.SetCharacters(targets);
        gainGroup.PlayAll(values);

        if (shownAny) { PointsShown?.Invoke(); }
    }

    // 目印を、写真に写っているその人の頭の上に動かす。写真が出ていない・その人が写真に記録されていなければ false
    private bool PlaceAnchor(int slot)
    {
        if (roundView == null || photoView == null || !photoView.IsShowing) { return false; }

        CameraCenterPhoto photo = roundView.CurrentPhoto;
        RectTransform photoRect = photoView.PhotoRect;
        if (photo == null || photoRect == null) { return false; }

        foreach (CameraCenterPhoto.Subject subject in photo.Subjects)
        {
            if (subject.SlotIndex != slot) { continue; }

            // 写真の枠の四隅(左下・左上・右上・右下)から、写真の中の位置を画面の位置に直す
            Vector3[] corners = new Vector3[4];
            photoRect.GetWorldCorners(corners);
            Vector2 head = subject.HeadViewportPosition;
            // 写真の外(頭が写真の上にはみ出した人など)に出ないように、写真の中に収める
            float x = Mathf.Clamp01(head.x);
            float y = Mathf.Clamp01(head.y);
            anchors[slot].position = new Vector3(
                Mathf.Lerp(corners[0].x, corners[2].x, x),
                Mathf.Lerp(corners[0].y, corners[2].y, y),
                corners[0].z);
            return true;
        }
        return false;
    }

    // 今いる人の枠を出し、合計点を出し直す。いない人の枠は隠す
    private void ShowAllScores()
    {
        for (int slot = 0; slot < panelGroups.Length; slot++)
        {
            bool joined = MinigameInfo.IsActive && MinigameInfo.TryGetPlayerBySlot(slot, out _);
            if (panelGroups[slot] != null) { panelGroups[slot].alpha = joined ? 1f : 0f; }

            // 演出中の人は、飛んできた数字が足されるのを待つ
            if (animatingUntil[slot] < 0f) { SyncTotal(slot); }
        }
    }

    // その人の合計点を、サーバーの本当の値にそろえる(数字だけ書き換える。跳ねる演出はしない)
    private void SyncTotal(int slot)
    {
        if (!MinigameInfo.TryGetPlayerBySlot(slot, out MinigamePlayerState player)) { return; }
        int total = Mathf.RoundToInt(player.TotalValue);

        // 演出側が覚えている合計も同じ値にする(次の「+N」はこの値から足していく)
        PointGainAnimation gain = GetGainAnimation(slot);
        if (gain != null)
        {
            gain.ResetTotal(total);
        }
        else if (slot < counters.Length && counters[slot] != null)
        {
            counters[slot].SetCount(total);
        }

        // PointCounter が覚えている数字もそろえておく(文字は上で書き換え済み)
        if (slot < counters.Length && counters[slot] != null) { counters[slot].count = total; }
    }

    private PointGainAnimation GetGainAnimation(int slot)
    {
        if (gainGroup == null || slot < 0 || slot >= gainGroup.players.Length) { return null; }
        return gainGroup.players[slot];
    }
}
