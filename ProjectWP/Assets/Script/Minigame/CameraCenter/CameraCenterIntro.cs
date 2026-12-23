using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ の開始前演出(全員の端末で、それぞれ再生する見た目だけの演出)。
///
/// ゲーム中と同じ俯瞰のカメラのまま、次の順に進む(0秒 = サーバーから「演出の配役」が届いた瞬間)
///   1. 構える     : 参加者の色の人形が、中心に1人・まわりに残りの人で現れる。カメラマンが台に乗って、カメラを構える
///   2. 殴る       : まわりの1人が走ってきて、中心の人を殴って吹き飛ばす
///   3. 位置が変わる : 殴った人が中心に入って、カメラマンの方を向いて立つ。殴られた人は横でがっくしする
///   4. フラッシュ   : カメラマンがフラッシュをたく(「パシャッ」)
/// その後は暗転し、暗い間に人形を片付けて本物のキャラクターを出し、明るくする(この後は準備確認 → ラウンド1)
///
/// スキップ(MinigameInfo.SendSkipIntro)されたら、その端末だけ、その場ですぐに暗転して終わる。
///
/// 本物のキャラクターは演出の間は隠しておき、代わりに人形(演出専用のモデル)を動かす。
/// そのため、プレイヤーのスクリプトや通信には何も足さずに済む。
/// 誰が中心で誰が殴るかはサーバー(CameraCenterMinigame)が決めて「演出の配役」の出来事で送るので、全員の画面で同じ配役になる。
/// 動きは「届いてからの秒数」だけで決まるので、位置を通信で送らなくても全員の画面で同じ動きになる。
/// </summary>
public class CameraCenterIntro : MonoBehaviour
{
    /// <summary>出来事 : 演出の配役(値 = 殴る人の枠。-1 = 殴る人なし, slot = 中心の人の枠)</summary>
    public const string CastEventName = "演出の配役";

    // 人形1人分
    private class Actor
    {
        public int slot;
        public Transform transform;
        public Animator animator;
        public Vector3 spot;       // 最初に立つ位置(床の高さ)
        public float groundOffset; // 床から基準点までの高さ(本物のキャラクターと同じ高さに立たせるため)
    }

    [Header("つなぐもの")]
    [SerializeField] private CameraCenterCameraApplier cameraApplier;
    [SerializeField] private CameraCenterPhotoView photoView;
    [SerializeField] private CameraCenterCameraman cameraman;

    [Tooltip("撮影する台(0 = 台1 = ゲーム画面の手前の台)")]
    [SerializeField, Min(0)] private int standIndex = 0;

    [Header("人形")]
    [Tooltip("人形のモデル(本物と同じ SM_Chibi_Character のプレハブ。通信・操作のスクリプトは外して見た目だけにする)")]
    [SerializeField] private GameObject actorPrefab;

    [Tooltip("人形の大きさ(1 = 本物のキャラクターと同じ)")]
    [SerializeField, Min(0.01f)] private float actorScale = 1f;

    [Tooltip("中心の人が立つ場所")]
    [SerializeField] private Transform centerSpot;

    [Tooltip("まわりの人が立つ場所(人数分だけ上から使う)")]
    [SerializeField] private List<Transform> aroundSpots = new List<Transform>();

    [Tooltip("人形が現れるときに出す煙(カメラマンの着地の土煙など)。空なら出さない")]
    [SerializeField] private ParticleSystem appearEffect;

    [Tooltip("枠(PlayerSlot)が見つからないときの色(1P, 2P, 3P, 4P の順)")]
    [SerializeField]
    private Color[] fallbackColors =
    {
        Color.white,
        new Color(0.75f, 0.6f, 1f),
        new Color(0.4f, 0.9f, 1f),
        new Color(0.6f, 1f, 0.2f),
    };

    [Tooltip("オン = 参加者が1人しかいないとき(エディターで1人で試すとき)、空いている枠を仮の人形で埋めて4人にする")]
    [SerializeField] private bool fillActorsWhenAlone = true;

    [Header("音(SoundLibrary のID。空欄 = 鳴らさない)")]
    [SerializeField] private string punchSoundId = "Player_Punch";
    [SerializeField] private string hitSoundId = "Player_PunchHit";
    [SerializeField] private string shutterSoundId = "CameraCenter_Shutter";

    [Header("時間(秒。0 = 配役が届いた瞬間)")]
    [Tooltip("殴る人が中心の人へ走り出す時刻(カメラマンがカメラを構え終わった後にする)")]
    [SerializeField] private float attackStart = 2.8f;

    [Tooltip("殴る人が中心の人の前まで走る秒数")]
    [SerializeField, Min(0.05f)] private float approachSeconds = 0.5f;

    [Tooltip("パンチを振ってから当たるまで(PlayerPunch の Hit Delay と同じにする)")]
    [SerializeField, Min(0f)] private float punchHitDelay = 0.16f;

    [Tooltip("殴られた人が吹き飛んで着地するまでの秒数")]
    [SerializeField, Min(0.05f)] private float knockSeconds = 0.5f;

    [Tooltip("当たってから、殴った人が中心へ入り始めるまで")]
    [SerializeField, Min(0f)] private float stealDelay = 0.25f;

    [Tooltip("殴った人が中心へ入るのにかかる秒数")]
    [SerializeField, Min(0.05f)] private float stealSeconds = 0.4f;

    [Tooltip("フラッシュをたく時刻(殴った人が中心に入って、立ち止まった後にする)")]
    [SerializeField] private float flashTime = 4.75f;

    [Tooltip("暗くし始める時刻(フラッシュの光が消えたころ)")]
    [SerializeField] private float fadeStart = 5.65f;

    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.3f;

    [Tooltip("暗いまま待つ秒数(本物のキャラクターに入れ替える間)")]
    [SerializeField, Min(0f)] private float blackSeconds = 0.3f;

    [SerializeField, Min(0f)] private float fadeInSeconds = 0.3f;

    [Header("動き")]
    [Tooltip("殴る人が止まる、中心の人からの距離(m)")]
    [SerializeField] private float punchDistance = 1.0f;

    [Tooltip("殴られた人が吹き飛ぶ距離(m)")]
    [SerializeField] private float knockDistance = 1.8f;

    [Tooltip("吹き飛ぶときの山の高さ(m)")]
    [SerializeField] private float knockHeight = 0.6f;

    [Tooltip("殴られたのを見て、まわりの人が驚いて跳ぶ高さ(m)")]
    [SerializeField] private float surpriseHopHeight = 0.3f;

    // Animator のパラメーターとステート(ChibiCharacter_Controler)
    private static readonly int IsRunningParameter = Animator.StringToHash("IsRunning");
    private static readonly int SpeedParameter = Animator.StringToHash("Speed");
    private static readonly int PunchTrigger = Animator.StringToHash("Punch");
    private static readonly int HitTrigger = Animator.StringToHash("Hit");
    private const string CenterPoseState = "Result_3rd";   // 中心の人 : ガッツポーズ
    private const string KnockedPoseState = "Result_4th";  // 吹き飛ばされた人 : がっくし

    // 驚いて跳ぶ秒数
    private const float SurpriseHopSeconds = 0.3f;

    private readonly List<Actor> actors = new List<Actor>();
    private Actor centerActor;
    private Actor attackerActor;

    private bool isPlaying;
    private bool isFinishing;        // 終わりの暗転を始めたか(スキップと時間切れが重なっても、1回だけにする)
    private bool playersHidden;      // 本物のキャラクターを隠しているか
    private bool introFinished;      // 演出を最後まで終えた(または、やらずに進んだ)か
    private bool cameramanUsed;      // 演出でカメラマンを動かしたか
    private float elapsed;
    private float previousElapsed;

    private Vector3 cameraPosition;  // 撮影用カメラの位置(人形がカメラマンの方を向くのに使う)
    private Vector3 knockDirection;  // 殴った人から殴られた人へ向かう向き(水平)
    private Vector3 knockLanding;    // 殴られた人の着地点
    private Vector3 approachEnd;     // 殴る人が止まる位置

    private CancellationTokenSource fadeCts;

    /// <summary>演出全体の秒数(暗くして明るくし終わるまで)。サーバーはこれより少し長く待つ</summary>
    public float TotalSeconds => fadeStart + fadeOutSeconds + blackSeconds + fadeInSeconds;

    private float HitTime => attackStart + approachSeconds + punchHitDelay;


    private void Start()
    {
        // 画面が明るくなる前から、本物のキャラクターを隠しておく(演出の人形と二重に見えないように)
        SetPlayersHidden(true);
    }

    private void OnEnable()
    {
        MinigameInfo.OnCustomEvent += HandleCustomEvent;
        MinigameInfo.OnPhaseChanged += HandlePhaseChanged;
        MinigameInfo.OnIntroSkipped += HandleIntroSkipped;
    }

    private void OnDisable()
    {
        MinigameInfo.OnCustomEvent -= HandleCustomEvent;
        MinigameInfo.OnPhaseChanged -= HandlePhaseChanged;
        MinigameInfo.OnIntroSkipped -= HandleIntroSkipped;
    }

    private void OnDestroy()
    {
        fadeCts?.Cancel();
        fadeCts?.Dispose();
        Cleanup();
    }

    private void HandleCustomEvent(string eventName, MinigameValue value, int slot)
    {
        if (eventName != CastEventName || isPlaying || introFinished) return;
        Play(slot, value.IntValue);
    }

    // この端末でスキップされた(自分で押した、または全員が押し終わった)
    private void HandleIntroSkipped()
    {
        if (introFinished) return;

        if (isPlaying)
        {
            Finish();
            return;
        }

        // 配役が届く前にスキップされたときは、演出を始めない
        introFinished = true;
        Cleanup();
    }

    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        // 配役が届かないまま先へ進んだ(途中から参加した・演出のない設定など)ときは、演出をやめて本物のキャラクターを出す
        bool beforeIntro = phase == MinigamePhase.WaitingForPlayers || phase == MinigamePhase.Intro;
        if (!beforeIntro && !introFinished && !isPlaying)
        {
            introFinished = true;
            Cleanup();
        }
    }

    /// <summary>
    /// 演出に出る枠の一覧(サーバーが配役を決めるのにも使う)。参加者の枠の順。
    /// 1人しかいないときは、設定によって空いている枠を仮の人形で埋める
    /// </summary>
    public List<int> GetActorSlots()
    {
        List<int> slots = new List<int>();
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (slot.SlotIndex >= 0 && !slots.Contains(slot.SlotIndex)) slots.Add(slot.SlotIndex);
        }
        slots.Sort();

        if (fillActorsWhenAlone && slots.Count < 2)
        {
            for (int i = 0; i < fallbackColors.Length && slots.Count < aroundSpots.Count + 1; i++)
            {
                if (!slots.Contains(i)) slots.Add(i);
            }
            slots.Sort();
        }
        return slots;
    }

    // ---------------------------------------------------------------- 再生

    private void Play(int centerSlot, int attackerSlot)
    {
        isPlaying = true;
        elapsed = 0f;
        previousElapsed = -1f;

        cameraApplier.UseStand(standIndex);
        cameraPosition = cameraApplier.Settings.Position;

        CreateActors(centerSlot, attackerSlot);
        Debug.Log($"[CameraCenterIntro] 中心 {centerSlot + 1}P / 殴る人 {(attackerSlot >= 0 ? (attackerSlot + 1) + "P" : "なし")} / 人形 {actors.Count}人");

        // 自分の「あなた」の目印を、自分の代わりの人形に付ける
        Actor mine = FindActor(GetLocalSlotIndex());
        LocalPlayerMarker.FollowTargetOverride = mine != null ? mine.transform : null;
        LocalPlayerMarker.HiddenByPresentation = mine == null;

        // カメラマンは台に乗ったらすぐに構えて、フラッシュまで構えたまま待つ
        if (cameraman != null)
        {
            cameraman.Play(standIndex, flashTime, true);
            cameramanUsed = true;
        }
    }

    private void Update()
    {
        if (playersHidden) LockPlayers();
        if (!isPlaying) return;

        previousElapsed = elapsed;
        elapsed += Time.deltaTime;

        if (!isFinishing) RunCues(); // 暗転が始まった後は、パンチやフラッシュを出さない
        UpdateActors();
    }

    // その時刻を、このフレームで通り過ぎたか(1回だけ true になる)
    private bool Cue(float time) => previousElapsed < time && elapsed >= time;

    // 決まった時刻に1回だけ起きること
    private void RunCues()
    {
        bool hasAttacker = attackerActor != null;

        if (Cue(0.5f) && centerActor != null) PlayState(centerActor, CenterPoseState);

        if (hasAttacker)
        {
            if (Cue(attackStart + approachSeconds))
            {
                attackerActor.animator.SetTrigger(PunchTrigger);
                PlaySound(punchSoundId);
            }
            if (Cue(HitTime))
            {
                centerActor.animator.SetTrigger(HitTrigger);
                PunchHitEffect.PlayAt(centerActor.transform.position, knockDirection);
                PlaySound(hitSoundId);
            }
            if (Cue(HitTime + knockSeconds)) PlayState(centerActor, KnockedPoseState);
        }

        if (Cue(flashTime)) Flash();
        if (Cue(fadeStart)) Finish();
    }

    // ---------------------------------------------------------------- 人形

    private void CreateActors(int centerSlot, int attackerSlot)
    {
        DestroyActors();

        List<int> slots = GetActorSlots();
        if (!slots.Contains(centerSlot) && slots.Count > 0) centerSlot = slots[0];

        Dictionary<int, PlayerSlot> playerSlots = new Dictionary<int, PlayerSlot>();
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (slot.SlotIndex >= 0) playerSlots[slot.SlotIndex] = slot;
        }

        int aroundIndex = 0;
        foreach (int slot in slots)
        {
            Vector3 spot;
            if (slot == centerSlot) spot = centerSpot.position;
            else if (aroundIndex < aroundSpots.Count) spot = aroundSpots[aroundIndex++].position;
            else continue; // 立つ場所が足りない

            Actor actor = CreateActor(slot, spot, playerSlots);
            actors.Add(actor);
            if (slot == centerSlot) centerActor = actor;
            if (slot == attackerSlot) attackerActor = actor;
        }

        // 殴る人が中心の人と同じ(ありえないが念のため)なら、殴らない
        if (attackerActor == centerActor) attackerActor = null;

        if (attackerActor != null)
        {
            // 殴られた人は、カメラから見て横へ吹き飛ばす(手前や奥へ飛ぶと、中心の人と重なって見えにくいため)。
            // 殴る人がカメラから見て左にいれば右へ、右にいれば左へ。ほぼ真後ろなら枠番号で決める(全員の画面で同じになるように)
            Vector3 cameraRight = Flat(cameraApplier.Settings.Rotation * Vector3.right).normalized;
            float side = Vector3.Dot(centerActor.spot - attackerActor.spot, cameraRight);
            if (Mathf.Abs(side) < 0.3f) side = attackerActor.slot % 2 == 0 ? 1f : -1f;
            knockDirection = cameraRight * Mathf.Sign(side);
            approachEnd = centerActor.spot - knockDirection * punchDistance;
            knockLanding = centerActor.spot + knockDirection * knockDistance;
        }
    }

    private Actor CreateActor(int slot, Vector3 spot, Dictionary<int, PlayerSlot> playerSlots)
    {
        GameObject model = ResultPlayerLineup.CreateDisplayModel(actorPrefab, transform);
        model.name = $"IntroActor_{slot + 1}P";
        model.transform.localScale *= actorScale;

        // 本物のキャラクターは当たり判定(CharacterController)の底が床に乗るので、基準点は床より少し上にある。
        // 人形も同じ高さに立たせる(床に置くと足が埋まる)
        float groundOffset = 0f;
        CharacterController body = model.GetComponent<CharacterController>();
        if (body != null)
        {
            groundOffset = (body.height * 0.5f - body.center.y + body.skinWidth) * model.transform.lossyScale.y;
        }
        model.transform.SetPositionAndRotation(spot + Vector3.up * groundOffset, LookAtCamera(spot));

        Animator animator = model.GetComponentInChildren<Animator>();
        animator.applyRootMotion = false; // 位置はこのスクリプトが決める

        Color color = playerSlots.TryGetValue(slot, out PlayerSlot playerSlot)
            ? playerSlot.SlotColor
            : (slot < fallbackColors.Length ? fallbackColors[slot] : Color.white);
        ApplyColor(model, color);

        if (appearEffect != null)
        {
            ParticleSystem effect = Instantiate(appearEffect, spot, Quaternion.identity, transform);
            effect.gameObject.SetActive(true);
            effect.Play(true);
            Destroy(effect.gameObject, 3f);
        }

        return new Actor { slot = slot, transform = model.transform, animator = animator, spot = spot, groundOffset = groundOffset };
    }

    // 今の時刻の、人形の位置と向き
    private void UpdateActors()
    {
        foreach (Actor actor in actors)
        {
            if (actor == attackerActor) UpdateAttacker(actor);
            else if (actor == centerActor) UpdateCenter(actor);
            else UpdateBystander(actor);
        }
    }

    // 殴る人 : 走って中心の人の前へ → 殴る → 中心へ入ってカメラの方を向く
    private void UpdateAttacker(Actor actor)
    {
        float stealStart = HitTime + stealDelay;
        if (elapsed < attackStart)
        {
            Place(actor, actor.spot, LookAtCamera(actor.spot), false);
        }
        else if (elapsed < attackStart + approachSeconds)
        {
            float t = Ease((elapsed - attackStart) / approachSeconds);
            Place(actor, Vector3.Lerp(actor.spot, approachEnd, t), Look(approachEnd - actor.spot), true);
        }
        else if (elapsed < stealStart)
        {
            Place(actor, approachEnd, Look(knockDirection), false);
        }
        else if (elapsed < stealStart + stealSeconds)
        {
            float t = Ease((elapsed - stealStart) / stealSeconds);
            Quaternion rotation = Quaternion.Slerp(Look(knockDirection), LookAtCamera(centerActor.spot), t);
            Place(actor, Vector3.Lerp(approachEnd, centerActor.spot, t), rotation, true);
        }
        else
        {
            Place(actor, centerActor.spot, LookAtCamera(centerActor.spot), false);
        }
    }

    // 中心の人 : カメラマンの方を向く → 殴られて吹き飛ぶ → がっくし
    private void UpdateCenter(Actor actor)
    {
        if (attackerActor == null || elapsed < HitTime)
        {
            Place(actor, actor.spot, LookAtCamera(actor.spot), false);
            return;
        }

        // 殴った人の方を向いたまま、後ろへ吹き飛ぶ
        Quaternion faceBack = Look(-knockDirection);
        if (elapsed < HitTime + knockSeconds)
        {
            float t = (elapsed - HitTime) / knockSeconds;
            Vector3 position = Vector3.Lerp(actor.spot, knockLanding, 1f - (1f - t) * (1f - t)); // 最初が速い
            position.y += Mathf.Sin(t * Mathf.PI) * knockHeight;
            Place(actor, position, faceBack, false);
            return;
        }

        Place(actor, knockLanding, faceBack, false);
    }

    // まわりの人 : カメラマンの方を向く → 殴られたのを見て驚いて跳ね、中心の方を見る
    private void UpdateBystander(Actor actor)
    {
        if (attackerActor == null || elapsed < HitTime)
        {
            Place(actor, actor.spot, LookAtCamera(actor.spot), false);
            return;
        }

        float t = (elapsed - HitTime) / SurpriseHopSeconds;
        Vector3 position = actor.spot;
        if (t < 1f) position.y += Mathf.Sin(t * Mathf.PI) * surpriseHopHeight;

        Quaternion rotation = Quaternion.Slerp(LookAtCamera(actor.spot), Look(centerActor.spot - actor.spot), Ease(t * 0.7f));
        Place(actor, position, rotation, false);
    }

    // position は足元(床の高さ)。基準点の高さの分だけ持ち上げて置く
    private static void Place(Actor actor, Vector3 position, Quaternion rotation, bool running)
    {
        actor.transform.SetPositionAndRotation(position + Vector3.up * actor.groundOffset, rotation);
        actor.animator.SetBool(IsRunningParameter, running);
        actor.animator.SetFloat(SpeedParameter, running ? 1f : 0f);
    }

    private static void PlayState(Actor actor, string stateName)
    {
        int hash = Animator.StringToHash(stateName);
        if (actor.animator.HasState(0, hash)) actor.animator.CrossFadeInFixedTime(hash, 0.1f, 0);
    }

    private Quaternion LookAtCamera(Vector3 from) => Look(cameraPosition - from);

    private static Quaternion Look(Vector3 direction)
    {
        direction = Flat(direction);
        return direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private Actor FindActor(int slot)
    {
        foreach (Actor actor in actors)
        {
            if (actor.slot == slot) return actor;
        }
        return null;
    }

    // PlayerCharacterVisual.ApplyColor と同じやり方で色を付ける(マテリアルを複製しない)
    private static void ApplyColor(GameObject model, Color color)
    {
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer target in model.GetComponentsInChildren<Renderer>())
        {
            target.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            target.SetPropertyBlock(block);
        }
    }

    private void DestroyActors()
    {
        foreach (Actor actor in actors)
        {
            if (actor.transform != null) Destroy(actor.transform.gameObject);
        }
        actors.Clear();
        centerActor = null;
        attackerActor = null;
    }

    // ---------------------------------------------------------------- フラッシュ

    // カメラマンの光と、画面全体の白い光を同時に出す(写真は撮らない)
    private void Flash()
    {
        if (cameraman != null) cameraman.PlayFlash();
        if (photoView != null) photoView.PlayFlash();
        PlaySound(shutterSoundId);
    }

    // ---------------------------------------------------------------- 終わり

    private void Finish()
    {
        if (isFinishing) return;
        isFinishing = true;
        FadeAndFinishAsync().Forget();
    }

    private async UniTaskVoid FadeAndFinishAsync()
    {
        fadeCts = new CancellationTokenSource();
        CancellationToken ct = CancellationTokenSource.CreateLinkedTokenSource(fadeCts.Token, destroyCancellationToken).Token;

        SceneLoader loader = SceneLoader.Instance;
        if (loader != null) await loader.FadeOutAsync(fadeOutSeconds, ct);

        // 暗い間に、人形とカメラマンを片付けて、本物のキャラクターを出す
        isPlaying = false;
        introFinished = true;
        Cleanup();

        await UniTask.Delay(System.TimeSpan.FromSeconds(blackSeconds), cancellationToken: ct);
        if (loader != null) await loader.FadeInAsync(fadeInSeconds, ct);
    }

    private void Cleanup()
    {
        DestroyActors();
        if (cameraman != null && cameramanUsed) cameraman.Hide();
        cameramanUsed = false;

        LocalPlayerMarker.FollowTargetOverride = null;
        LocalPlayerMarker.HiddenByPresentation = false;
        SetPlayersHidden(false);
    }

    // ---------------------------------------------------------------- 本物のキャラクター

    // 本物のキャラクターを隠す・出す。隠している間は動かしたり殴ったりできないようにする
    // (見えないまま動くと、出てきたときに位置がずれる・音やエフェクトだけ出てしまうため)
    private void SetPlayersHidden(bool hidden)
    {
        if (playersHidden == hidden) return;
        playersHidden = hidden;

        foreach (PlayerCharacterVisual visual in FindObjectsByType<PlayerCharacterVisual>(FindObjectsSortMode.None))
        {
            visual.SetHiddenTemporarily(hidden);
        }
        foreach (PlayerPunch punch in FindObjectsByType<PlayerPunch>(FindObjectsSortMode.None))
        {
            punch.enabled = !hidden;
        }
        foreach (PlayerMovement movement in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            movement.SetMovementLocked(hidden);
        }
    }

    // 他の係(フェーズが変わったときに動けるようにする係・シーンが切り替わったときに見た目を戻す係など)に
    // 戻されないよう、隠している間は毎フレーム隠して止めておく
    private void LockPlayers()
    {
        foreach (PlayerCharacterVisual visual in FindObjectsByType<PlayerCharacterVisual>(FindObjectsSortMode.None))
        {
            visual.SetHiddenTemporarily(true);
        }
        foreach (PlayerMovement movement in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            movement.SetMovementLocked(true);
        }
    }

    private static int GetLocalSlotIndex()
    {
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (slot.IsSpawned && slot.IsOwner) return slot.SlotIndex;
        }
        return -1;
    }

    private static void PlaySound(string id)
    {
        if (string.IsNullOrEmpty(id) || SoundManager.Instance == null) return;
        SoundManager.Instance.PlaySe(id);
    }
}
