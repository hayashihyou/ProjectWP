using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// カメラ設定(CameraCenterCameraSettings)を、実際のカメラに反映する係。撮影用のカメラに付ける。
/// 撮影用のカメラは画面には映さず、写真を撮るときだけ描く。ふだんの画面は別のカメラ(俯瞰)が映す。
/// ボケや色は URP のポストエフェクトで付けるので、そのための Volume を実行時に自分で作る。
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraCenterCameraApplier : MonoBehaviour
{
    // ボケの強さ 0〜1 を、ポストエフェクト側の焦点距離(mm)に直すときの範囲と絞り
    private const float MinBlurFocalLength = 20f;
    private const float MaxBlurFocalLength = 200f;
    private const float BlurAperture = 2.8f;

    [Tooltip("台ごとの写り方の設定。上から台1、台2…の順")]
    [SerializeField] private List<CameraCenterCameraSettings> standSettings = new List<CameraCenterCameraSettings>();

    private int standIndex;
    private Camera targetCamera;
    private GameObject volumeObject;
    private Volume volume;
    private VolumeProfile profile;
    private DepthOfField depthOfField;
    private ColorAdjustments colorAdjustments;
    private WhiteBalance whiteBalance;
    private Vignette vignette;

    /// <summary>今使っている台の設定</summary>
    public CameraCenterCameraSettings Settings
    {
        get { return standSettings[standIndex]; }
    }

    /// <summary>台の数</summary>
    public int StandCount
    {
        get { return standSettings.Count; }
    }

    /// <summary>今使っている台の番号(0 が台1)</summary>
    public int StandIndex
    {
        get { return standIndex; }
    }

    private void Awake()
    {
        targetCamera = GetComponent<Camera>();
        // 画面には映さない(撮るときは CameraCenterPhotographer が直接描かせる)
        targetCamera.enabled = false;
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
    /// 撮影する台を切り替える(0 が台1)。
    /// </summary>
    public void UseStand(int index)
    {
        standIndex = index;
        Apply();
    }

    /// <summary>
    /// ボケや色の効果を入れる・切る。俯瞰の画面にまでかからないように、撮る間だけ入れる。
    /// </summary>
    public void SetEffectsActive(bool isActive)
    {
        volume.enabled = isActive;
    }

    /// <summary>
    /// 今の台の設定をカメラに反映する。
    /// </summary>
    public void Apply()
    {
        CameraCenterCameraSettings settings = Settings;

        // 位置・向き・画角
        transform.SetPositionAndRotation(settings.Position, settings.Rotation);
        targetCamera.fieldOfView = settings.fieldOfView;

        // ボケ。ピントのボケと奥のぼかしは同時に使えないので、ピントのボケを優先する。どちらも 0 なら処理ごと止める
        DepthOfFieldMode blurMode = DepthOfFieldMode.Off;
        if (settings.blurStrength > 0f) blurMode = DepthOfFieldMode.Bokeh;
        else if (settings.farBlurStrength > 0f) blurMode = DepthOfFieldMode.Gaussian;
        depthOfField.mode.Override(blurMode);

        // ピントのボケ(手前も奥もぼける)
        depthOfField.focusDistance.Override(settings.focusDistance);
        depthOfField.aperture.Override(BlurAperture);
        depthOfField.focalLength.Override(Mathf.Lerp(MinBlurFocalLength, MaxBlurFocalLength, settings.blurStrength));

        // 奥のぼかし(遠くだけぼける)
        depthOfField.gaussianStart.Override(settings.farBlurStart);
        depthOfField.gaussianEnd.Override(Mathf.Max(settings.farBlurStart, settings.farBlurEnd));
        depthOfField.gaussianMaxRadius.Override(settings.farBlurStrength);
        depthOfField.highQualitySampling.Override(true);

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
        volume = volumeObject.AddComponent<Volume>();
        volume.enabled = false;
        volume.isGlobal = true;
        volume.priority = 10f;
        volume.sharedProfile = profile;
    }
}
