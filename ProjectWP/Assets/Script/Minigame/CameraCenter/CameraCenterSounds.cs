using System.Collections;
using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ 固有の音を鳴らす。MG_CameraCenter の「CameraCenterSounds」オブジェクトに付ける。
/// スタート・フィニッシュ・タイムアップは全ミニゲーム共通なので、MinigameBase が鳴らしている(ここでは鳴らさない)。
/// BGM は SceneBgm の表で、シーンに入ったときに自動で流れる。パンチの音は PlayerPunchSounds が鳴らす。
///
/// 流れと音
///   「撮影」の出来事        → シャッターの音(全員の端末で鳴る)
///   「+N」が出た            → スコア表示の音(CameraCenterScoreUI の知らせ。1ラウンドに1回)
///   (「+N」が合計点に着いたときの音は、無しに決まった)
///
/// 得点の音は、この端末の画面の演出(CameraCenterScoreUI)に合わせて鳴らす。
/// MinigameInfo と画面の演出を聞くだけなので、NetworkObject は不要。
/// </summary>
public class CameraCenterSounds : MonoBehaviour
{
    [Header("音(SoundLibrary のID。空欄 = 鳴らさない)")]
    [SerializeField] private string shutterId = "CameraCenter_Shutter";
    [SerializeField] private string scoreShowId = "CameraCenter_ScoreShow";

    [Header("つなぐ相手")]
    [Tooltip("得点の表示(ScoreCanvas に付いている)。「+N」が出たの知らせをもらう")]
    [SerializeField] private CameraCenterScoreUI scoreUI;

    [Header("タイミング")]
    [Tooltip("「撮影」の出来事からシャッターの音を鳴らすまでの秒数。画面が白く光るのに合わせたいときに増やす")]
    [SerializeField, Min(0f)] private float shutterDelay = 0f;

    // イベントは OnEnable で登録して、OnDisable で外す(MinigameInfo の決まり)
    private void OnEnable()
    {
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
        if (scoreUI != null) { scoreUI.PointsShown += HandlePointsShown; }
    }

    private void OnDisable()
    {
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        if (scoreUI != null) { scoreUI.PointsShown -= HandlePointsShown; }
        StopAllCoroutines();
    }

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName == CameraCenterMinigame.ShutterEventName)
        {
            if (shutterDelay > 0f) { StartCoroutine(PlayAfter(shutterDelay, shutterId)); }
            else { Play(shutterId); }
        }
    }

    private void HandlePointsShown()
    {
        Play(scoreShowId);
    }

    private IEnumerator PlayAfter(float seconds, string id)
    {
        // 音の時間は SoundManager と同じく実時間で数える(処理が重くてゲーム時間が遅れても、ずれないように)
        yield return new WaitForSecondsRealtime(seconds);
        Play(id);
    }

    private static void Play(string id)
    {
        if (!string.IsNullOrEmpty(id)) { SoundManager.Instance.PlaySe(id); }
    }
}
