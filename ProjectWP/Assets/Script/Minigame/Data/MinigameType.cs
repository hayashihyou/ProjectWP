/// <summary>
/// ミニゲームの種類
/// </summary>
// 新しいミニゲームを追加する場合は、ここに追加してください。
public enum  MinigameType
{
    None,       // ミニゲーム未選択
    TometeJust, // 止めてジャスト！(タイマーを止めるミニゲーム)
    Butsukekko, // みんなでぶつけっこ(ボールをぶつけ合うミニゲーム)
    CameraCenter, // カメラの中心に写れ！(撮影の瞬間に写真の中心に近いほど得点)
}