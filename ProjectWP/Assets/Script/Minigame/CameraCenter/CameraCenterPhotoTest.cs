using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// テスト用:Space で撮影 → 写真を表示、もう一度 Space で撮影に戻る。
/// 本番ではゲームの流れ(タイマーが 0 になったら撮影)から TakePhoto を呼ぶ形に置き換える。
/// </summary>
public class CameraCenterPhotoTest : MonoBehaviour
{
    [SerializeField] private CameraCenterPhotographer photographer;
    [SerializeField] private CameraCenterPhotoView photoView;

    [Tooltip("写真を表示している間は止めるカメラ操作")]
    [SerializeField] private CameraCenterCameraMover cameraMover;

    [Tooltip("撮影中に出す操作説明(写真表示中は隠す)")]
    [SerializeField] private GameObject shootingHint;

    private CameraCenterPhoto currentPhoto;

    /// <summary>写真を表示しているところか</summary>
    public bool IsShowingPhoto
    {
        get { return currentPhoto != null; }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.spaceKey.wasPressedThisFrame) return;

        if (currentPhoto == null)
        {
            TakeAndShow();
        }
        else
        {
            BackToShooting();
        }
    }

    /// <summary>
    /// 撮影して表示する。
    /// </summary>
    private void TakeAndShow()
    {
        currentPhoto = photographer.TakePhoto();
        photoView.Show(currentPhoto);
        cameraMover.enabled = false;
        if (shootingHint != null) shootingHint.SetActive(false);
    }

    /// <summary>
    /// 写真を表示したまま、今の設定で撮り直して差し替える(カメラ設定を調整するとき用。フラッシュは出さない)。
    /// </summary>
    public void Retake()
    {
        CameraCenterPhoto oldPhoto = currentPhoto;
        currentPhoto = photographer.TakePhoto();
        photoView.Show(currentPhoto, false);
        oldPhoto.Dispose();
    }

    /// <summary>
    /// 写真を閉じて撮影に戻る。
    /// </summary>
    private void BackToShooting()
    {
        photoView.Hide();
        currentPhoto.Dispose();
        currentPhoto = null;
        cameraMover.enabled = true;
        if (shootingHint != null) shootingHint.SetActive(true);
    }

    private void OnDestroy()
    {
        if (currentPhoto != null) currentPhoto.Dispose();
    }
}
