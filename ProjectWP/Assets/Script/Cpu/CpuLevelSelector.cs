using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 待機所で、1つの枠の CPU の強さを選ぶ部品( ◀ つよい ▶ )。
///
/// 操作:
///   クリック・タップ     : ◀▶ を押す
///   パッド・キーボード   : この部品を選んだ状態で左右(左スティック・十字キー・矢印キー)
///                          上下、または決定ボタンで、次の CPU → ゲームスタート へ移る
///
/// ◀▶ は、いつも外側へ広がるように動いて「左右に変えられる」ことを伝える。変えた方向の矢印は大きく跳ねる。
/// 端まで行ってそれ以上変えられない側の矢印は、薄くなって止まる。
/// 真ん中の箱は、強さが変わった瞬間だけ動く(文字が押した方向からすべり込み、箱が少しふくらむ)。
/// 値の変化を見て動かすので、◀▶ が出ない参加者の画面でも同じように動く。
/// 値は持たず、操作されたことを CpuSetupUI に知らせるだけ。
/// </summary>
public class CpuLevelSelector : Selectable, ISubmitHandler
{
    [Header("部品")]
    [SerializeField] private TMP_Text levelLabel;
    [SerializeField] private Button leftButton;
    [SerializeField] private Button rightButton;
    [Tooltip("動かす矢印の絵(◀)。押せる範囲(ボタン)は動かさず、絵だけを動かす")]
    [SerializeField] private RectTransform leftArrow;
    [SerializeField] private RectTransform rightArrow;

    [Header("矢印のアニメーション")]
    [Tooltip("外側へ広がって戻るまでの秒数")]
    [SerializeField] private float spreadSeconds = 1.1f;
    [Tooltip("外側へ広がる幅")]
    [SerializeField] private float spreadDistance = 12f;
    [Tooltip("広がったときの大きさ(1 = そのまま)")]
    [SerializeField] private float spreadScale = 1.12f;
    [Tooltip("強さを変えたとき、その方向の矢印が跳ねる秒数")]
    [SerializeField] private float kickSeconds = 0.22f;
    [Tooltip("強さを変えたとき、その方向の矢印がさらに外へ跳ねる幅")]
    [SerializeField] private float kickDistance = 16f;

    [Header("強さが変わった瞬間のアニメーション")]
    [Tooltip("文字がすべり込んで、箱がふくらんで戻るまでの秒数")]
    [SerializeField] private float changeSeconds = 0.2f;
    [Tooltip("文字がすべり込んでくる距離")]
    [SerializeField] private float labelSlideDistance = 40f;
    [Tooltip("いちばんふくらんだときの箱の大きさ(1 = そのまま)")]
    [SerializeField] private float boxPopScale = 1.08f;

    /// <summary>左右に動かされたとき(-1 = ◀、1 = ▶)</summary>
    public event Action<int> LevelChangeRequested;

    // 跳ねる動きの残り秒数
    private float leftKick;
    private float rightKick;

    // 今表示している強さ。null = 表示されたばかり(最初の1回は動かさない)
    private CpuLevel? shownLevel;

    // 強さが変わったときの動きの残り秒数と、文字がすべり込んでくる側(1 = 右から、-1 = 左から)
    private float changeRemaining;
    private float changeDirection;
    private Vector2 labelBasePosition;

    protected override void Awake()
    {
        base.Awake();
        if (!Application.isPlaying) return; // Selectable はエディター上でも動くため

        labelBasePosition = levelLabel.rectTransform.anchoredPosition;
        leftButton.onClick.AddListener(() => OnArrowClicked(-1));
        rightButton.onClick.AddListener(() => OnArrowClicked(1));
    }

    // 隠れたら動きを忘れる(次に出てきたとき、途中の位置で止まっていたり、いきなり動いたりしないように)
    protected override void OnDisable()
    {
        base.OnDisable();
        if (!Application.isPlaying) return;

        shownLevel = null;
        changeRemaining = 0f;
        AnimateChange();
    }

    /// <summary>表示する強さと、操作できるか(ホストだけ true)、左右それぞれにまだ変えられるかを反映する</summary>
    public void Show(CpuLevel level, bool canEdit, bool canGoLeft, bool canGoRight)
    {
        if (shownLevel.HasValue && shownLevel.Value != level)
        {
            changeDirection = level > shownLevel.Value ? 1f : -1f;
            changeRemaining = changeSeconds;
        }
        shownLevel = level;

        levelLabel.text = level.ToLabel();
        interactable = canEdit;
        leftButton.gameObject.SetActive(canEdit);
        rightButton.gameObject.SetActive(canEdit);
        leftButton.interactable = canGoLeft;
        rightButton.interactable = canGoRight;
    }

    /// <summary>上下で移る先を決める</summary>
    public void SetNeighbors(Selectable up, Selectable down)
    {
        navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down };
    }

    // 左右は「強さの変更」、上下は「次の部品へ移る」
    public override void OnMove(AxisEventData eventData)
    {
        if (!IsInteractable()) return;

        switch (eventData.moveDir)
        {
            case MoveDirection.Left:
                MoveLevel(-1);
                break;
            case MoveDirection.Right:
                MoveLevel(1);
                break;
            default:
                base.OnMove(eventData);
                break;
        }
    }

    // パッド・キーボードで左右に動かしたとき。端で止まっているときは「押せない」音だけ鳴らす
    private void MoveLevel(int direction)
    {
        Button button = direction < 0 ? leftButton : rightButton;
        if (!button.interactable)
        {
            SoundManager.Instance.PlaySe(ButtonSound.DefaultDisabledId);
            return;
        }

        RequestChange(direction);
        PlayDecideSound();
    }

    // 決定ボタンでも次へ進めるようにする
    public void OnSubmit(BaseEventData eventData)
    {
        Selectable next = navigation.selectOnDown;
        if (next == null) return;

        next.Select();
        PlayDecideSound();
    }

    private void OnArrowClicked(int direction)
    {
        // クリックの後にパッドを触っても、この部品の続きから操作できるようにする
        Select();
        RequestChange(direction);
        // 音は ButtonSound が鳴らす(シーンの Button には自動で付く)
    }

    private void RequestChange(int direction)
    {
        if (direction < 0) leftKick = kickSeconds;
        else rightKick = kickSeconds;

        LevelChangeRequested?.Invoke(direction);
    }

    private static void PlayDecideSound() => SoundManager.Instance.PlaySe(ButtonSound.DefaultDecideId);

    private void Update()
    {
        if (!Application.isPlaying) return;

        leftKick = Mathf.Max(0f, leftKick - Time.unscaledDeltaTime);
        rightKick = Mathf.Max(0f, rightKick - Time.unscaledDeltaTime);

        changeRemaining = Mathf.Max(0f, changeRemaining - Time.unscaledDeltaTime);
        AnimateChange();

        // 0 → 1 → 0 をなめらかに繰り返す。全部の枠が同じ時計を見るので、動きがそろう
        float spread = (1f - Mathf.Cos(Time.unscaledTime / spreadSeconds * Mathf.PI * 2f)) * 0.5f;
        AnimateArrow(leftArrow, -1f, leftButton.interactable ? spread : 0f, leftKick);
        AnimateArrow(rightArrow, 1f, rightButton.interactable ? spread : 0f, rightKick);
    }

    // 強さが変わった瞬間の、文字と箱の動き。残り秒数が 0 なら、元の位置・大きさになる
    private void AnimateChange()
    {
        float rest = changeRemaining / changeSeconds; // 1 → 0

        // 最初に速く、最後はゆっくり止まる
        float slide = rest * rest;
        levelLabel.rectTransform.anchoredPosition = labelBasePosition + Vector2.right * (changeDirection * labelSlideDistance * slide);
        levelLabel.alpha = 1f - slide;

        float pop = Mathf.Sin(rest * Mathf.PI); // 0 → 1 → 0
        targetGraphic.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, boxPopScale, pop);
    }

    /// <param name="outward">外側の向き(左の矢印は -1、右は 1)</param>
    private void AnimateArrow(RectTransform arrow, float outward, float spread, float kick)
    {
        float kickRate = kick / kickSeconds;
        arrow.anchoredPosition = new Vector2(outward * (spread * spreadDistance + kickRate * kickDistance), 0f);

        // 左の矢印は、右向きの絵を裏返して使う
        float scale = Mathf.Lerp(1f, spreadScale, Mathf.Max(spread, kickRate));
        arrow.localScale = new Vector3(outward * scale, scale, 1f);
    }
}
