using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ のカメラマンの動き(全員の端末で、それぞれ動かす見た目だけのキャラクター)。
///
/// 争いの時間(撮影までの6秒)に合わせて、次の順に動く
///   0. 待機 : 台が決まったら、画面の外の道順の始まりに立って待つ
///   1. 入場 : 画面の外からカメラを抱えて歩いてきて、台に飛び乗る(ふつうは entranceSeconds = 2秒。遠い台は少し長くなる)
///   2. 調整 : のぞき込む・縦に構える・しゃがむ・ズームする…(adjustPoses の表のとおり。最後の姿勢がちょうど時間切れ(撮影)で終わる)
///   3. 撮影 : 時間切れから動きを止め、「撮影」の出来事が届いた瞬間にフラッシュをたく
/// 写真を閉じて次のラウンドに進むときに、次の台へ向かう道順の始まりに移り、また外から歩いてくる。
///
/// 動きは「始まってからの秒数」だけで決まるので、通信で位置を送らなくても全員の画面で同じ動きになる。
/// Animator と同じオブジェクトに付ける(OnAnimatorIK は Animator と同じオブジェクトにしか呼ばれないため)。
/// </summary>
[RequireComponent(typeof(Animator))]
public class CameraCenterCameraman : MonoBehaviour
{
    /// <summary>調整中の姿勢1つ分。表の上から順に、なめらかにつながる</summary>
    [Serializable]
    private struct AdjustPose
    {
        [Tooltip("何をしているところか(見やすくするためのメモ。動きには影響しない)")]
        public string memo;

        [Tooltip("この姿勢になる時刻。0 = 台に乗った瞬間、1 = 時間切れ(撮影)")]
        [Range(0f, 1f)] public float time;

        [Tooltip("しゃがむ深さ(m)")]
        public float crouch;

        [Tooltip("体の傾き(度)。+ = 前のめり、- = のけぞる")]
        public float lean;

        [Tooltip("カメラの高さ。0 = 胸の前に下ろす、1 = 顔の前に構える")]
        [Range(0f, 1f)] public float raise;

        [Tooltip("カメラの上下の向き(度)。+ = 下向き")]
        public float cameraPitch;

        [Tooltip("カメラの回転(度)。90 = 縦に構える")]
        public float cameraRoll;

        [Tooltip("レンズの伸び(ズーム)。0 = 縮む、1 = いっぱいに伸びる")]
        [Range(0f, 1f)] public float zoom;
    }

    [Header("入場")]
    [Tooltip("台ごとの道順。上から台1、台2…の順。それぞれの子を上から順に通り、最後の子(台の上)に立つ")]
    [SerializeField] private List<Transform> routes = new List<Transform>();

    [Tooltip("外から歩いてきて、台に乗り終わるまでの秒数。道順が長くて Max Entrance Speed を超えるときは、その分だけ長くなる")]
    [SerializeField, Min(0.1f)] private float entranceSeconds = 2f;

    [Tooltip("入場の速さの上限(m/秒)。画面の外から遠い台でも、不自然な速さにならないようにする")]
    [SerializeField, Min(0.1f)] private float maxEntranceSpeed = 5.5f;

    [Tooltip("そのうち、台に飛び乗るのに使う秒数")]
    [SerializeField, Min(0.05f)] private float hopSeconds = 0.4f;

    [Tooltip("飛び乗るときの山の高さ(m)")]
    [SerializeField, Min(0f)] private float hopHeight = 0.35f;

    [Tooltip("道順の点から、キャラクターの基準点までの高さ(m)。基準点が足の裏より上にあるモデルなので、その分だけ持ち上げる")]
    [SerializeField] private float groundOffset = 0.28f;

    [Tooltip("歩くアニメーションの足の運びに合う速さ(m/秒)")]
    [SerializeField, Min(0.1f)] private float walkAnimationSpeed = 2.2f;

    [Tooltip("走るアニメーションの足の運びに合う速さ(m/秒)")]
    [SerializeField, Min(0.1f)] private float runAnimationSpeed = 5f;

    [Header("調整(台に乗ってから撮影まで)")]
    [SerializeField] private List<AdjustPose> adjustPoses = new List<AdjustPose>();

    [Header("カメラの持ち方(キャラクターの足元から見た位置)")]
    [Tooltip("手に持つカメラ")]
    [SerializeField] private Transform cameraProp;

    [Tooltip("ズームで伸びる筒")]
    [SerializeField] private Transform lens;

    [Tooltip("ズームで伸びる長さ(m)")]
    [SerializeField] private float lensExtendLength = 0.1f;

    [Tooltip("右手・左手で持つ場所")]
    [SerializeField] private Transform rightGrip;
    [SerializeField] private Transform leftGrip;

    [Tooltip("胸の前に下ろしたときの位置")]
    [SerializeField] private Vector3 loweredPosition = new Vector3(0f, 0.6f, 0.6f);

    [Tooltip("顔の前に構えたときの位置")]
    [SerializeField] private Vector3 raisedPosition = new Vector3(0f, 0.9f, 0.74f);

    [Header("当たり判定")]
    [Tooltip("プレイヤーがカメラマンやカメラにめり込まないようにする見えない壁。カメラマンが画面に出ている間だけ働く")]
    [SerializeField] private Collider[] blockers = new Collider[0];

    [Header("フラッシュ")]
    [Tooltip("光の絵(いつもカメラの方を向く)")]
    [SerializeField] private Transform flashSprite;

    [Tooltip("まわりを照らすライト")]
    [SerializeField] private Light flashLight;

    [Tooltip("フラッシュが消えるまでの秒数")]
    [SerializeField, Min(0.05f)] private float flashSeconds = 0.5f;

    [Tooltip("光の絵のいちばん大きいときの大きさ(m)")]
    [SerializeField] private float flashSize = 7f;

    [Tooltip("ライトのいちばん明るいときの強さ")]
    [SerializeField] private float flashIntensity = 12f;

    [Tooltip("シャッターを切った反動で、カメラが跳ね上がる角度(度)")]
    [SerializeField] private float recoilAngle = 10f;

    [Header("着地")]
    [Tooltip("台に飛び乗ったときに足元に出す土煙(Tools/Camera Center Effects/Generate で作る)")]
    [SerializeField] private ParticleSystem landingDust;

    // この端末の時計が、サーバーの時計とこれ以上ずれたら合わせ直す(秒)
    private const float ResyncThreshold = 0.15f;

    // 構えたまま待つとき、台に乗ってからカメラを顔の前に上げ終わるまでの秒数
    private const float SteadyRaiseSeconds = 0.35f;

    // 光の絵を、フラッシュの位置から画面の手前へ出す距離(m)
    private const float FlashForward = 1.5f;

    // 着地からこれ以上たってから気づいたとき(途中参加など)は、土煙を出さない(秒)
    private const float LandingDustLateLimit = 0.2f;

    private static readonly int MoveParameter = Animator.StringToHash("Move");
    private static readonly int MoveSpeedParameter = Animator.StringToHash("MoveSpeed");

    private Animator animator;
    private Renderer[] renderers;
    private Vector3 lensRestPosition;

    private bool isShown;           // 画面に出ているか(道順の始まりで待っている間も含む)
    private bool isPlaying;         // 入場〜撮影の動きをしている最中か
    private bool isSteady;          // 台の上で、構えたまま待つか(false = 調整の表のとおりに動く)
    private float elapsed;          // 動き始めてからの秒数
    private float totalSeconds;     // 動き始めてから時間切れ(撮影)までの秒数
    private int standIndex;
    private float flashElapsed = -1f; // フラッシュをたいてからの秒数(-1 = たいていない)

    // 今の道順の点と、歩く部分(最後に飛び乗る手前まで)の長さ
    private readonly List<Vector3> routePoints = new List<Vector3>();
    private float walkLength;
    private float walkSeconds;     // 歩く部分にかける秒数
    private float arrivalSeconds;  // 台に乗り終わるまでの秒数(歩く + 飛び乗る)

    // 今のフレームの姿勢(OnAnimatorIK で体とカメラに反映する)
    private AdjustPose currentPose;
    private bool isOnStand;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        renderers = GetComponentsInChildren<Renderer>(true);
        lensRestPosition = lens.localPosition;
        StopFlash();
    }

    private void Start()
    {
        // 写真に写さない係(CameraCenterPhotographer)が Awake で Renderer を集め終わってから隠す
        SetVisible(false);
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
        switch (eventName)
        {
            case CameraCenterMinigame.StandEventName:
                // 道順の始まりに立って待つ(歩き始めるのは、争いが始まったとき)
                Prepare(value.IntValue);
                break;

            case CameraCenterMinigame.ShutterEventName:
                PlayFlash();
                break;
        }
    }

    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        // 写真を閉じて次のラウンドへ進むとき・リザルトでは、いったん消える
        if (phase == MinigamePhase.RoundReset || phase == MinigamePhase.Result)
        {
            Hide();
        }
    }

    /// <summary>
    /// 台へ向かう道順の始まりに立たせて、待たせておく。
    /// (前のラウンドの写真が閉じるのと同時に立つので、急に現れたようには見えない)
    /// </summary>
    public void Prepare(int stand)
    {
        if (stand < 0 || stand >= routes.Count || routes[stand].childCount < 2)
        {
            Debug.LogWarning($"[CameraCenter] 台{stand + 1}のカメラマンの道順がありません");
            return;
        }

        standIndex = stand;
        elapsed = 0f;
        isPlaying = false;
        isShown = true;
        BuildRoute(routes[stand]);
        StopFlash();
        SetVisible(true);

        // 歩き始める前の位置に置いて、足は止めておく
        UpdateMotion();
        SetMoveAnimation(0f);
    }

    /// <summary>
    /// 入場から撮影の構えまでを始める。seconds = 始まってから撮影(時間切れ)までの秒数。
    /// steady = true にすると、台に乗ったらすぐに構えて、撮影までそのまま待つ(開始前演出で使う)。
    /// </summary>
    public void Play(int stand, float seconds, bool steady = false)
    {
        isSteady = steady;
        Prepare(stand);
        if (!isShown) return;

        totalSeconds = Mathf.Max(seconds, arrivalSeconds + 0.1f);
        isPlaying = true;
    }

    /// <summary>カメラマンを消して、動きを止める</summary>
    public void Hide()
    {
        isPlaying = false;
        isShown = false;
        StopFlash();
        SetVisible(false);
    }

    /// <summary>
    /// フラッシュをたく。光るのは次の Update からなので、同じ瞬間に撮る写真には光が写り込まない。
    /// </summary>
    public void PlayFlash()
    {
        if (isPlaying) flashElapsed = 0f;
    }

    // 足元に土煙を出す(土煙はカメラマンの子なので、今の足元から出る)
    private void PlayLandingDust()
    {
        if (landingDust == null) return;
        landingDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        landingDust.Play(true);
    }

    private void Update()
    {
        // 争いが始まったら動き出す。始まりの合図ではなく残り時間を見て始めるので、
        // 合図と残り時間の届く順番が端末によって違っても、正しい長さで動ける
        bool isCompeting = MinigameInfo.Phase == MinigamePhase.Playing
            && MinigameInfo.RemainingTime > 0f && MinigameInfo.ElapsedTime >= 0f;

        if (isCompeting && !isPlaying)
        {
            Play(standIndex, MinigameInfo.ElapsedTime + MinigameInfo.RemainingTime);
        }
        if (!isPlaying) return;

        elapsed += Time.deltaTime;

        // ふだんは自分の時計でなめらかに進め、サーバーと大きくずれたときだけ合わせ直す
        if (isCompeting && Mathf.Abs(elapsed - MinigameInfo.ElapsedTime) > ResyncThreshold)
        {
            elapsed = MinigameInfo.ElapsedTime;
        }

        UpdateMotion();
        UpdateFlash();
    }

    // ---------------------------------------------------------------- 動き

    // 今の秒数から、立つ位置と姿勢を決める
    private void UpdateMotion()
    {
        bool wasOnStand = isOnStand;
        isOnStand = elapsed >= arrivalSeconds;

        // 着地した瞬間に土煙を出す(途中から参加して、着地をとっくに過ぎていたときは出さない)
        if (isPlaying && !wasOnStand && isOnStand && elapsed - arrivalSeconds < LandingDustLateLimit)
        {
            PlayLandingDust();
        }

        if (isOnStand)
        {
            UpdateAdjust();
        }
        else
        {
            UpdateEntrance();
        }
    }

    // 入場 : 道順に沿って歩き、最後に台へ飛び乗る
    private void UpdateEntrance()
    {
        // カメラは胸の前に抱えておく
        currentPose = new AdjustPose();

        if (elapsed < walkSeconds)
        {
            float speed = walkLength / walkSeconds;
            Vector3 position = GetRoutePosition(speed * elapsed, out Vector3 direction);
            transform.SetPositionAndRotation(position, LookFlat(direction));
            SetMoveAnimation(speed);
            return;
        }

        // 飛び乗る : 山なりに台の上へ。着地までにステージの方を向く
        Vector3 from = routePoints[routePoints.Count - 2];
        Vector3 to = routePoints[routePoints.Count - 1];
        float t = Mathf.Clamp01((elapsed - walkSeconds) / hopSeconds);
        Vector3 hop = Vector3.Lerp(from, to, t);
        hop.y += Mathf.Sin(t * Mathf.PI) * hopHeight;
        Quaternion rotation = Quaternion.Slerp(LookFlat(to - from), GetStandRotation(), Mathf.SmoothStep(0f, 1f, t));
        transform.SetPositionAndRotation(hop, rotation);
        SetMoveAnimation(0f);
    }

    // 調整 : 姿勢の表をなめらかにつなぐ。時間切れの後は、最後の姿勢(撮影の構え)のまま待つ
    private void UpdateAdjust()
    {
        float progress = Mathf.Clamp01((elapsed - arrivalSeconds) / (totalSeconds - arrivalSeconds));
        currentPose = isSteady ? GetSteadyPose() : EvaluatePose(progress);

        // 体はずっとステージの中心に向けておく(どの方向を撮るのかが、プレイヤーに分かるように)
        transform.SetPositionAndRotation(routePoints[routePoints.Count - 1], GetStandRotation());
        SetMoveAnimation(0f);
    }

    // 構えたまま待つときの姿勢 : カメラを下ろしたところから、表の最後の姿勢(撮影の構え)へ上げて止まる
    private AdjustPose GetSteadyPose()
    {
        AdjustPose pose = EvaluatePose(1f);
        float t = Mathf.SmoothStep(0f, 1f, (elapsed - arrivalSeconds) / SteadyRaiseSeconds);
        pose.lean *= t;
        pose.raise *= t;
        pose.cameraPitch *= t;
        pose.zoom *= t;
        return pose;
    }

    // 姿勢の表から、今の進み具合(0〜1)の姿勢を求める
    private AdjustPose EvaluatePose(float progress)
    {
        if (adjustPoses.Count == 0) return new AdjustPose { raise = 1f };

        int next = 0;
        while (next < adjustPoses.Count && adjustPoses[next].time <= progress) next++;
        if (next == 0) return adjustPoses[0];
        if (next == adjustPoses.Count) return adjustPoses[next - 1];

        AdjustPose a = adjustPoses[next - 1];
        AdjustPose b = adjustPoses[next];
        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.time, b.time, progress));

        AdjustPose pose = new AdjustPose();
        pose.crouch = Mathf.Lerp(a.crouch, b.crouch, t);
        pose.lean = Mathf.Lerp(a.lean, b.lean, t);
        pose.raise = Mathf.Lerp(a.raise, b.raise, t);
        pose.cameraPitch = Mathf.Lerp(a.cameraPitch, b.cameraPitch, t);
        pose.cameraRoll = Mathf.Lerp(a.cameraRoll, b.cameraRoll, t);
        pose.zoom = Mathf.Lerp(a.zoom, b.zoom, t);
        return pose;
    }

    // Animator が体を動かした後に呼ばれる(Animator Controller の Layer の IK Pass をオンにしておく)
    // ここで 体の傾き → カメラの位置 → 両手 の順に合わせる
    private void OnAnimatorIK(int layerIndex)
    {
        if (!isShown) return;

        // 台の上では、しゃがんだり傾いたりしても足の裏が動かないように、足の位置を固定する
        float footWeight = isOnStand ? 1f : 0f;
        PinFoot(AvatarIKGoal.LeftFoot, footWeight);
        PinFoot(AvatarIKGoal.RightFoot, footWeight);

        // 体のしゃがみと傾き
        Quaternion lean = Quaternion.AngleAxis(currentPose.lean, transform.right);
        Vector3 bodyOffset = Vector3.down * currentPose.crouch;
        animator.bodyPosition += bodyOffset;
        animator.bodyRotation = lean * animator.bodyRotation;

        // カメラは体に付いてくる(腰を中心に、体と同じだけ傾ける)
        float recoil = flashElapsed >= 0f ? Mathf.Clamp01(1f - flashElapsed / flashSeconds) * recoilAngle : 0f;
        Vector3 hold = transform.TransformPoint(Vector3.Lerp(loweredPosition, raisedPosition, currentPose.raise)) + bodyOffset;
        hold = animator.bodyPosition + lean * (hold - animator.bodyPosition);
        Quaternion holdRotation = lean * transform.rotation
            * Quaternion.Euler(currentPose.cameraPitch - recoil, 0f, 0f)
            * Quaternion.Euler(0f, 0f, currentPose.cameraRoll);
        cameraProp.SetPositionAndRotation(hold, holdRotation);
        lens.localPosition = lensRestPosition + Vector3.forward * (lensExtendLength * currentPose.zoom);

        // 両手をカメラの持ち手に合わせる
        HoldGrip(AvatarIKGoal.RightHand, rightGrip);
        HoldGrip(AvatarIKGoal.LeftHand, leftGrip);
    }

    private void PinFoot(AvatarIKGoal foot, float weight)
    {
        animator.SetIKPositionWeight(foot, weight);
        animator.SetIKRotationWeight(foot, weight);
        if (weight <= 0f) return;
        animator.SetIKPosition(foot, animator.GetIKPosition(foot));
        animator.SetIKRotation(foot, animator.GetIKRotation(foot));
    }

    private void HoldGrip(AvatarIKGoal hand, Transform grip)
    {
        animator.SetIKPositionWeight(hand, 1f);
        animator.SetIKRotationWeight(hand, 1f);
        animator.SetIKPosition(hand, grip.position);
        animator.SetIKRotation(hand, grip.rotation);
    }

    // 速さに合わせて 待機・歩き・走り を混ぜる。足が滑って見えないように、再生の速さも合わせる
    private void SetMoveAnimation(float speed)
    {
        float move = speed <= walkAnimationSpeed
            ? speed / walkAnimationSpeed
            : 1f + Mathf.InverseLerp(walkAnimationSpeed, runAnimationSpeed, speed);
        animator.SetFloat(MoveParameter, move);
        animator.SetFloat(MoveSpeedParameter, speed > runAnimationSpeed ? speed / runAnimationSpeed : 1f);
    }

    // ---------------------------------------------------------------- 道順

    private void BuildRoute(Transform route)
    {
        routePoints.Clear();
        foreach (Transform point in route) routePoints.Add(point.position + Vector3.up * groundOffset);

        // 最後の区間は台に飛び乗るので、歩く長さには入れない
        // (点が2つしかないときは歩く道がないので、その場から飛び乗るだけになる)
        walkLength = 0f;
        for (int i = 1; i < routePoints.Count - 1; i++)
        {
            walkLength += Vector3.Distance(routePoints[i - 1], routePoints[i]);
        }

        // ふつうは entranceSeconds で着く。遠くて速くなりすぎるときは、上限の速さで着くまでの時間にする
        walkSeconds = Mathf.Max(0.05f, entranceSeconds - hopSeconds, walkLength / maxEntranceSpeed);
        arrivalSeconds = walkSeconds + hopSeconds;
    }

    // 道順の始まりから distance だけ進んだ位置と、そこでの進む向き
    private Vector3 GetRoutePosition(float distance, out Vector3 direction)
    {
        int lastWalk = routePoints.Count - 2;
        direction = routePoints[1] - routePoints[0];
        for (int i = 1; i <= lastWalk; i++)
        {
            Vector3 section = routePoints[i] - routePoints[i - 1];
            direction = section;
            if (distance <= section.magnitude) return routePoints[i - 1] + section.normalized * distance;
            distance -= section.magnitude;
        }
        return routePoints[lastWalk];
    }

    // 台の上で向く向き(道順の最後の点の向き = ステージの中心)
    private Quaternion GetStandRotation()
    {
        Transform route = routes[standIndex];
        return route.GetChild(route.childCount - 1).rotation;
    }

    private static Quaternion LookFlat(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
    }

    // ---------------------------------------------------------------- 見た目

    // フラッシュ : 一瞬で大きく光って、だんだん小さく暗くなる
    private void UpdateFlash()
    {
        if (flashElapsed < 0f) return;

        if (flashElapsed >= flashSeconds)
        {
            StopFlash();
            return;
        }

        float power = 1f - flashElapsed / flashSeconds;
        flashSprite.gameObject.SetActive(true);
        flashSprite.localScale = Vector3.one * (flashSize * power);
        Camera viewCamera = Camera.main;
        if (viewCamera != null)
        {
            // 画面の方を向け、カメラマンの頭に隠れないように少し手前に出す
            Vector3 source = flashSprite.parent.position;
            Vector3 toView = (viewCamera.transform.position - source).normalized;
            flashSprite.SetPositionAndRotation(source + toView * FlashForward, viewCamera.transform.rotation);
        }

        flashLight.enabled = true;
        flashLight.intensity = flashIntensity * power * power;

        flashElapsed += Time.deltaTime;
    }

    private void StopFlash()
    {
        flashElapsed = -1f;
        flashSprite.gameObject.SetActive(false);
        flashLight.enabled = false;
    }

    // GameObject ごと消すと、出来事を受け取れなくなるので、見た目(Renderer)と当たり判定だけを消す
    private void SetVisible(bool visible)
    {
        foreach (Renderer target in renderers) target.enabled = visible;
        foreach (Collider blocker in blockers) blocker.enabled = visible;
    }
}
