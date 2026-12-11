using System;
using UnityEngine;

/// <summary>写真の縦横比</summary>
public enum CameraCenterPhotoAspect
{
    Wide16x9,
    Standard4x3,
    Square1x1,
}

/// <summary>
/// 写真の写り方に関わる設定をまとめたアセット。カメラの位置・向き・画角・ボケ・色・写真の形を持つ。
/// アセットなので、Play 中に変えた値も Play を止めたあとに残る。
/// カメラの台を複数置くときは、台ごとにこのアセットを作れば、それぞれの写り方を持てる。
/// </summary>
[CreateAssetMenu(fileName = "CameraCenterCameraSettings", menuName = "Minigame/CameraCenter/カメラ設定")]
public class CameraCenterCameraSettings : ScriptableObject
{
    [Header("位置と向き")]
    [Tooltip("カメラの横と奥行きの位置(X と Z)。台の位置に合わせる")]
    public Vector2 groundPosition = new Vector2(0f, -5.5f);

    [Tooltip("カメラの高さ(m)")]
    [Range(0.1f, 10f)] public float height = 1.6f;

    [Tooltip("上下の向き(度)。プラスで下を向く")]
    [Range(-80f, 80f)] public float pitch = 10f;

    [Tooltip("左右の向き(度)。プラスで右を向く")]
    [Range(-180f, 180f)] public float yaw = 0f;

    [Tooltip("カメラの傾き(度)。斜めの写真にしたいとき")]
    [Range(-45f, 45f)] public float roll = 0f;

    [Header("画角")]
    [Tooltip("視野角(度)。小さいとズーム、大きいと広く写る")]
    [Range(10f, 110f)] public float fieldOfView = 60f;

    [Header("ボケ")]
    [Tooltip("ピントが合っていない所のボケの強さ。0 でボケなし")]
    [Range(0f, 1f)] public float blurStrength = 0f;

    [Tooltip("ピントを合わせる距離(カメラから何 m か)")]
    [Range(0.5f, 20f)] public float focusDistance = 5.5f;

    [Header("奥のぼかし")]
    [Tooltip("遠くの景色だけをぼかす強さ。0 でぼかしなし。上の「ボケの強さ」を使っている間は、そちらが優先")]
    [Range(0f, 1.5f)] public float farBlurStrength = 1f;

    [Tooltip("ぼけ始める距離(カメラから何 m か)。これより手前はくっきり写る")]
    [Range(5f, 80f)] public float farBlurStart = 24f;

    [Tooltip("いちばんぼける距離(カメラから何 m か)")]
    [Range(10f, 120f)] public float farBlurEnd = 55f;

    [Header("色と明るさ")]
    [Tooltip("明るさ。プラスで明るい")]
    [Range(-3f, 3f)] public float exposure = 0f;

    [Tooltip("明るい所と暗い所の差")]
    [Range(-100f, 100f)] public float contrast = 0f;

    [Tooltip("色の濃さ。-100 で白黒")]
    [Range(-100f, 100f)] public float saturation = 0f;

    [Tooltip("色味。マイナスで青っぽく、プラスでオレンジっぽく")]
    [Range(-100f, 100f)] public float temperature = 0f;

    [Tooltip("写真の四隅の暗さ")]
    [Range(0f, 1f)] public float vignette = 0f;

    [Header("写真の形")]
    [Tooltip("写真の縦横比")]
    public CameraCenterPhotoAspect photoAspect = CameraCenterPhotoAspect.Wide16x9;

    [Tooltip("写真の横幅(px)。大きいほどきれいだが、オンラインで送るときに重くなる")]
    [Range(320, 1920)] public int photoWidth = 960;

    /// <summary>値が変わったとき(インスペクターでも、Play 中のパネルでも)</summary>
    public event Action Changed;

    /// <summary>カメラを置くワールド座標</summary>
    public Vector3 Position
    {
        get { return new Vector3(groundPosition.x, height, groundPosition.y); }
    }

    /// <summary>カメラの向き</summary>
    public Quaternion Rotation
    {
        get { return Quaternion.Euler(pitch, yaw, roll); }
    }

    /// <summary>写真の横幅が高さの何倍か</summary>
    public float AspectRatio
    {
        get
        {
            switch (photoAspect)
            {
                case CameraCenterPhotoAspect.Standard4x3: return 4f / 3f;
                case CameraCenterPhotoAspect.Square1x1: return 1f;
                default: return 16f / 9f;
            }
        }
    }

    /// <summary>ほかの設定の値を、全部この設定に写す</summary>
    public void CopyFrom(CameraCenterCameraSettings other)
    {
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(other), this);
        NotifyChanged();
    }

    /// <summary>コードから値を変えたあとに呼ぶ</summary>
    public void NotifyChanged()
    {
        if (Changed != null) Changed();
    }

    private void OnValidate()
    {
        NotifyChanged();
    }
}
