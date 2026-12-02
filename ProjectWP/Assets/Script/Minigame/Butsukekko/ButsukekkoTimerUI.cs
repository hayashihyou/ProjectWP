using TMPro;
using UnityEngine;

/// <summary>
/// 画面の中央上に残り時間を出し、決めた秒数になったら上へ動きながらフェードして消す。
/// MG_Butsukekko の ScoreCanvas > TimerPanel に付ける。
///
///   カウントダウン中 : 「45」(制限時間そのもの)を出しておく
///   プレイ中         : 残り時間を出す。hideAtSeconds になったら上へフェードして消える
///   それ以外         : 出さない
///
/// 残り時間は MinigameInfo.RemainingTime(全員の画面でそろう)を見ているだけなので、NetworkObject は不要。
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class ButsukekkoTimerUI : MonoBehaviour
{
    [Header("表示")]
    [Tooltip("残り時間の数字")]
    [SerializeField] private TMP_Text label;

    [Tooltip("カウントダウン中に出しておく秒数(MinigameBase の Round Time Limit と同じにする)")]
    [SerializeField] private int secondsBeforeStart = 45;

    [Header("消える")]
    [Tooltip("残りがこの秒数になったら消える。0 = 消さない")]
    [SerializeField] private float hideAtSeconds = 40f;

    [Tooltip("消えるまでにかける秒数")]
    [SerializeField] private float hideDuration = 0.4f;

    [Tooltip("消えるときに上へ動く距離(px)")]
    [SerializeField] private float hideMoveUp = 40f;

    private CanvasGroup group;
    private RectTransform rect;
    private Vector2 basePosition;
    private int shownSeconds = int.MinValue;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        rect = (RectTransform)transform;
        basePosition = rect.anchoredPosition;
        group.alpha = 0f;
    }

    private void Update()
    {
        MinigamePhase phase = MinigameInfo.Phase;

        if (phase == MinigamePhase.Countdown)
        {
            // スタート前 : 制限時間そのものを出しておく(「45秒から減る」と分かるように)
            Show(secondsBeforeStart, 1f, 0f);
            return;
        }

        float remaining = MinigameInfo.RemainingTime; // プレイ中でなければ -1
        if (phase != MinigamePhase.Playing || remaining < 0f)
        {
            group.alpha = 0f;
            return;
        }

        // 0.1秒残っていたら「1」と出す(0 になった瞬間に時間切れ)
        int seconds = Mathf.CeilToInt(remaining);

        // 消える秒数を過ぎた分だけ進める(0 = まだ見える、1 = 消えきった)
        float hideProgress = 0f;
        if (hideAtSeconds > 0f && remaining <= hideAtSeconds)
        {
            hideProgress = Mathf.Clamp01((hideAtSeconds - remaining) / Mathf.Max(0.0001f, hideDuration));
            seconds = Mathf.CeilToInt(hideAtSeconds); // 消えている途中は数字を変えない(「40」のまま上へ消える)
        }

        // だんだんゆっくりになる動き(最初が速い)で、上へ動きながら透明にする
        float eased = 1f - (1f - hideProgress) * (1f - hideProgress);
        Show(seconds, 1f - eased, hideMoveUp * eased);
    }

    private void Show(int seconds, float alpha, float moveUp)
    {
        group.alpha = alpha;
        rect.anchoredPosition = basePosition + Vector2.up * moveUp;

        if (seconds == shownSeconds) { return; } // 変わったときだけ書き換える
        shownSeconds = seconds;
        if (label != null) { label.text = seconds.ToString(); }
    }
}
