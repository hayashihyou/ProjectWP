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

    [Header("採点用の色分け画像")]
    [Tooltip("プレイヤーを1色でベタ塗りするマテリアル(M_CameraCenterPhotoMask)")]
    [SerializeField] private Material maskMaterial;

    [Tooltip("色分け画像の横の点の数。大きいほど細かく測れるが、撮るのが重くなる(撮るのはサーバーだけ)")]
    [SerializeField, Min(32)] private int maskWidth = 480;

    // 色分け画像でプレイヤーを塗る色(枠番号の順)。黒 = だれも写っていない所。
    // 0 か 255 だけで作る(色の変換がかかっても値が変わらないように)
    private static readonly Color32[] MaskColors =
    {
        new Color32(255, 0, 0, 255),     // 1P 赤
        new Color32(0, 255, 0, 255),     // 2P 緑
        new Color32(0, 0, 255, 255),     // 3P 青
        new Color32(255, 255, 0, 255),   // 4P 黄
        new Color32(255, 0, 255, 255),   // 5P 紫
        new Color32(0, 255, 255, 255),   // 6P 水色
        new Color32(255, 255, 255, 255), // 7P 白
    };

    private static readonly int MaskColorId = Shader.PropertyToID("_MaskColor");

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
    /// withMask を true にすると、採点用の色分け画像も作る(だれがどれだけ見えているかを数えるため。サーバーだけが使う)。
    /// </summary>
    public CameraCenterPhoto TakePhoto(bool withImage = true, bool withMask = false)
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
        photo.Aspect = aspect;

        // 被写体ごとに「画面のどこに写ったか」を記録する
        // 被写体 = シーンにいるプレイヤーのキャラクター(PlayerSlot)。枠番号の順に並べる
        List<PlayerSlot> players = new List<PlayerSlot>(FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None));
        players.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
        foreach (PlayerSlot player in players)
        {
            photo.Subjects.Add(RecordSubject(player.transform, player.SlotIndex, aspect));
        }

        if (withMask) CaptureMask(photo, players, aspect);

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

        // パンチのヒットエフェクトも写さない(顔に重なって写真が見づらくならないように)
        PunchHitEffect.SetVisible(visible);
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
        record.MaskColor = GetMaskColor(slotIndex);
        record.Distance = Vector3.Dot(center - photoCamera.transform.position, photoCamera.transform.forward);
        record.InFrameRatio = GetInFrameRatio(subject);
        record.ViewportPosition = new Vector2(viewport.x, viewport.y);
        Vector3 headViewport = photoCamera.WorldToViewportPoint(GetVisualTop(subject));
        record.HeadViewportPosition = new Vector2(headViewport.x, headViewport.y);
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
    /// 体のうち、画面の中に入っている割合を返す(0〜1)。
    /// 見た目の範囲(箱)の角を画面に写して、その四角が画面からどれだけはみ出しているかで大まかに測る。
    /// 写真の下にはみ出した分は数えない(手前の人ほど足元が切れる構図なので、前に出た人が損をしないように)。
    /// </summary>
    private float GetInFrameRatio(Transform subject)
    {
        Renderer[] renderers = subject.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        // 箱の8つの角を画面に写し、それを囲む四角を作る
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                (i & 1) == 0 ? -1f : 1f,
                (i & 2) == 0 ? -1f : 1f,
                (i & 4) == 0 ? -1f : 1f));
            Vector3 viewport = photoCamera.WorldToViewportPoint(corner);
            // カメラの後ろにある角があると正しく測れないので、写っていないことにする
            if (viewport.z <= 0f) return 0f;
            min = Vector2.Min(min, viewport);
            max = Vector2.Max(max, viewport);
        }

        // 下にはみ出した分は、無かったことにする(四角の下端を画面の下端でそろえる)
        min.y = Mathf.Max(min.y, 0f);

        float fullArea = (max.x - min.x) * (max.y - min.y);
        if (fullArea <= 0f) return 0f;

        // 画面(0〜1)と重なっている部分の広さ
        float insideWidth = Mathf.Max(0f, Mathf.Min(max.x, 1f) - Mathf.Max(min.x, 0f));
        float insideHeight = Mathf.Max(0f, Mathf.Min(max.y, 1f) - Mathf.Max(min.y, 0f));
        return Mathf.Clamp01(insideWidth * insideHeight / fullArea);
    }

    /// <summary>
    /// 色分け画像でその枠番号のプレイヤーを塗る色を返す。
    /// </summary>
    public static Color32 GetMaskColor(int slotIndex)
    {
        return MaskColors[Mathf.Abs(slotIndex) % MaskColors.Length];
    }

    /// <summary>
    /// 採点用の色分け画像を作り、だれも隠していないときの写る量(FullPixels)も数えて、写真に入れる。
    /// 写真と同じカメラの向きで、プレイヤーだけを1色ずつベタ塗りで描く(光・影・ボケ・霧なし)。
    ///   1回目 : 全員をまとめて描く → 手前の人に隠れた部分は手前の人の色になる = 見えている部分
    ///   2回目から : 1人ずつ描く → だれにも隠されなかったときの写る量
    /// </summary>
    private void CaptureMask(CameraCenterPhoto photo, List<PlayerSlot> players, float aspect)
    {
        if (maskMaterial == null)
        {
            Debug.LogWarning("[CameraCenter] 色分け用のマテリアル(maskMaterial)が入っていないので、見えている量を測れません");
            return;
        }

        int width = maskWidth;
        int height = Mathf.Max(1, Mathf.RoundToInt(width / aspect));

        // プレイヤーごとの、描く Renderer(体・目など。今見えているものだけ)
        List<Renderer>[] renderersPerPlayer = new List<Renderer>[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            renderersPerPlayer[i] = new List<Renderer>();
            foreach (Renderer renderer in players[i].GetComponentsInChildren<Renderer>())
            {
                bool isBody = renderer is SkinnedMeshRenderer || renderer is MeshRenderer;
                if (isBody && renderer.enabled) renderersPerPlayer[i].Add(renderer);
            }
        }

        // 色の変換をしない(sRGB オフ)画像に描く。深度(24bit)で前後の隠れ方を決める
        RenderTextureDescriptor descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24);
        descriptor.sRGB = false;
        RenderTexture renderTexture = RenderTexture.GetTemporary(descriptor);
        Texture2D reader = new Texture2D(width, height, TextureFormat.RGBA32, false, true);

        // 全員をまとめて描く → 見えている部分
        DrawMask(renderTexture, players, renderersPerPlayer, -1);
        ReadRenderTexture(renderTexture, reader);
        photo.MaskPixels = reader.GetPixels32();
        photo.MaskWidth = width;
        photo.MaskHeight = height;

        // 1人ずつ描く → だれにも隠されなかったときの写る量
        for (int i = 0; i < players.Count; i++)
        {
            DrawMask(renderTexture, players, renderersPerPlayer, i);
            ReadRenderTexture(renderTexture, reader);
            int count = 0;
            foreach (Color32 pixel in reader.GetPixels32())
            {
                if (pixel.r != 0 || pixel.g != 0 || pixel.b != 0) count++;
            }

            // Subject は値の入れ物(struct)なので、取り出して書きかえてから戻す
            CameraCenterPhoto.Subject subject = photo.Subjects[i];
            subject.FullPixels = count;
            photo.Subjects[i] = subject;
        }

        Destroy(reader);
        RenderTexture.ReleaseTemporary(renderTexture);
    }

    /// <summary>
    /// 色分け画像を1枚描く。onlyIndex が -1 なら全員、それ以外ならその番号の人だけを描く。
    /// </summary>
    private void DrawMask(RenderTexture target, List<PlayerSlot> players, List<Renderer>[] renderersPerPlayer, int onlyIndex)
    {
        CommandBuffer commands = new CommandBuffer();
        commands.name = "CameraCenter PhotoMask";
        commands.SetRenderTarget(target);
        commands.ClearRenderTarget(true, true, Color.black);
        commands.SetViewProjectionMatrices(photoCamera.worldToCameraMatrix, photoCamera.projectionMatrix);

        for (int i = 0; i < players.Count; i++)
        {
            if (onlyIndex >= 0 && i != onlyIndex) continue;

            commands.SetGlobalColor(MaskColorId, GetMaskColor(players[i].SlotIndex));
            foreach (Renderer renderer in renderersPerPlayer[i])
            {
                // マテリアルの数 = 部品(サブメッシュ)の数。全部を同じ色で描く
                int subMeshCount = Mathf.Max(1, renderer.sharedMaterials.Length);
                for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
                {
                    commands.DrawRenderer(renderer, maskMaterial, subMesh, 0);
                }
            }
        }

        Graphics.ExecuteCommandBuffer(commands);
        commands.Release();
    }

    /// <summary>
    /// RenderTexture の中身を Texture2D に読み込む(GetPixels32 で読めるようにする)。
    /// </summary>
    private static void ReadRenderTexture(RenderTexture source, Texture2D destination)
    {
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = source;
        destination.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previousActive;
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

    /// <summary>
    /// 被写体の見た目のてっぺん(頭の上)の位置を返す。
    /// </summary>
    private Vector3 GetVisualTop(Transform subject)
    {
        Renderer[] renderers = subject.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return subject.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }
        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }
}
