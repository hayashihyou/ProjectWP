using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// カメラの映像を1枚の写真(CameraCenterPhoto)にする係。
/// 画像は RenderTexture に描いてから Texture2D に写す。UI(Overlay の Canvas)は写らない。
/// </summary>
public class CameraCenterPhotographer : MonoBehaviour
{
    [Tooltip("撮影に使うカメラ。写真の大きさや縦横比は、このカメラに付けた CameraCenterCameraApplier の設定を使う")]
    [SerializeField] private Camera photoCamera;

    [Tooltip("写真には写さないもの(カメラの台など)。撮るときだけ見えなくする。子もまとめて消える")]
    [SerializeField] private List<GameObject> hiddenInPhoto = new List<GameObject>();

    [Header("写真のフラッシュ")]
    [Tooltip("写真を撮る瞬間だけつける、カメラの向きに照らすライト(PhotoCamera の子)。プレイヤーの顔を明るくする。ふだんは消しておく")]
    [SerializeField] private Light photoFlash;

    [Tooltip("太陽がカメラの後ろにある(順光の)ときの強さ。もともと顔に日が当たっているので弱くする")]
    [SerializeField, Min(0f)] private float frontLitIntensity = 0.1f;

    [Tooltip("太陽がカメラの正面にある(逆光の)ときの強さ。顔が影になるので強くする")]
    [SerializeField, Min(0f)] private float backLitIntensity = 0.8f;

    private CameraCenterCameraApplier cameraApplier;
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    private void Awake()
    {
        cameraApplier = photoCamera.GetComponent<CameraCenterCameraApplier>();

        // 写さないものの Renderer をまとめておく(撮るたびに探さなくて済むように)
        foreach (GameObject target in hiddenInPhoto)
        {
            if (target != null) hiddenRenderers.AddRange(target.GetComponentsInChildren<Renderer>());
        }
    }

    /// <summary>
    /// 今のカメラの映像で写真を1枚撮る。
    /// withImage を false にすると、画像は作らずに採点用のデータだけ記録する(サーバーの採点用。描画しないので軽い)。
    /// </summary>
    public CameraCenterPhoto TakePhoto(bool withImage = true)
    {
        CameraCenterCameraSettings settings = cameraApplier.Settings;
        int width = settings.photoWidth;
        int height = Mathf.RoundToInt(width / settings.AspectRatio);

        // 撮る間だけ、カメラの縦横比を写真に合わせる(画像と、下で測る位置がずれないように)
        photoCamera.aspect = (float)width / height;

        CameraCenterPhoto photo = new CameraCenterPhoto();
        if (withImage) photo.Image = CaptureImage(width, height);
        photo.CameraPosition = photoCamera.transform.position;
        photo.CameraRotation = photoCamera.transform.rotation;
        photo.FieldOfView = photoCamera.fieldOfView;

        // 写真の横幅が高さの何倍か(横のずれを高さの物差しに直すのに使う)
        float aspect = (float)width / height;

        // 被写体ごとに「画面のどこに写ったか」を記録する
        // 被写体 = シーンにいるプレイヤーのキャラクター(PlayerSlot)
        foreach (PlayerSlot player in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            photo.Subjects.Add(RecordSubject(player.transform, player.SlotIndex, aspect));
        }

        // 画面の縦横比に戻す
        photoCamera.ResetAspect();
        return photo;
    }

    /// <summary>
    /// 撮影用カメラの映像を、ボケや色の効果つきで RenderTexture に描く。
    /// </summary>
    private void RenderCamera(RenderTexture target)
    {
        cameraApplier.SetEffectsActive(true);
        SetHiddenVisible(false);
        SetPhotoFlash(true);

        // URP では RenderRequest でカメラの映像を RenderTexture に描く。
        // SingleCameraRequest だと Volume(ボケや色)が更新されず、1回前の効果で写ってしまうので StandardRequest を使う
        RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest();
        request.destination = target;
        if (RenderPipeline.SupportsRenderRequest(photoCamera, request))
        {
            RenderPipeline.SubmitRenderRequest(photoCamera, request);
        }
        else
        {
            // 念のための予備(URP 以外で動かしたとき)
            RenderTexture previousTarget = photoCamera.targetTexture;
            photoCamera.targetTexture = target;
            photoCamera.Render();
            photoCamera.targetTexture = previousTarget;
        }

        SetPhotoFlash(false);
        SetHiddenVisible(true);
        cameraApplier.SetEffectsActive(false);
    }

    /// <summary>
    /// 写真のフラッシュをつける・消す。どの台から撮っても顔の明るさがそろうように、逆光のときほど強く光らせる。
    /// </summary>
    private void SetPhotoFlash(bool isOn)
    {
        if (photoFlash == null) return;
        photoFlash.enabled = isOn;
        if (!isOn) return;

        // 太陽の光とカメラの向きを、上から見た向きで比べる(1 = 同じ向き = 順光、-1 = 向かい合わせ = 逆光)
        float facing = -1f;
        if (RenderSettings.sun != null)
        {
            Vector3 sunDirection = Vector3.ProjectOnPlane(RenderSettings.sun.transform.forward, Vector3.up).normalized;
            Vector3 cameraDirection = Vector3.ProjectOnPlane(photoCamera.transform.forward, Vector3.up).normalized;
            facing = Vector3.Dot(sunDirection, cameraDirection);
        }
        photoFlash.intensity = Mathf.Lerp(backLitIntensity, frontLitIntensity, (facing + 1f) * 0.5f);
    }

    /// <summary>
    /// 写真に写さないものを、見せる/隠す。
    /// </summary>
    private void SetHiddenVisible(bool visible)
    {
        foreach (Renderer target in hiddenRenderers)
        {
            if (target != null) target.enabled = visible;
        }
    }

    /// <summary>
    /// カメラの映像を Texture2D にする。
    /// </summary>
    private Texture2D CaptureImage(int width, int height)
    {
        RenderTexture renderTexture = RenderTexture.GetTemporary(width, height, 24);
        RenderCamera(renderTexture);

        // RenderTexture の中身を Texture2D に写す
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = renderTexture;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        RenderTexture.active = previousActive;

        RenderTexture.ReleaseTemporary(renderTexture);
        return image;
    }

    /// <summary>
    /// 被写体1人分の記録を作る。体の中心(見た目の中心)が画面のどこに写ったかを測る。
    /// </summary>
    private CameraCenterPhoto.Subject RecordSubject(Transform subject, int slotIndex, float aspect)
    {
        Vector3 center = GetVisualCenter(subject);
        Vector3 viewport = photoCamera.WorldToViewportPoint(center);

        CameraCenterPhoto.Subject record = new CameraCenterPhoto.Subject();
        record.Name = subject.name;
        record.SlotIndex = slotIndex;
        record.WorldPosition = subject.position;
        record.Rotation = subject.rotation;
        record.ViewportPosition = new Vector2(viewport.x, viewport.y);
        // viewport は横が「画面の幅」、縦が「画面の高さ」で 1 なので、
        // 横のずれに縦横比を掛けて、両方とも「画面の高さ」の物差しにそろえる
        record.CenterOffset = new Vector2((viewport.x - 0.5f) * aspect, viewport.y - 0.5f);
        // z がマイナスならカメラの後ろ
        record.IsInFrame = viewport.z > 0f
            && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
        return record;
    }

    /// <summary>
    /// 見た目(Renderer)の中心を返す。Renderer が無ければ Transform の位置。
    /// </summary>
    private Vector3 GetVisualCenter(Transform subject)
    {
        Renderer[] renderers = subject.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return subject.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }
        return bounds.center;
    }
}
