using TMPro;
using UnityEngine;

/// <summary>
/// 【仮】残り時間を文字で出す。正式な時間UIができたら差し替える。
/// MG_Butsukekko の ScoreCanvas > TimeText(仮) に付ける。
/// プレイ中だけ「残り 45」のように出し、それ以外は消しておく
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class ButsukekkoTimeText : MonoBehaviour
{
    private TMP_Text label;
    private int shownSeconds = -1;

    private void Awake()
    {
        label = GetComponent<TMP_Text>();
        label.text = "";
    }

    private void Update()
    {
        float remaining = MinigameInfo.RemainingTime; // プレイ中でなければ -1

        // 0.1秒残っていたら「1」と出す(0 になった瞬間に時間切れ)
        int seconds = remaining < 0f ? -1 : Mathf.CeilToInt(remaining);
        if (seconds == shownSeconds) { return; } // 変わったときだけ書き換える

        shownSeconds = seconds;
        label.text = seconds < 0 ? "" : $"残り {seconds}";
    }
}
