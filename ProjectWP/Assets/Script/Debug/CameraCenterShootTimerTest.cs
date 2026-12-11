using UnityEngine;

/// <summary>
/// テスト用 : カメラの中心に写れ！ で「撮影まであと○秒」を画面の上に出す。
/// 本番の見た目は UI 担当が作るので、それができたらシーンから外す。
/// </summary>
public class CameraCenterShootTimerTest : MonoBehaviour
{
    [Tooltip("文字の大きさ(画面の高さ 1080 のときのピクセル数。画面の大きさに合わせて拡大・縮小する)")]
    [SerializeField] private int fontSize = 56;

    private GUIStyle style;

    private void OnGUI()
    {
        // 操作できる時間(プレイ中)だけ出す。それ以外は -1 が返る
        float remaining = MinigameInfo.RemainingTime;
        if (MinigameInfo.Phase != MinigamePhase.Playing || remaining < 0f) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label);
            style.alignment = TextAnchor.UpperCenter;
            style.fontStyle = FontStyle.Bold;
        }
        style.fontSize = Mathf.RoundToInt(fontSize * Screen.height / 1080f);

        // 残り3秒からは赤くして、撮影が近いことを分かりやすくする
        style.normal.textColor = remaining <= 3f ? Color.red : Color.white;

        string text = string.Format("撮影まで {0} 秒", Mathf.CeilToInt(remaining));
        Rect area = new Rect(0f, Screen.height * 0.03f, Screen.width, style.fontSize * 1.5f);

        // 背景に溶けないよう、黒い影を少しずらして先に描く
        Color textColor = style.normal.textColor;
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(area.x + 3f, area.y + 3f, area.width, area.height), text, style);
        style.normal.textColor = textColor;
        GUI.Label(area, text, style);
    }
}
