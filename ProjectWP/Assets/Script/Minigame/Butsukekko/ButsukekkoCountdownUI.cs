using TMPro;
using UnityEngine;

/// <summary>
/// 残り数秒になったら、画面の真ん中に大きな数字を出す(5 → 4 → 3 → 2 → 1)。
/// 数字が変わるたびに「ポン」と大きく出て、元の大きさに縮む。0 になったら消す(後はフィニッシュ！が出る)。
/// MG_Butsukekko の ScoreCanvas > CountdownText に付ける。
///
/// 見た目(フォント・オレンジのグラデーション)は FinishText をコピーしてそろえている。
/// 残り時間は MinigameInfo.RemainingTime(全員の画面でそろう)を見ているだけなので、NetworkObject は不要。
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class ButsukekkoCountdownUI : MonoBehaviour
{
    [Header("いつから出すか")]
    [Tooltip("残りがこの秒数以下になったら数字を出す")]
    [SerializeField] private int startAtSeconds = 5;

    [Header("ポンと出る動き")]
    [Tooltip("出た瞬間の大きさ(倍)")]
    [SerializeField] private float popScale = 1.4f;

    [Tooltip("元の大きさに縮むまでの秒数")]
    [SerializeField] private float popDuration = 0.25f;

    [Header("音(SoundLibrary のID。空欄 = 鳴らさない)")]
    [SerializeField] private string tickSoundId = "Butsukekko_CountTick";

    private TMP_Text label;
    private Vector3 baseScale;
    private int shownSeconds = -1;
    private float popTimer = -1f; // -1 = 動いていない

    private void Awake()
    {
        label = GetComponent<TMP_Text>();
        baseScale = transform.localScale;
        label.text = "";
    }

    private void Update()
    {
        float remaining = MinigameInfo.RemainingTime; // プレイ中でなければ -1

        // 0.1秒残っていたら「1」と出す。範囲の外(残りが多い・0・プレイ中でない)は -1 = 出さない
        int seconds = Mathf.CeilToInt(remaining);
        if (remaining < 0f || seconds <= 0 || seconds > startAtSeconds) { seconds = -1; }

        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            label.text = seconds > 0 ? seconds.ToString() : "";
            if (seconds > 0)
            {
                popTimer = 0f;
                if (!string.IsNullOrEmpty(tickSoundId)) { SoundManager.Instance.PlaySe(tickSoundId); }
            }
        }

        // 大きく出て → だんだんゆっくり元の大きさに戻る
        if (popTimer >= 0f)
        {
            popTimer += Time.deltaTime;
            float t = Mathf.Clamp01(popTimer / Mathf.Max(0.0001f, popDuration));
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            transform.localScale = baseScale * Mathf.Lerp(popScale, 1f, eased);
            if (t >= 1f) { popTimer = -1f; }
        }
    }
}
