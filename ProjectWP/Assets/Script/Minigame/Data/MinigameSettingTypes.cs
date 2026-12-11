/*
 * MinigameSettingTypes.cs
 * MinigameBaseのインスペクターで選ぶ設定の種類をまとめたファイル
 */


/// <summary>
/// プレイヤーの値が何を表すか。表示に使う 
/// </summary>
public enum MinigameValueKind : byte
{
    Score,  // 得点
    Time,   // 時間
    Count   // 回数、個数
}

/// <summary>
/// 勝利条件について 
/// </summary>
public enum MinigameWinOrder : byte
{
    HigherIsBetter, // 大きいほど勝ち
    LowerIsBetter   // 小さいほど勝ち
}

/// <summary>
/// ラウンドの値のまとめ方
/// </summary>
public enum MinigameRoundAggregation : byte
{
    Sum,        // 全ラウンドの合計
    Best,       // 一番良かったラウンドの値
    Last,       // 最後のラウンドの値
    RankPoints  // ラウンドごとの順位を勝ち点に変えて合計
}

/// <summary>
/// 結果画面の後にホストが選ぶ次の行先
/// </summary>
public enum MinigameNextAction : byte
{
    Retry,          // もう一度プレイ
    ToStageSelect,  // ステージ選択へ
    ToTitle         // タイトルへ(部屋を解散)
}

/// <summary>
/// 準備確認(全員が「準備OK」を押すまで待つ)をいつ行うか
/// </summary>
public enum MinigameReadyTiming : byte
{
    BeforeFirstCountdown,   // イントロと1ラウンド目の開始演出の後、最初のカウントダウンの直前(ルールや目標を見てから押せる)
    BeforeIntro,            // シーンが明るくなってすぐ(イントロの前)
    AfterIntro              // イントロの後、1ラウンド目の開始演出の前(演出 → 準備 → ラウンド表示 の順にしたいとき)
                            // 後から足したので最後に置いている(途中に入れると、インスペクターに保存済みの値がずれるため)
}