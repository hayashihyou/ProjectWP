using System.Collections;
using UnityEngine;

/// <summary>
/// 「風」の出来事(ButsukekkoMinigame.WindEventName)が届いたら、ステージの小物を風で動かす(見た目だけ)。
/// 動かしたい小物(机の上の紙・ベンチのタオル・床のボール・ホワイトボード など)に付けて、動き方を選ぶ。
///
///   Fly   : ひらひら舞い上がって、回りながら飛んでいき、風下の床にふわっと落ちる(紙・タオル)
///   Roll  : 床を転がっていき、だんだん遅くなって止まる(ボール)
///   Slide : 少しだけ横にずれて、ぐらっとゆれて止まる(キャスター付きのホワイトボード)
///
/// 動く向きは画面の右(風が画面の左から吹いてくるので)。
/// 当たり判定やネットワークとは関係ない(全員の画面で同じ出来事を聞いて、それぞれ動かすだけ)。
/// 次のラウンドの準備・カウントダウンになったら、元の場所に戻す。
/// </summary>
public class ButsukekkoWindProp : MonoBehaviour
{
    public enum MotionType { Fly, Roll, Slide }

    [Tooltip("動き方")]
    [SerializeField] private MotionType motion = MotionType.Roll;

    [Tooltip("動く距離(m)")]
    [SerializeField] private float distance = 3f;

    [Tooltip("動き終わるまでの秒数")]
    [SerializeField] private float duration = 1.2f;

    [Tooltip("風が当たってから動き出すまでの秒数(画面の左から右へ風が通るので、右にある物ほど少し遅らせる)")]
    [SerializeField] private float delay = 0f;

    [Header("Fly(紙・タオル)")]
    [Tooltip("舞い上がる高さ(m)")]
    [SerializeField] private float flyHeight = 1.5f;

    [Tooltip("回る速さ(1秒あたりの角度)")]
    [SerializeField] private float flySpinSpeed = 600f;

    [Tooltip("落ちる床の高さ(ワールドの Y)。厚みの半分くらい浮かせる")]
    [SerializeField] private float landHeight = 0.02f;

    [Header("Roll(ボール)")]
    [Tooltip("ボールの半径(m)。転がるときの回る速さに使う")]
    [SerializeField] private float rollRadius = 0.15f;

    [Header("Slide(ホワイトボード)")]
    [Tooltip("ぐらっとゆれる角度")]
    [SerializeField] private float slideTilt = 4f;

    private Vector3 homePosition;
    private Quaternion homeRotation;
    private bool moved;

    private void Awake()
    {
        homePosition = transform.localPosition;
        homeRotation = transform.localRotation;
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

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName == ButsukekkoMinigame.WindEventName) { Play(); }
    }

    // 次のラウンドのために、元の場所に戻す(1ラウンドだけのときは何も起きない)
    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        if (phase == MinigamePhase.RoundReset || phase == MinigamePhase.Countdown) { ResetHome(); }
    }

    /// <summary>風で動かす(確認用に、インスペクターの右クリックからも呼べる)</summary>
    [ContextMenu("風で動かす(確認用)")]
    public void Play()
    {
        if (moved) { return; }
        moved = true;

        // 画面の右(風下)の向き。高さの成分は消して、床に沿った向きにする
        Vector3 right = Vector3.right;
        Camera cam = Camera.main;
        if (cam != null) { right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized; }

        StartCoroutine(MoveRoutine(right));
    }

    private void ResetHome()
    {
        StopAllCoroutines();
        moved = false;
        transform.SetLocalPositionAndRotation(homePosition, homeRotation);
    }

    private IEnumerator MoveRoutine(Vector3 right)
    {
        if (delay > 0f) { yield return new WaitForSeconds(delay); }

        Vector3 start = transform.position;
        Quaternion startRotation = transform.rotation;
        // 回る向きを物ごとに少し変える(同じ動きに見えないように)
        Vector3 flyAxis = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.3f, 0.3f), -1f).normalized;
        // 転がる軸 : 進む向きと上向きの両方に直角
        Vector3 rollAxis = Vector3.Cross(Vector3.up, right);
        // 紙・タオルが床に落ちたときの向き : 平らなまま、向きだけ少しばらばらにする
        Quaternion landRotation = Quaternion.Euler(0f, startRotation.eulerAngles.y + Random.Range(-90f, 90f), 0f);

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = t / duration;
            switch (motion)
            {
                case MotionType.Fly:
                {
                    // 横 : 最初が速く、落ちてくるにつれて遅くなる
                    float side = distance * (1f - (1f - k) * (1f - k));
                    // 高さ : 元の高さ → 床 へ下がりながら、途中でふわっと浮く。少し上下にひらひら
                    float baseY = Mathf.Lerp(start.y, landHeight, Mathf.SmoothStep(0f, 1f, k));
                    float flutter = Mathf.Sin(t * 12f) * 0.1f * (1f - k);
                    float y = baseY + flyHeight * Mathf.Sin(k * Mathf.PI) + flutter;
                    Vector3 position = start + right * side;
                    position.y = y;

                    // 回りながら飛び、最後の3割で平らな向きに戻って床に寝る
                    Quaternion spinning = Quaternion.AngleAxis(flySpinSpeed * t, flyAxis) * startRotation;
                    float settle = Mathf.Clamp01((k - 0.7f) / 0.3f);
                    transform.SetPositionAndRotation(position, Quaternion.Slerp(spinning, landRotation, settle));
                    break;
                }
                case MotionType.Roll:
                {
                    // 最初が速く、だんだん遅くなって止まる。進んだ距離 ÷ 半径 = 回った角度(ラジアン)
                    float moved01 = 1f - (1f - k) * (1f - k);
                    float travelled = distance * moved01;
                    float angle = travelled / Mathf.Max(0.01f, rollRadius) * Mathf.Rad2Deg;
                    transform.SetPositionAndRotation(start + right * travelled, Quaternion.AngleAxis(angle, rollAxis) * startRotation);
                    break;
                }
                case MotionType.Slide:
                {
                    // 少しずれて止まる。止まるまで、ぐらっぐらっとゆれる
                    float moved01 = 1f - (1f - k) * (1f - k);
                    float tilt = Mathf.Sin(k * Mathf.PI * 3f) * slideTilt * (1f - k);
                    transform.SetPositionAndRotation(start + right * (distance * moved01), Quaternion.AngleAxis(-tilt, rollAxis) * startRotation);
                    break;
                }
            }
            yield return null;
        }
    }
}
