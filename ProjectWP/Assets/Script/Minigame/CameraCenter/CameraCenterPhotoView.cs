using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 撮った写真を画面に大きく表示する UI。
/// 本番の見た目は UI 担当が作り直す前提の、テスト用の表示。
/// </summary>
public class CameraCenterPhotoView : MonoBehaviour
{
    [Tooltip("写真を表示するときに出すまとまり(背景・枠・写真・文字)")]
    [SerializeField] private GameObject photoRoot;

    [Tooltip("写真を貼る RawImage")]
    [SerializeField] private RawImage photoImage;

    [Tooltip("写真の縦横比を合わせる AspectRatioFitter")]
    [SerializeField] private AspectRatioFitter photoAspect;

    [Tooltip("記録したデータ(画面のどこに写ったか)を出す文字。確認用")]
    [SerializeField] private TextMeshProUGUI infoText;

    [Tooltip("右下の「Space:もう一度撮る」。右側を空けるときに一緒に左へ寄せる")]
    [SerializeField] private RectTransform backHint;

    [Tooltip("シャッターのフラッシュ(白い全画面の Image)")]
    [SerializeField] private Image flashImage;

    [Tooltip("フラッシュが消えるまでの秒数")]
    [SerializeField] private float flashDuration = 0.3f;

    private float flashTimer;
    private RectTransform photoArea;
    private Canvas canvas;
    private float defaultRightMargin;
    private float defaultBackHintX;

    private void Awake()
    {
        // 写真を収める範囲(枠の親)と、その右の余白の元の値を覚えておく
        photoArea = (RectTransform)photoAspect.transform.parent;
        canvas = GetComponent<Canvas>();
        defaultRightMargin = -photoArea.offsetMax.x;
        defaultBackHintX = backHint.anchoredPosition.x;

        Hide();
        if (flashImage != null) SetFlashAlpha(0f);
    }

    private void Update()
    {
        // フラッシュをだんだん消す
        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            SetFlashAlpha(Mathf.Clamp01(flashTimer / flashDuration));
        }
    }

    /// <summary>
    /// 画面の右側を指定した幅(px)だけ空けて、写真を左に寄せる。0 で元に戻る。
    /// </summary>
    public void SetRightSpace(float pixels)
    {
        float space = pixels / canvas.scaleFactor;
        photoArea.offsetMax = new Vector2(-Mathf.Max(defaultRightMargin, space), photoArea.offsetMax.y);
        backHint.anchoredPosition = new Vector2(defaultBackHintX - space, backHint.anchoredPosition.y);
    }

    /// <summary>
    /// 写真を表示する。withFlash を false にすると、フラッシュなしで差し替える。
    /// </summary>
    public void Show(CameraCenterPhoto photo, bool withFlash = true)
    {
        photoImage.texture = photo.Image;
        photoAspect.aspectRatio = (float)photo.Image.width / photo.Image.height;
        if (infoText != null) infoText.text = BuildInfo(photo);
        photoRoot.SetActive(true);

        // シャッターのフラッシュ
        if (!withFlash) return;
        flashTimer = flashDuration;
        SetFlashAlpha(1f);
    }

    /// <summary>
    /// 写真を閉じる。
    /// </summary>
    public void Hide()
    {
        photoRoot.SetActive(false);
        photoImage.texture = null;
    }

    /// <summary>
    /// 確認用に、各被写体が画面のどこに写ったかを文字にする。
    /// </summary>
    private string BuildInfo(CameraCenterPhoto photo)
    {
        StringBuilder builder = new StringBuilder();
        foreach (CameraCenterPhoto.Subject subject in photo.Subjects)
        {
            if (subject.IsInFrame)
            {
                builder.AppendLine(string.Format("{0}: 中心からの距離 {1:0.00}", subject.Name, subject.DistanceFromCenter));
            }
            else
            {
                builder.AppendLine(string.Format("{0}: 写っていない", subject.Name));
            }
        }
        return builder.ToString();
    }

    private void SetFlashAlpha(float alpha)
    {
        if (flashImage == null) return;
        Color color = flashImage.color;
        color.a = alpha;
        flashImage.color = color;
    }
}
