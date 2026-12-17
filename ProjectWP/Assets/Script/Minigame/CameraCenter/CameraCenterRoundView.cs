using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ の各端末側の表示(全員の端末で動く)。
/// サーバー(CameraCenterMinigame)からの出来事を受けて、
///   台決定 → 撮影用カメラをその台へ
///   撮影   → この端末で写真を撮り、フラッシュを出す
///   全体表示 → 撮った写真を画面全体に出す
/// を行う。写真は次のラウンドの準備・ゲーム終了で閉じる。
/// 時間切れから次の争いが始まるまで(撮影・写真・得点を見せている間)は、キャラクターを動かせないようにする。
/// 得点の「+N」と合計点の表示は CameraCenterScoreUI が行う。
/// </summary>
public class CameraCenterRoundView : MonoBehaviour
{
    [SerializeField] private CameraCenterPhotographer photographer;
    [SerializeField] private CameraCenterPhotoView photoView;
    [SerializeField] private CameraCenterCameraApplier cameraApplier;

    // この端末で撮った、今のラウンドの写真(表示が終わったら破棄する)
    private CameraCenterPhoto currentPhoto;

    /// <summary>この端末で撮った、今のラウンドの写真(まだ撮っていない・閉じた後は null)</summary>
    public CameraCenterPhoto CurrentPhoto => currentPhoto;

    private void OnEnable()
    {
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
        MinigameInfo.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        MinigameInfo.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        switch (eventName)
        {
            case CameraCenterMinigame.StandEventName:
                // このラウンドで撮影する台に、撮影用カメラを移す
                cameraApplier.UseStand(value.IntValue);
                break;

            case CameraCenterMinigame.ShutterEventName:
                // 念のため台を合わせ直してから撮る(台決定より後から参加した場合でもずれないように)
                cameraApplier.UseStand(value.IntValue);
                DisposePhoto();
                currentPhoto = photographer.TakePhoto();
                photoView.PlayFlash();
                break;

            case CameraCenterMinigame.RevealEventName:
                // フラッシュは撮影のときに出したので、ここでは出さない
                if (currentPhoto != null) photoView.Show(currentPhoto, false);
                break;

            case CameraCenterMinigame.CloseEventName:
                photoView.Hide();
                DisposePhoto();
                break;

        }
    }

    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        // 次のラウンドの準備・ゲーム終了・結果で写真を閉じる
        if (phase == MinigamePhase.RoundReset || phase == MinigamePhase.GameEnd || phase == MinigamePhase.Result)
        {
            photoView.Hide();
            DisposePhoto();
        }

        // 時間切れ(撮影)から、写真・得点を見せ終わって次の争いが始まるまでは、キャラクターを動かせないようにする
        // (時間切れの瞬間に止めるので、写真に写る位置もそこで決まる)
        bool locked = phase == MinigamePhase.RoundEnd || phase == MinigamePhase.RoundReset || phase == MinigamePhase.GameEnd;
        SetPlayersMovementLocked(locked);
    }

    // シーンにいる全員のキャラクターの移動を止める・戻す
    // (動かせるのは各自の端末のキャラクターだけなので、全員分に同じ指示を出しておけば、どの端末でも自分のキャラクターが止まる)
    private void SetPlayersMovementLocked(bool locked)
    {
        foreach (PlayerMovement movement in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            movement.SetMovementLocked(locked);
        }
    }

    private void DisposePhoto()
    {
        if (currentPhoto == null) return;
        currentPhoto.Dispose();
        currentPhoto = null;
    }

    private void OnDestroy()
    {
        DisposePhoto();

        // キャラクターは次のシーンにも引き継がれるので、止めたままにしない
        SetPlayersMovementLocked(false);
    }
}
