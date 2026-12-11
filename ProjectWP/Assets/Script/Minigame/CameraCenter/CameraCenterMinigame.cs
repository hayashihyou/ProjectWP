using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ : 撮影の瞬間に、写真の中心に近く写った人ほど点が入る。全5ラウンドの合計で勝ち負けを決める。
///
/// 流れ(インスペクターの「流れ」「演出」「ラウンド」「リセット」の設定と合わせて動く)
///   演出(イントロ) → 準備(ReadyTiming = AfterIntro) → スタート(1ラウンド目だけ) →
///   [ 争い(制限時間 = 撮影までの時間) → 撮影(カシャッ) → 全体表示(写真を見せる) → 得点UI(+N点) ] × 5
///   ラウンドの間は暗くせず、位置も戻さずに、その場から次の争いを続ける(Reset Between Rounds オフ)。
///   撮影する台はラウンドごとにランダムに変わる。
///   最後のラウンドだけ、得点の後に 写真を閉じる → フィニッシュ を出してから、そのままリザルトへ進む
///   (1位の喜び・最後の暗転はしない : Play Winner Celebration / Fade After Last Round オフ、Game End Seconds 0)
///   (シーンの MinigameStartFinish の Finish Event Name を「フィニッシュ」にして、ラウンドの終わりでは出さないようにしておく)
///
/// 写真は各端末が「撮影」の出来事を受け取った瞬間に自分で撮る(CameraCenterRoundView)。
/// 採点はサーバーが同じ瞬間に撮った採点用のデータ(画像なし)で行う。
/// </summary>
public class CameraCenterMinigame : MinigameBase
{
    [Header("撮影")]
    [Tooltip("写真を撮る係(PhotoSystem に付いている)")]
    [SerializeField] private CameraCenterPhotographer photographer;

    [Tooltip("撮影用カメラの台の切り替え係(PhotoCamera に付いている)")]
    [SerializeField] private CameraCenterCameraApplier cameraApplier;

    [Header("演出の時間(秒)")]
    [Tooltip("時間切れ(操作の終わり)から、シャッターを切るまでの間。キャラクターが止まって、全員の画面で位置がそろうのを待つ")]
    [SerializeField, Min(0f)] private float shutterDelaySeconds = 0.3f;

    [Tooltip("最後のラウンドだけ、写真を閉じてから「フィニッシュ」を出すまでの間")]
    [SerializeField, Min(0f)] private float finishDelaySeconds = 0.3f;

    [Tooltip("「フィニッシュ」を出してから、リザルトへ進む(暗くなる)までの間。フィニッシュの演出(約1.8秒)より長くする")]
    [SerializeField, Min(0f)] private float afterFinishSeconds = 2.0f;

    [Tooltip("シャッター(フラッシュ)から、写真を画面全体に出すまでの間")]
    [SerializeField, Min(0f)] private float photoRevealDelaySeconds = 0.8f;

    [Tooltip("写真を出してから、得点(+N点)を出すまでの間。写真をじっくり見せる時間")]
    [SerializeField, Min(0f)] private float scoreDelaySeconds = 2.0f;

    [Tooltip("得点を出してから、次のラウンドへ進む(暗くなる)までの間")]
    [SerializeField, Min(0f)] private float afterScoreSeconds = 2.5f;

    [Header("得点(仮)")]
    [Tooltip("写真に写った人を「中心に近い順」に並べたときの点数。1番近い人 = 先頭。写っていない人は 0点")]
    [SerializeField] private int[] centerRankScores = { 3, 2, 1, 0 };

    // 入力・UI・演出の担当と名前をそろえる(1文字でも違うと届かない)
    // 他のスクリプトからは CameraCenterMinigame.ShutterEventName のように使うと打ち間違いがない
    public const string StandInfoName = "撮影する台";      // 情報 : 今のラウンドで撮影する台の番号(0 = 台1)
    public const string StandEventName = "台決定";         // 出来事 : このラウンドで撮影する台が決まった(値 = 台の番号)
    public const string ShutterEventName = "撮影";         // 出来事 : シャッターを切った(値 = 台の番号)。各端末はこの瞬間に写真を撮る
    public const string RevealEventName = "全体表示";      // 出来事 : 撮った写真を画面全体に出す
    public const string ScoreEventName = "得点";           // 出来事 : このラウンドの得点(値 = 点数, slot = 誰の点数か)。0点の人にも届く
    public const string CloseEventName = "写真を閉じる";   // 出来事 : 写真を閉じる(最後のラウンドの後だけ。それ以外は次のラウンドの準備で閉じる)
    public const string FinishEventName = "フィニッシュ";  // 出来事 : 「フィニッシュ」を出す(最後のラウンドで、写真を閉じた後)。MinigameStartFinish が受け取る

    // 前のラウンドで使った台(同じ台が続かないようにする。-1 = まだない)
    private int previousStand = -1;

    // 今のラウンドで撮影する台(サーバーだけが使う)
    private int currentStand;

    public override MinigameType Type => MinigameType.CameraCenter;


    // イントロ演出(最初の1回だけ)
    // シーンにイントロのカメラ(MinigameIntroCamera)があれば、その長さだけ待つ。なければ Intro Seconds だけ待つ
    protected override async UniTask OnServerIntroAsync(CancellationToken ct)
    {
        MinigameIntroCamera introCamera = FindFirstObjectByType<MinigameIntroCamera>();
        if (introCamera == null)
        {
            await base.OnServerIntroAsync(ct);
            return;
        }

        // 全員の画面で少し遅れて動くので、0.5秒の余裕を持たせる
        await ServerWaitSecondsAsync(introCamera.TotalSeconds + 0.5f, ct);
    }

    // ラウンド表示(毎ラウンド、スタートの前)
    // 撮影する台をランダムに決めて全員に知らせ、ラウンド表示の秒数(Round Intro Seconds)だけ待つ
    // 「ラウンド○」の表示は、UI が MinigameInfo.OnPhaseChanged(RoundIntro, round) を受けて出す
    protected override async UniTask OnServerRoundIntroAsync(int round, CancellationToken ct)
    {
        currentStand = PickStand();
        previousStand = currentStand;

        // サーバーの撮影用カメラも、その台に合わせておく(採点用のデータを撮るため)
        cameraApplier.UseStand(currentStand);

        ServerSetInfo(StandInfoName, currentStand);
        ServerSendEvent(StandEventName, currentStand);
        Debug.Log($"[CameraCenter] ラウンド{round}: 台{currentStand + 1}から撮影");

        await base.OnServerRoundIntroAsync(round, ct);
    }

    // 撮影する台をランダムに選ぶ(前のラウンドと同じ台は選ばない。台が1つしかなければそれを使う)
    private int PickStand()
    {
        int count = cameraApplier.StandCount;
        if (count <= 1) { return 0; }

        // 前の台を除いた (count - 1) 個から選び、前の台以上の番号なら1つずらす
        int stand = Random.Range(0, previousStand < 0 ? count : count - 1);
        if (previousStand >= 0 && stand >= previousStand) { stand++; }
        return stand;
    }

    // ラウンド終了の演出(時間切れの後)
    // 撮影 → 全体表示 → 得点UI の順に、出来事で全員に知らせながら進める
    // 最後のラウンドは、その後に 写真を閉じる → フィニッシュ を続ける
    protected override async UniTask OnServerRoundEndAsync(int round, CancellationToken ct)
    {
        // キャラクターが止まるのを待ってから、シャッターを切る
        await ServerWaitSecondsAsync(shutterDelaySeconds, ct);

        // 採点用のデータを撮る(画像は各端末が「撮影」の出来事を受けて自分で撮る)
        CameraCenterPhoto photo = photographer.TakePhoto(false);
        ServerSendEvent(ShutterEventName, currentStand);

        // 写真を画面全体に出す
        await ServerWaitSecondsAsync(photoRevealDelaySeconds, ct);
        ServerSendEvent(RevealEventName);

        // 写真を見せてから、得点を出す
        await ServerWaitSecondsAsync(scoreDelaySeconds, ct);
        ServerGiveScores(photo);

        await ServerWaitSecondsAsync(afterScoreSeconds, ct);

        // 最後のラウンドは、写真を閉じてから「フィニッシュ」を出し、出し終わるまで待つ(この後はリザルトへ)
        // (それ以外のラウンドは、次のラウンドの準備(RoundReset)になったときに閉じる)
        if (round == TotalRounds)
        {
            ServerSendEvent(CloseEventName);
            await ServerWaitSecondsAsync(finishDelaySeconds, ct);
            ServerSendEvent(FinishEventName);
            await ServerWaitSecondsAsync(afterFinishSeconds, ct);
        }
    }

    // 写真のデータから、このラウンドの得点を決めて加える
    // (仮の採点 : 写真に写った人を中心に近い順に並べ、centerRankScores の点数を入れる)
    private void ServerGiveScores(CameraCenterPhoto photo)
    {
        // 写った人だけを、中心に近い順に並べる
        List<CameraCenterPhoto.Subject> inFrame = new List<CameraCenterPhoto.Subject>();
        foreach (CameraCenterPhoto.Subject subject in photo.Subjects)
        {
            if (subject.IsInFrame) { inFrame.Add(subject); }
        }
        inFrame.Sort((a, b) => a.DistanceFromCenter.CompareTo(b.DistanceFromCenter));

        // 枠番号ごとの点数(写っていない人は 0点)
        Dictionary<int, int> scores = new Dictionary<int, int>();
        for (int i = 0; i < inFrame.Count; i++)
        {
            int score = i < centerRankScores.Length ? centerRankScores[i] : 0;
            scores[inFrame[i].SlotIndex] = score;
            Debug.Log($"[CameraCenter] {inFrame[i].SlotIndex + 1}P : 中心から {inFrame[i].DistanceFromCenter:0.00} → +{score}点");
        }

        // 全員に、このラウンドの点数を知らせる(0点の人にも「+0」を出せるように)
        for (int i = 0; i < PlayerCount; i++)
        {
            MinigamePlayerState player = GetPlayer(i);
            if (!player.IsConnected) { continue; }

            scores.TryGetValue(player.SlotIndex, out int score);
            if (score != 0) { ServerAddValue(player.SlotIndex, score); }
            ServerSendEvent(ScoreEventName, score, player.SlotIndex);
        }
    }
}
