using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ の撮影台の足元に出す目印(全員の端末で動く)。
/// 台の足元から光の輪が広がって消える、をくり返す。
/// 撮影台(CameraStand.prefab)の子の「Marker」に付いている。台の番号は、親の名前「CameraStand_番号」から読む。
///
///   台決定 → このラウンドで撮影する台の足元にだけ出す
///   撮影   → 消す
///
/// 写真には写らない(台ごと CameraCenterPhotographer が隠すため)。
/// 輪の絵は Tools/Camera Center Effects/Generate で作り直す。
/// </summary>
public class CameraCenterStandMarker : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [Tooltip("光の色")]
    [SerializeField] private Color color = new Color(1f, 0.97f, 0.8f);

    [Header("光の輪")]
    [SerializeField] private MeshRenderer[] rings = new MeshRenderer[0];

    [Tooltip("輪が出るときの大きさ(直径 m)")]
    [SerializeField, Min(0f)] private float ringStartSize = 1.4f;

    [Tooltip("輪が消えるときの大きさ(直径 m)")]
    [SerializeField, Min(0f)] private float ringEndSize = 3.2f;

    [Tooltip("輪が1つ広がりきるまでの秒数")]
    [SerializeField, Min(0.1f)] private float ringSeconds = 1.6f;

    [Tooltip("輪の濃さ(出たとき。広がるにつれて消える)")]
    [SerializeField, Range(0f, 1f)] private float ringAlpha = 0.9f;

    [Header("撮影の直前")]
    [Tooltip("オンにすると、撮影の直前だけ輪を速く広げる(撮影の予告)")]
    [SerializeField] private bool brightenBeforeShot = false;

    [Tooltip("撮影の何秒前から速くするか")]
    [SerializeField, Min(0f)] private float brightenSeconds = 1f;

    [Tooltip("速くしている間、輪をどれだけ速くするか(倍)")]
    [SerializeField, Min(1f)] private float brightenSpeed = 2.5f;

    private MaterialPropertyBlock block;
    private int standIndex = -1;
    private bool isOn;
    private float ringTime;   // 輪の進み具合(撮影の直前は速く進める)

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        standIndex = ReadStandIndex();
        SetOn(false);
    }

    private void OnEnable()
    {
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
        MinigameInfo.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        MinigameInfo.OnPhaseChanged -= HandlePhaseChanged;
    }

    // 親の名前「CameraStand_3」から、台の番号(0から数える。この例なら 2)を読む
    private int ReadStandIndex()
    {
        Transform stand = transform.parent;
        if (stand == null) return -1;

        string name = stand.name;
        int underscore = name.LastIndexOf('_');
        if (underscore >= 0 && int.TryParse(name.Substring(underscore + 1), out int number)) return number - 1;

        Debug.LogWarning($"[CameraCenter] 撮影台の名前「{name}」から台の番号が読めません(CameraStand_番号 にしてください)");
        return -1;
    }

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        switch (eventName)
        {
            case CameraCenterMinigame.StandEventName:
                SetOn(value.IntValue == standIndex);
                break;

            case CameraCenterMinigame.ShutterEventName:
                SetOn(false);
                break;
        }
    }

    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        if (phase == MinigamePhase.GameEnd || phase == MinigamePhase.Result) SetOn(false);
    }

    private void SetOn(bool on)
    {
        if (on && !isOn) ringTime = 0f;
        isOn = on;

        if (!on)
        {
            foreach (MeshRenderer ring in rings) SetAlpha(ring, 0f);
        }
    }

    private void Update()
    {
        if (!isOn) return;

        float remaining = MinigameInfo.RemainingTime;
        bool brighten = brightenBeforeShot && MinigameInfo.Phase == MinigamePhase.Playing
            && remaining > 0f && remaining <= brightenSeconds;

        ringTime += Time.deltaTime * (brighten ? brightenSpeed : 1f);

        for (int i = 0; i < rings.Length; i++)
        {
            // 輪どうしは間をあけて順番に出す。出た瞬間はすっと現れ、広がるにつれて消える
            float progress = Mathf.Repeat(ringTime / ringSeconds + (float)i / rings.Length, 1f);
            float size = Mathf.Lerp(ringStartSize, ringEndSize, progress);
            rings[i].transform.localScale = new Vector3(size, size, 1f);
            float fadeIn = Mathf.Clamp01(progress / 0.1f);
            SetAlpha(rings[i], ringAlpha * fadeIn * (1f - progress));
        }
    }

    // 消えているときも Renderer は付けたままにして、濃さ 0 で見えなくする
    // (写真を撮るときに台ごと隠す・戻す処理と、ぶつからないようにするため)
    private void SetAlpha(MeshRenderer target, float alpha)
    {
        if (target == null) return;
        Color c = color;
        c.a = alpha;
        target.GetPropertyBlock(block);
        block.SetColor(BaseColorId, c);
        target.SetPropertyBlock(block);
    }
}
