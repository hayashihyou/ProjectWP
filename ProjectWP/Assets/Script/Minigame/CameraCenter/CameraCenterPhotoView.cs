using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 撮った写真を画面に大きく表示する UI。
/// 本番の見た目は UI 担当が作り直す前提の、仮の表示。
/// </summary>
public class CameraCenterPhotoView : MonoBehaviour
{
    [Tooltip("写真を表示するときに出すまとまり(背景・枠・写真)")]
    [SerializeField] private GameObject photoRoot;

    [Tooltip("写真を貼る RawImage")]
    [SerializeField] private RawImage photoImage;

    [Tooltip("写真の縦横比を合わせる AspectRatioFitter")]
    [SerializeField] private AspectRatioFitter photoAspect;

    [Tooltip("シャッターのフラッシュ(白い全画面の Image)")]
    [SerializeField] private Image flashImage;

    [Tooltip("フラッシュが消えるまでの秒数")]
    [SerializeField] private float flashDuration = 0.3f;

    [Tooltip("シャッターから、画面が白くなるまでの秒数。先にカメラマンのフラッシュが光るのを見せる")]
    [SerializeField] private float flashDelay = 0.12f;

    private float flashTimer;

    /// <summary>写真を表示している間 true</summary>
    public bool IsShowing => photoRoot != null && photoRoot.activeSelf;

    /// <summary>写真を貼っている枠(写真の上に何かを重ねるときの位置の基準)</summary>
    public RectTransform PhotoRect => photoImage != null ? photoImage.rectTransform : null;

    private void Awake()
    {
        Hide();
        if (flashImage != null) SetFlashAlpha(0f);
    }

    private void Update()
    {
        // フラッシュをだんだん消す
        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            // flashDuration より長く残っている間は、まだ白くする前(flashDelay の分)
            SetFlashAlpha(flashTimer > flashDuration ? 0f : Mathf.Clamp01(flashTimer / flashDuration));
        }
    }

    /// <summary>
    /// 写真を表示する。withFlash を false にすると、フラッシュなしで出す。
    /// </summary>
    public void Show(CameraCenterPhoto photo, bool withFlash = true)
    {
        photoImage.texture = photo.Image;
        photoAspect.aspectRatio = (float)photo.Image.width / photo.Image.height;
        photoRoot.SetActive(true);

        // シャッターのフラッシュ
        if (withFlash) PlayFlash();
    }

    /// <summary>
    /// シャッターのフラッシュだけを出す(写真はまだ出さない。撮影の瞬間に使う)。
    /// </summary>
    public void PlayFlash()
    {
        flashTimer = flashDuration + flashDelay;
    }

    /// <summary>
    /// 写真を閉じる。
    /// </summary>
    public void Hide()
    {
        photoRoot.SetActive(false);
        photoImage.texture = null;
    }

    private void SetFlashAlpha(float alpha)
    {
        if (flashImage == null) return;
        Color color = flashImage.color;
        color.a = alpha;
        flashImage.color = color;
    }
}
