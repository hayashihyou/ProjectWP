using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 画面が基準(16:9)より縦長寄りの時、カメラの視野角を広げる
/// (タブレットの 4:3 や 16:10 で、画面の左右が切れて寄って見えないようにする)。
///
/// シーンに置かなくても、シーンを読み込むたびにメインカメラ(MainCamera タグ)へ自動で付く。
/// すでにシーンに置いてあるカメラ(02_PlayerJoin など)は、置いてある方の設定をそのまま使う。
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraAspectFitter : MonoBehaviour
{
    [Header("画面作りの基準にしている縦横比(横÷縦)")]
    [SerializeField] private float referenceAspect = 16f / 9f;

    private Camera targetCamera;
    private float referenceVerticalFov; // シーンに設定されている元の視野角
    private float lastAspect = -1f;


    // ===== どのシーンでもメインカメラに自動で付ける =====

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded; // 二重に登録しないように一度外す
        SceneManager.sceneLoaded += HandleSceneLoaded;
        AttachToMainCameras(); // 最初のシーンはもう読み込まれているので、ここで付ける
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        AttachToMainCameras();
    }

    // 画面に映っているメインカメラに付ける。
    // 画面に映さないカメラ(カメラに写れの撮影用カメラなど)は、写真の縦横比が決まっているので付けない
    private static void AttachToMainCameras()
    {
        foreach (Camera cam in Camera.allCameras) // 有効なカメラだけが入っている
        {
            if (!cam.CompareTag("MainCamera")) continue;
            if (cam.targetTexture != null) continue;
            if (cam.GetComponent<CameraCenterCameraApplier>() != null) continue;
            if (cam.GetComponent<CameraAspectFitter>() != null) continue;
            cam.gameObject.AddComponent<CameraAspectFitter>();
        }
    }


    private void Awake()
    {
        targetCamera = GetComponent<Camera>();
        referenceVerticalFov = targetCamera.fieldOfView;
        Apply();
    }


    private void Update()
    {
        if (!Mathf.Approximately(targetCamera.aspect, lastAspect)) Apply();
    }


    private void Apply()
    {
        float aspect = targetCamera.aspect;
        lastAspect = aspect;
        if (aspect <= 0f) return;

        if (aspect >= referenceAspect)
        {
            targetCamera.fieldOfView = referenceVerticalFov;
            return;
        }

        float halfwidth = Mathf.Tan(referenceVerticalFov * 0.5f * Mathf.Deg2Rad) * referenceAspect;
        targetCamera.fieldOfView = Mathf.Atan(halfwidth / aspect) * 2f * Mathf.Rad2Deg;
    }
}
