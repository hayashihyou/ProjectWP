using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// カメラ設定(CameraCenterCameraSettings)を、実際のカメラに反映する係。撮影用のカメラに付ける。
/// ボケや色は URP のポストエフェクトで付けるので、そのための Volume を実行時に自分で作る。
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraCenterCameraApplier : MonoBehaviour
{
    // ボケの強さ 0〜1 を、ポストエフェクト側の焦点距離(mm)に直すときの範囲と絞り
    private const float MinBlurFocalLength = 20f;
    private const float MaxBlurFocalLength = 200f;
    private const float BlurAperture = 2.8f;

    [Tooltip("このカメラの写り方の設定")]
    [SerializeField] private CameraCenterCameraSettings settings;

    private Camera targetCamera;
    private GameObject volumeObject;
    private VolumeProfile profile;
    private DepthOfField depthOfField;
    private ColorAdjustments colorAdjustments;
    private WhiteBalance whiteBalance;
    private Vignette vignette;

    public CameraCenterCameraSettings Settings
    {
        get { return settings; }
    }

    private void Awake()
    {
        targetCamera = GetComponent<Camera>();
        targetCamera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        CreateVolume();
        Apply();
    }

    private void OnDestroy()
    {
        // 実行時に作ったものは自動では消えないので、自分で片付ける
        if (profile != null)
        {
            foreach (VolumeComponent component in profile.components)
            {
                Destroy(component);
            }
            Destroy(profile);
        }
        if (volumeObject != null) Destroy(volumeObject);
    }

    /// <summary>
    /// 今の設定をカメラに反映する。
    /// </summary>
    public void Apply()
    {
        // 位置・向き・画角
        transform.SetPositionAndRotation(settings.Position, settings.Rotation);
        targetCamera.fieldOfView = settings.fieldOfView;

        // ボケ。強さ 0 のときは処理ごと止める
        depthOfField.mode.Override(settings.blurStrength > 0f ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off);
        depthOfField.focusDistance.Override(settings.focusDistance);
        depthOfField.aperture.Override(BlurAperture);
        depthOfField.focalLength.Override(Mathf.Lerp(MinBlurFocalLength, MaxBlurFocalLength, settings.blurStrength));

        // 色と明るさ
        colorAdjustments.postExposure.Override(settings.exposure);
        colorAdjustments.contrast.Override(settings.contrast);
        colorAdjustments.saturation.Override(settings.saturation);
        whiteBalance.temperature.Override(settings.temperature);
        vignette.intensity.Override(settings.vignette);
    }

    /// <summary>
    /// ボケや色を付けるための Volume を作る。
    /// </summary>
    private void CreateVolume()
    {
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        depthOfField = profile.Add<DepthOfField>();
        colorAdjustments = profile.Add<ColorAdjustments>();
        whiteBalance = profile.Add<WhiteBalance>();
        vignette = profile.Add<Vignette>();

        volumeObject = new GameObject("PhotoCameraVolume(実行時)");
        Volume volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.sharedProfile = profile;
    }
}
