using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 「風」の出来事(ButsukekkoMinigame.WindEventName)が届いたら、画面に風を吹かせる(見た目と音だけ)。
///   ・白い風の線が、画面の左から右へ流れる
///   ・葉っぱ・紙切れが、回りながら飛んでいく
///   ・「ビュオォォ!」の文字がポンと出て消える
///   ・風の音
/// 点数が飛ばされるのは ButsukekkoScoreUI、ボールが飛んでくるのは ButsukekkoBallSpawner の担当(同じ出来事を聞いている)。
///
/// MG_Butsukekko の ScoreCanvas > WindOverlay(画面いっぱいの大きさ)に付ける。
/// 線と葉っぱは、起動したときに自分の子として作る(画像のファイルはいらない)。
/// MinigameInfo の出来事を聞くだけなので、NetworkObject は不要。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class ButsukekkoWindEffect : MonoBehaviour
{
    [Header("長さ")]
    [Tooltip("風が吹いている秒数")]
    [SerializeField] private float duration = 1.8f;

    [Header("風の線")]
    [Tooltip("線の数")]
    [SerializeField] private int streakCount = 28;

    [Tooltip("線の長さ(px)。この間でランダム")]
    [SerializeField] private Vector2 streakLength = new Vector2(80f, 220f);

    [Tooltip("線の太さ(px)。この間でランダム")]
    [SerializeField] private Vector2 streakThickness = new Vector2(2f, 5f);

    [Tooltip("線の速さ(px/秒)。この間でランダム")]
    [SerializeField] private Vector2 streakSpeed = new Vector2(900f, 1500f);

    [Tooltip("線の色(透明度もここで決める)")]
    [SerializeField] private Color streakColor = new Color(1f, 1f, 1f, 0.75f);

    [Header("葉っぱ・紙切れ")]
    [Tooltip("数")]
    [SerializeField] private int leafCount = 18;

    [Tooltip("大きさ(px)")]
    [SerializeField] private Vector2 leafSize = new Vector2(10f, 5f);

    [Tooltip("速さ(px/秒)。この間でランダム")]
    [SerializeField] private Vector2 leafSpeed = new Vector2(500f, 900f);

    [Tooltip("色。この中からランダム")]
    [SerializeField] private Color[] leafColors =
    {
        new Color(0.47f, 0.75f, 0.31f), // 緑の葉
        new Color(0.90f, 0.67f, 0.24f), // 黄色の葉
        Color.white,                    // 紙切れ
    };

    [Header("「ビュオォォ!」の文字")]
    [Tooltip("文字(空欄 = 出さない)。FinishText をコピーして色を変えたもの")]
    [SerializeField] private TMP_Text windText;

    [Tooltip("文字が出ている秒数")]
    [SerializeField] private float textSeconds = 1.2f;

    [Header("音(SoundLibrary のID。空欄 = 鳴らさない)")]
    [SerializeField] private string windSoundId = "Butsukekko_Wind";

    // 1本(1枚)分の動き
    private class Mover
    {
        public RectTransform rect;
        public Image image;
        public float startDelay; // 吹き始めてから動き出すまでの秒数
        public float y;          // 高さ(画面の中心からの px)
        public float speed;
        public float wobble;     // 上下にゆれる大きさ
        public float spin;       // 回る速さ(葉っぱだけ)
        public float phase;      // ゆれ方をばらばらにする
    }

    private readonly List<Mover> streaks = new List<Mover>();
    private readonly List<Mover> leaves = new List<Mover>();
    private RectTransform area;
    private Vector3 textBaseScale = Vector3.one;
    private Color textBaseColor = Color.white;

    private void Awake()
    {
        area = (RectTransform)transform;

        for (int i = 0; i < streakCount; i++) { streaks.Add(CreateMover("Streak", streakColor)); }
        for (int i = 0; i < leafCount; i++)
        {
            Color c = leafColors.Length > 0 ? leafColors[i % leafColors.Length] : Color.white;
            Mover leaf = CreateMover("Leaf", c);
            leaf.rect.sizeDelta = leafSize;
            leaves.Add(leaf);
        }

        if (windText != null)
        {
            textBaseScale = windText.transform.localScale;
            textBaseColor = windText.color;
            windText.gameObject.SetActive(false);
        }
    }

    private void OnEnable()
    {
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
    }

    private void OnDisable()
    {
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        StopAllCoroutines();
        HideAll();
    }

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName == ButsukekkoMinigame.WindEventName) { Play(); }
    }

    /// <summary>風を吹かせる(確認用に、インスペクターの右クリックからも呼べる)</summary>
    [ContextMenu("風を吹かせる(確認用)")]
    public void Play()
    {
        StopAllCoroutines();
        if (!string.IsNullOrEmpty(windSoundId)) { SoundManager.Instance.PlaySe(windSoundId); }
        StartCoroutine(BlowRoutine());
        if (windText != null) { StartCoroutine(TextRoutine()); }
    }

    // 線と葉っぱを1つ作る(子にして、最初は隠しておく)
    private Mover CreateMover(string objectName, Color color)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(transform, false);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false; // ボタンなどの邪魔をしない

        go.SetActive(false);
        return new Mover { rect = (RectTransform)go.transform, image = image };
    }

    private IEnumerator BlowRoutine()
    {
        float width = area.rect.width;
        float height = area.rect.height;

        // 1本ずつ、動き出す時間・高さ・速さをばらばらにする(同じ動きに見えないように)
        foreach (Mover s in streaks)
        {
            s.startDelay = Random.Range(0f, duration * 0.6f);
            s.y = Random.Range(-height * 0.5f, height * 0.5f);
            s.speed = Random.Range(streakSpeed.x, streakSpeed.y);
            s.wobble = Random.Range(3f, 10f);
            s.phase = Random.Range(0f, Mathf.PI * 2f);
            s.rect.sizeDelta = new Vector2(Random.Range(streakLength.x, streakLength.y), Random.Range(streakThickness.x, streakThickness.y));
        }
        foreach (Mover l in leaves)
        {
            l.startDelay = Random.Range(0f, duration * 0.6f);
            l.y = Random.Range(-height * 0.5f, height * 0.5f);
            l.speed = Random.Range(leafSpeed.x, leafSpeed.y);
            l.wobble = Random.Range(15f, 40f);
            l.spin = Random.Range(360f, 900f) * (Random.value < 0.5f ? -1f : 1f);
            l.phase = Random.Range(0f, Mathf.PI * 2f);
        }

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            // 吹き始めと吹き終わりは、全体を少し薄くする
            float envelope = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((duration - t) / 0.4f);

            foreach (Mover s in streaks) { MoveOne(s, t, width, envelope, false); }
            foreach (Mover l in leaves) { MoveOne(l, t, width, 1f, true); }
            yield return null;
        }

        HideAll();
    }

    // 左の画面の外から、右の画面の外へ動かす
    private void MoveOne(Mover m, float t, float width, float alpha, bool isLeaf)
    {
        float local = t - m.startDelay;
        float startX = -width * 0.5f - m.rect.sizeDelta.x; // 左の画面の外
        float x = startX + m.speed * local;

        bool visible = local >= 0f && x < width * 0.5f + m.rect.sizeDelta.x;
        if (m.rect.gameObject.activeSelf != visible) { m.rect.gameObject.SetActive(visible); }
        if (!visible) { return; }

        float y = m.y + Mathf.Sin(local * 6f + m.phase) * m.wobble;
        m.rect.anchoredPosition = new Vector2(x, y);
        if (isLeaf) { m.rect.localRotation = Quaternion.Euler(0f, 0f, m.spin * local); }

        Color c = m.image.color;
        c.a = (isLeaf ? 1f : streakColor.a) * alpha;
        m.image.color = c;
    }

    // 「ビュオォォ!」: ポンと大きく出て、少しゆれて、最後に薄くなって消える
    private IEnumerator TextRoutine()
    {
        windText.gameObject.SetActive(true);
        Color baseColor = textBaseColor; // 途中でやり直しても、薄くなった色を元にしないように

        for (float t = 0f; t < textSeconds; t += Time.deltaTime)
        {
            float k = t / textSeconds;
            float pop = t < 0.15f ? Mathf.Lerp(0.5f, 1.15f, t / 0.15f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((t - 0.15f) / 0.15f));
            windText.transform.localScale = textBaseScale * pop;
            windText.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 30f) * 3f * (1f - k)); // 風でゆれる
            Color c = baseColor;
            c.a = baseColor.a * Mathf.Clamp01((1f - k) / 0.3f); // 最後の3割で消える
            windText.color = c;
            yield return null;
        }

        windText.color = baseColor;
        windText.transform.localScale = textBaseScale;
        windText.transform.localRotation = Quaternion.identity;
        windText.gameObject.SetActive(false);
    }

    private void HideAll()
    {
        foreach (Mover s in streaks) { if (s.rect != null) { s.rect.gameObject.SetActive(false); } }
        foreach (Mover l in leaves) { if (l.rect != null) { l.rect.gameObject.SetActive(false); } }
        if (windText != null) { windText.gameObject.SetActive(false); }
    }
}
