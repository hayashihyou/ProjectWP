using UnityEngine;

/// <summary>
/// みんなでぶつけっこ : ステージのボールを拾って相手に投げる。
/// 当てた人に1点(金の玉なら2点)。45秒で一番点が高い人の勝ち。
/// ボールは時間がたつと増える(ButsukekkoBallSpawner)
/// </summary>
[RequireComponent(typeof(ButsukekkoBallSpawner))]
public class ButsukekkoMinigame : MinigameBase
{
    [Header("得点")]
    [Tooltip("当てた人に入る点数")]
    [SerializeField] private int hitScore = 1;

    [Tooltip("金の玉を当てた人に入る点数")]
    [SerializeField] private int goldHitScore = 2;

    [Tooltip("当てられた人から引く点数。0 = 引かない")]
    [SerializeField] private int hitPenalty = 0;

    // 入力・UI・演出の担当と名前をそろえる(1文字でも違うと届かない)
    // 他のスクリプトからは ButsukekkoMinigame.ThrowEventName のように使うと打ち間違いがない
    public const string ThrowActionName = "Throw"; // 行動 : 投げるボタンが押された
    public const string ThrowEventName = "投げる";  // 出来事 : 誰かが投げ始めた(slot = 投げた人)
    public const string HitEventName = "ヒット";    // 出来事 : 誰かに当たった(値 = 当てた人の枠番号, slot = 当てられた人の枠番号)
    public const string GoldHitEventName = "金の玉ヒット"; // 出来事 : 金の玉が当たった(「ヒット」のあとに続けて届く。値・slot は「ヒット」と同じ)
    public const string WindEventName = "風";             // 出来事 : 風が吹き込んだ(点数の表示が飛ばされ、ボールが風に乗って飛んでくる)

    private ButsukekkoBallSpawner spawner;

    // このミニゲームの種類(MinigameType に追加済みの Butsukekko を返す)
    public override MinigameType Type => MinigameType.Butsukekko;

    // 1位の喜びアニメーションは、フィニッシュの直後ではなく、ゲーム終了で点数を見せた後に再生する
    // (風で点数を隠しているので、点数が出てから喜ぶ方が、誰が勝ったか分かりやすい)
    protected override bool CelebrateWinnerAfterGameEnd => true;


    private void Awake()
    {
        spawner = GetComponent<ButsukekkoBallSpawner>();
        spawner.OnServerWaveSpawned += HandleWaveSpawned;
    }

    public override void OnDestroy()
    {
        if (spawner != null) { spawner.OnServerWaveSpawned -= HandleWaveSpawned; }
        base.OnDestroy();
    }

    // ボールが出た(サーバーのみ) : 風に乗って飛んでくるボールなら、全員の画面で風の演出を出す
    // (点数の表示が飛ばされる・風の線と音。担当は ButsukekkoScoreUI と ButsukekkoWindEffect)
    private void HandleWaveSpawned(ButsukekkoBallSpawner.BallWave wave)
    {
        if (wave.blowInByWind) { ServerSendEvent(WindEventName); }
    }

    // ゲーム全体で1回だけ : 最初のボールを出しておく(カウントダウン中から見えるように)
    protected override void OnServerGameSetup()
    {
        spawner.ServerSpawnFirstBalls();
    }

    // プレイの始め : ボールを最初の位置に戻す
    protected override void OnServerRoundStart(int round)
    {
        foreach (ButsukekkoBall ball in ButsukekkoBall.All)
        {
            if (ball != null) { ball.ServerResetBall(); }
        }
    }

    // プレイ中 : 時間がたったらボールを増やす
    protected override void OnServerPlayUpdate(float deltaTime)
    {
        spawner.ServerUpdate(ElapsedTime);
    }

    // 次のラウンドの前 : 増えたボールを消して、最初のボールだけに戻す
    protected override void OnServerRoundReset(int nextRound)
    {
        spawner.ServerSpawnFirstBalls();
    }

    // 誰かが途中で抜けたとき : その人が持っていたボールを最初の位置に戻す
    // (持ち主のキャラクターが消えて、ボールが空中に止まったままにならないように)。点数はそのまま結果に残る
    protected override void OnServerPlayerLeft(int slot)
    {
        foreach (ButsukekkoBall ball in ButsukekkoBall.All)
        {
            if (ball != null && ball.State == ButsukekkoBall.BallState.Held && ball.HolderSlot == slot)
            {
                ball.ServerResetBall();
            }
        }
    }

    // ボタンが押されたとき : その人がボールを持っていれば投げる
    protected override void OnServerPlayerAction(int slot, string actionName, MinigameValue value, double pressedServerTime)
    {
        if (actionName != ThrowActionName) { return; }

        foreach (ButsukekkoBall ball in ButsukekkoBall.All)
        {
            if (ball == null || ball.HolderSlot != slot) { continue; }

            if (ball.ServerTryThrow())
            {
                // 全員の画面で、投げた人の投げるアニメーションを再生する
                ServerSendEvent(ThrowEventName, 0, slot);
            }
            return;
        }
    }

    /// <summary>
    /// ボールが当たったことを知らせる(サーバーでだけ有効)。ButsukekkoHitManager から呼ばれる。
    /// プレイ中以外、自分に当たった場合、枠番号が不正な場合は何もしない
    /// </summary>
    /// <param name="isGold">金の玉が当たったか(点数が goldHitScore になる)</param>
    public void ServerReportHit(int throwerSlot, int hitSlot, bool isGold)
    {
        if (!IsServer) { return; }
        if (Phase != MinigamePhase.Playing) { return; }
        if (throwerSlot < 0 || hitSlot < 0 || throwerSlot == hitSlot) { return; }

        int score = isGold ? goldHitScore : hitScore;
        if (score != 0) { ServerAddValue(throwerSlot, score); }
        if (hitPenalty != 0) { ServerAddValue(hitSlot, -hitPenalty); }

        // 演出・音の担当に「〇Pが△Pに当てた」を知らせる
        ServerSendEvent(HitEventName, throwerSlot, hitSlot);
        if (isGold) { ServerSendEvent(GoldHitEventName, throwerSlot, hitSlot); }

        Debug.Log($"[Butsukekko] {throwerSlot + 1}P が {hitSlot + 1}P に当てた(+{score}{(isGold ? " 金の玉" : "")})");
    }
}
