using UnityEngine;

/// <summary>
/// パンチが当たったときのエフェクト(白いギザギザ ＋ 小さい★が3つ周りに散る。合計0.25秒くらい)。
/// シーンには何も置かなくてよい(ゲームが始まったら自動で PlayerPunch の知らせを聞く)。
///
/// PlayerPunch が全員の画面で「パンチを受けた」を知らせてくるので、全員の端末で出る。
/// パンチはどのシーンでもできるので、エフェクトもどのシーンでも出る(音の PlayerPunchSounds と同じ)。
///
/// 本体は Resources/Effects/PunchHitEffect.prefab。最初に当たったときに1つだけ作り、シーンをまたいで使い回す
/// (パーティクルはワールド座標に出すので、同時に何人当たっても1つで足りる)。
/// 見た目(形・色・時間)は Tools/Punch Hit Effect/Generate で作り直す。
/// 出す場所・大きさ・★の飛び方は、プレハブのこのコンポーネントの値で調整する。
/// </summary>
public class PunchHitEffect : MonoBehaviour
{
    private const string ResourcePath = "Effects/PunchHitEffect";

    private static PunchHitEffect instance;
    private static bool loadFailed;

    [SerializeField] private ParticleSystem burst;
    [SerializeField] private ParticleSystem stars;

    [Header("出す場所")]
    [Tooltip("足元からの高さ(m)。拳が当たる高さ")]
    [SerializeField] private float hitHeight = 1.1f;

    [Tooltip("殴られた人の中心から、殴った人の方へずらす距離(m)。体の表面あたりに出す")]
    [SerializeField] private float towardAttacker = 0.45f;

    [Tooltip("カメラの方へずらす距離(m)。頭や体にめり込んで隠れないように")]
    [SerializeField] private float towardCamera = 0.6f;

    [Header("ギザギザ")]
    [Tooltip("ギザギザの大きさ(m)。いちばん長いトゲの先から先まで")]
    [SerializeField] private float burstSize = 1.3f;

    [Header("★")]
    [SerializeField] private int starCount = 3;

    [Tooltip("★の大きさ(m)")]
    [SerializeField] private float starSize = 0.34f;

    [Tooltip("★が出るときの、中心からの距離(m)")]
    [SerializeField] private float starStartDistance = 0.48f;

    [Tooltip("★が外へ飛ぶ速さ(m/秒)")]
    [SerializeField] private float starSpeed = 2.9f;

    private Renderer[] renderers;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        // ドメインリロードなしで Play し直したときに二重に登録しないよう、先に外してから登録する
        PlayerPunch.HitReceived -= HandleHitReceived;
        PlayerPunch.HitReceived += HandleHitReceived;
        instance = null;
        loadFailed = false;
    }

    private static void HandleHitReceived(PlayerPunch player, Vector3 direction)
    {
        PunchHitEffect effect = GetInstance();
        if (effect != null) effect.Play(player.transform.position, direction);
    }

    /// <summary>
    /// PlayerPunch を使わずにエフェクトだけを出す(開始前演出の人形など)。
    /// victimPosition = 殴られた人の足元、direction = 殴った人から殴られた人へ向かう向き。
    /// </summary>
    public static void PlayAt(Vector3 victimPosition, Vector3 direction)
    {
        PunchHitEffect effect = GetInstance();
        if (effect != null) effect.Play(victimPosition, direction);
    }

    private static PunchHitEffect GetInstance()
    {
        if (instance != null || loadFailed) return instance;

        PunchHitEffect prefab = Resources.Load<PunchHitEffect>(ResourcePath);
        if (prefab == null)
        {
            loadFailed = true;
            Debug.LogWarning("[PunchHitEffect] Resources/" + ResourcePath + " が見つかりません。Tools/Punch Hit Effect/Generate を実行してください");
            return null;
        }

        instance = Instantiate(prefab);
        instance.name = prefab.name;
        DontDestroyOnLoad(instance.gameObject);
        return instance;
    }

    /// <summary>
    /// 写真を撮る間だけ隠すためのもの(カメラの中心に写れ の撮影で使う)。まだ一度も出ていなければ何もしない。
    /// </summary>
    public static void SetVisible(bool visible)
    {
        if (instance == null) return;
        if (instance.renderers == null) instance.renderers = instance.GetComponentsInChildren<Renderer>();

        foreach (Renderer target in instance.renderers)
        {
            if (target != null) target.enabled = visible;
        }
    }

    /// <summary>
    /// 殴られた人の足元の位置と、殴った人から殴られた人へ向かう向きから、当たった場所にエフェクトを出す。
    /// </summary>
    public void Play(Vector3 victimPosition, Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f) direction.Normalize();

        Vector3 position = victimPosition + Vector3.up * hitHeight - direction * towardAttacker;

        // カメラの方へ少し出して、カメラから見た向き(右・上)で★を散らす
        Vector3 right = Vector3.right;
        Vector3 up = Vector3.up;
        Camera view = Camera.main;
        if (view != null)
        {
            position += (view.transform.position - position).normalized * towardCamera;
            right = view.transform.right;
            up = view.transform.up;
        }

        // 毎回ちがう向きにする(同じ形が続くと単調に見えるため)
        float angle = Random.Range(0f, 360f);

        var burstParams = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = Vector3.zero,
            startSize = burstSize,
            rotation = angle,
        };
        burst.Emit(burstParams, 1);

        for (int i = 0; i < starCount; i++)
        {
            // ★はギザギザと同じ向きから、等間隔に散らす
            float radian = (angle + i * 360f / starCount) * Mathf.Deg2Rad;
            Vector3 outward = right * Mathf.Cos(radian) + up * Mathf.Sin(radian);

            var starParams = new ParticleSystem.EmitParams
            {
                position = position + outward * starStartDistance,
                velocity = outward * starSpeed,
                startSize = starSize,
                rotation = Random.Range(0f, 360f),
            };
            stars.Emit(starParams, 1);
        }
    }
}
