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

    [Tooltip("撮影対象(プレイヤー)。今はシーンに置いたダミーを入れる")]
    [SerializeField] private List<Transform> subjects = new List<Transform>();

    [Tooltip("写真には写さないもの(カメラの台など)。撮るときだけ見えなくする。子もまとめて消える")]
    [SerializeField] private List<GameObject> hiddenInPhoto = new List<GameObject>();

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
    /// </summary>
    public CameraCenterPhoto TakePhoto()
    {
        CameraCenterCameraSettings settings = cameraApplier.Settings;
        int width = settings.photoWidth;
        int height = Mathf.RoundToInt(width / settings.AspectRatio);

        // 撮る間だけ、カメラの縦横比を写真に合わせる(画像と、下で測る位置がずれないように)
        photoCamera.aspect = (float)width / height;

        CameraCenterPhoto photo = new CameraCenterPhoto();
        photo.Image = CaptureImage(width, height);
        photo.CameraPosition = photoCamera.transform.position;
        photo.CameraRotation = photoCamera.transform.rotation;
        photo.FieldOfView = photoCamera.fieldOfView;

        // 写真の横幅が高さの何倍か(横のずれを高さの物差しに直すのに使う)
        float aspect = (float)photo.Image.width / photo.Image.height;

        // 被写体ごとに「画面のどこに写ったか」を記録する
        foreach (Transform subject in subjects)
        {
            if (subject == null) continue;
            photo.Subjects.Add(RecordSubject(subject, aspect));
        }

        // 画面の縦横比に戻す
        photoCamera.ResetAspect();
        return photo;
    }

    /// <summary>
    /// 今撮ったらどう写るかを、RenderTexture に描く(調整用のプレビュー。記録は作らない)。
    /// </summary>
    public void RenderPreview(RenderTexture target)
    {
        photoCamera.aspect = (float)target.width / target.height;
        RenderCamera(target);
        photoCamera.ResetAspect();
    }

    /// <summary>
    /// 撮影用カメラの映像を、ボケや色の効果つきで RenderTexture に描く。
    /// </summary>
    private void RenderCamera(RenderTexture target)
    {
        cameraApplier.SetEffectsActive(true);
        SetHiddenVisible(false);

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

        SetHiddenVisible(true);
        cameraApplier.SetEffectsActive(false);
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
    private CameraCenterPhoto.Subject RecordSubject(Transform subject, float aspect)
    {
        Vector3 center = GetVisualCenter(subject);
        Vector3 viewport = photoCamera.WorldToViewportPoint(center);

        CameraCenterPhoto.Subject record = new CameraCenterPhoto.Subject();
        record.Name = subject.name;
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
