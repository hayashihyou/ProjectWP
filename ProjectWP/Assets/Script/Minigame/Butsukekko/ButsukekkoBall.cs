using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// みんなでぶつけっこのボール。ButsukekkoBall プレハブの一番上に付ける。
/// 拾う・投げる・当たるの判定は、すべてサーバー(ホスト)で行い、結果を全員に同期する。
/// ほかの端末は、位置(NetworkTransform)と状態(NetworkVariable)を受け取って表示するだけ。
///
/// 状態: Idle(床にあって拾える) / Held(誰かが持っている) / Flying(投げられて飛んでいる)
///
/// 拾う判定は物理の衝突ではなく「プレイヤーの足元からの距離」で行う。
/// (ホストの画面では、ほかのプレイヤーのコライダーが無効になっているため)
/// 当たり判定と当たったときの処理は ButsukekkoHitManager にまとめてある。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ButsukekkoBall : NetworkBehaviour
{
    public enum BallState : byte { Idle, Held, Flying }

    [Header("拾う")]
    [Tooltip("足元からこの距離(横方向)にボールが入ったら拾う")]
    [SerializeField] private float pickupRadius = 0.8f;

    [Tooltip("当たった直後、誰も拾えない時間(秒)。当てられた人がすぐ拾い返せないようにする")]
    [SerializeField] private float pickupCooldown = 0.5f;

    [Tooltip("投げた人が、手から離した後に自分のボールを拾い直せない時間(秒)。投げた直後に自分で拾ってしまうのを防ぐ")]
    [SerializeField] private float throwerPickupCooldown = 0.5f;


    [Header("投げる")]
    [Tooltip("投げるボタンを押してから、手からボールが離れるまでの秒数。投げるアニメーションに合わせる")]
    [SerializeField] private float releaseDelay = 0.35f;

    [Tooltip("手から離すとき、ボールの下端を足元から最低これだけ浮かせる(m)。手が低い位置でも床にめり込んだまま飛ばさないため")]
    [SerializeField] private float releaseFloorMargin = 0.05f;


    [Tooltip("前方向の速さ")]
    [SerializeField] private float throwForwardSpeed = 12f;

    [Tooltip("上方向の速さ")]
    [SerializeField] private float throwUpSpeed = 2f;

    [Tooltip("足元からこの高さまでを体とみなす(拾う判定に使う。当たり判定は ButsukekkoHitManager)")]
    [SerializeField] private float bodyHeight = 1.4f;

    [Header("当たる")]
    [Tooltip("当たった後、ボールが跳ね返る速さ")]
    [SerializeField] private float hitBounceSpeed = 2f;

    [Header("場外")]
    [Tooltip("この高さより下に落ちたら、最初の位置に戻す")]
    [SerializeField] private float fallResetY = -5f;

    [Header("金の玉")]
    [Tooltip("金の玉のとき、見た目を金色にする部分(Visual > Body)")]
    [SerializeField] private Renderer goldRenderer;

    [Tooltip("金の玉の見た目(M_ButsukekkoBall_Gold)")]
    [SerializeField] private Material goldMaterial;

    [Tooltip("金の玉のときだけ出すキラキラ(子の GoldSparkle)")]
    [SerializeField] private GameObject goldSparkle;

    [Header("出てくる演出(プレイ中に出たボールだけ)")]
    [Tooltip("出てきた瞬間の煙(Prefabs/Effects/BallSpawnPuff)")]
    [SerializeField] private GameObject appearEffectPrefab;

    [Tooltip("見た目の部分(Visual)。0 から少し大きくなって元の大きさに戻る")]
    [SerializeField] private Transform visual;

    [Tooltip("大きくなるまでの秒数")]
    [SerializeField] private float appearSeconds = 0.3f;

    [Tooltip("一番大きくなったときの大きさ(倍)")]
    [SerializeField] private float appearOvershoot = 1.3f;

    [Tooltip("煙を消すまでの秒数")]
    [SerializeField] private float appearEffectLifetime = 1.5f;

    [Header("風に乗って飛んでくる(ButsukekkoBallSpawner の blowInByWind)")]
    [Tooltip("落ちる場所に着いたとき、風の向きに残す速さ(m/秒)。少し転がってから止まる")]
    [SerializeField] private float windLandingSpeed = 1.5f;

    [Tooltip("飛んでいる間に回る速さ(1秒あたりの角度)")]
    [SerializeField] private float windSpinSpeed = 720f;

    // 全員に同期する状態(書けるのはサーバーだけ)
    private readonly NetworkVariable<BallState> state = new NetworkVariable<BallState>(BallState.Idle);
    private readonly NetworkVariable<int> holderSlot = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<bool> isGold = new NetworkVariable<bool>(false);

    // 金の玉でないときの見た目(元に戻すために覚えておく)
    private Material normalMaterial;

    // 今シーンにあるボール(どの端末でも「この人が持っているか」を調べられるようにする)
    private static readonly List<ButsukekkoBall> allBalls = new List<ButsukekkoBall>();

    private readonly List<PlayerSlot> players = new List<PlayerSlot>();
    private float playersRefreshedTime = -999f;

    private Rigidbody rb;
    private Collider ballCollider;
    private NetworkTransform networkTransform;
    private Vector3 startPosition;
    private Quaternion startRotation;

    // 持っている人の手(表示用。毎フレーム探さないように覚えておく)
    private int cachedHandSlot = -1;
    private Transform cachedHand;

    // ここから下はサーバーだけが使う
    private ButsukekkoMinigame minigame;
    private ButsukekkoHitManager hitManager;
    private int throwerSlot = -1;
    private bool isReleasing;
    private float releaseTimer;
    private float cooldownTimer;
    private int noPickupSlot = -1;     // 投げた直後で、拾い直せない人の枠番号
    private float noPickupTimer;       // その人が拾い直せない残り時間


    // 風に乗って飛んでくる途中(サーバーだけが使う)。物理は止めて、決めた道すじを動かす
    private bool isBlownIn;
    private float blowInTimer;
    private float blowInSeconds;
    private Vector3 blowInFrom;
    private Vector3 blowInTo;
    private float blowInArcHeight;

    public BallState State => state.Value;

    /// <summary>持っている人の枠番号。誰も持っていなければ -1</summary>
    public int HolderSlot => holderSlot.Value;

    /// <summary>金の玉か(当てると点数が多い)</summary>
    public bool IsGold => isGold.Value;

    /// <summary>今シーンにあるボール全部(どの端末でも使える)</summary>
    public static IReadOnlyList<ButsukekkoBall> All => allBalls;

    /// <summary>この枠の人が、どれかのボールを持っているか(どの端末でも使える)</summary>
    public static bool IsHeldBy(int slot)
    {
        foreach (ButsukekkoBall ball in allBalls)
        {
            if (ball != null && ball.State == BallState.Held && ball.HolderSlot == slot) { return true; }
        }
        return false;
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ballCollider = GetComponent<Collider>();
        networkTransform = GetComponent<NetworkTransform>();
        startPosition = transform.position;
        startRotation = transform.rotation;
        if (goldRenderer != null) { normalMaterial = goldRenderer.sharedMaterial; }
    }

    public override void OnNetworkSpawn()
    {
        allBalls.Add(this);

        // 金の玉かどうかが変わったら、見た目を変える(全員の端末で)
        isGold.OnValueChanged += HandleGoldChanged;
        ApplyGoldLook(isGold.Value);

        // プレイ中に出てきたボールは、煙と一緒にポンと出す(最初から置いてあるボールは出さない)
        if (MinigameInfo.Phase == MinigamePhase.Playing) { PlayAppear(); }

        if (!IsServer)
        {
            // サーバー以外は物理で動かさない(位置は NetworkTransform で届く)
            rb.isKinematic = true;
            return;
        }

        minigame = FindFirstObjectByType<ButsukekkoMinigame>();
        hitManager = FindFirstObjectByType<ButsukekkoHitManager>();
    }

    public override void OnNetworkDespawn()
    {
        allBalls.Remove(this);
        isGold.OnValueChanged -= HandleGoldChanged;
    }

    private void HandleGoldChanged(bool previous, bool current)
    {
        ApplyGoldLook(current);
    }

    private void ApplyGoldLook(bool gold)
    {
        if (goldRenderer != null)
        {
            goldRenderer.sharedMaterial = gold && goldMaterial != null ? goldMaterial : normalMaterial;
        }
        if (goldSparkle != null) { goldSparkle.SetActive(gold); }
    }

    // 煙を出して、見た目を 0 → 少し大きく → 元の大きさ にする(全員の端末で)
    private void PlayAppear()
    {
        if (appearEffectPrefab != null)
        {
            GameObject effect = Instantiate(appearEffectPrefab, transform.position, Quaternion.identity);
            Destroy(effect, appearEffectLifetime);
        }
        if (visual != null) { StartCoroutine(AppearRoutine()); }
    }

    private IEnumerator AppearRoutine()
    {
        Vector3 baseScale = visual.localScale;
        float half = appearSeconds * 0.6f; // 前半で大きくなり、後半で元に戻る

        for (float t = 0f; t < appearSeconds; t += Time.deltaTime)
        {
            float scale = t < half
                ? Mathf.Lerp(0f, appearOvershoot, t / half)
                : Mathf.Lerp(appearOvershoot, 1f, (t - half) / (appearSeconds - half));
            visual.localScale = baseScale * scale;
            yield return null;
        }
        visual.localScale = baseScale;
    }

    private void Update()
    {
        // どの端末でも、プレイヤーの体とボールがぶつからないようにする
        // (ぶつけた判定は距離で行うので、物理でぶつかる必要はない)
        if (RefreshPlayers(false))
        {
            IgnorePlayerColliders();
        }

        // 持っている間は、飛んできたほかのボールが跳ね返らず貫通するようにする
        if (IsSpawned) { ApplyHeldCollision(state.Value == BallState.Held); }
    }

    // 持っている間だけコライダーをトリガーにして、物理でぶつからないようにする。
    // (コライダーを無効にすると、プレイヤーとの IgnoreCollision が消えてしまうので、無効にはしない)
    // 拾う・当たるの判定は距離で行うので、トリガーにしても影響はない
    private void ApplyHeldCollision(bool held)
    {
        if (ballCollider != null && ballCollider.isTrigger != held) { ballCollider.isTrigger = held; }
    }

    // 持っている間は、持っている人の手に付いていく(アニメーションが動いた後に合わせる)
    private void LateUpdate()
    {
        if (!IsSpawned || state.Value != BallState.Held) { return; }

        Transform hand = GetHand(holderSlot.Value);
        if (hand == null) { return; }

        transform.SetPositionAndRotation(hand.position, hand.rotation);
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer) { return; }

        if (isBlownIn)
        {
            ServerUpdateBlowIn();
            if (cooldownTimer > 0f) { cooldownTimer -= Time.fixedDeltaTime; }
            return;
        }

        if (transform.position.y < fallResetY)
        {
            ServerResetBall();
            return;
        }

        if (cooldownTimer > 0f) { cooldownTimer -= Time.fixedDeltaTime; }

        if (noPickupTimer > 0f) { noPickupTimer -= Time.fixedDeltaTime; }

        bool playing = minigame != null && minigame.Phase == MinigamePhase.Playing;

        switch (state.Value)
        {
            case BallState.Idle:
                if (playing && cooldownTimer <= 0f) { ServerTryPickUp(); }
                break;

            case BallState.Held:
                ServerUpdateHeld();
                break;

            case BallState.Flying:
                if (playing) { ServerCheckHit(); }
                break;
        }
    }

    // 床(上向きの面)に落ちたら、また拾えるようにする
    private void OnCollisionEnter(Collision collision)
    {
        if (!IsServer) { return; }

        if (state.Value != BallState.Flying) { return; }

        for (int i = 0; i < collision.contactCount; i++)
        {
            if (collision.GetContact(i).normal.y > 0.5f)
            {
                throwerSlot = -1;
                state.Value = BallState.Idle;
                return;
            }
        }
    }


    // ==================== サーバーだけが呼ぶ ====================

    /// <summary>投げ始める(サーバーのみ)。持っていない・すでに投げている途中なら false</summary>
    public bool ServerTryThrow()
    {
        if (!IsServer) { return false; }
        if (state.Value != BallState.Held || isReleasing) { return false; }

        isReleasing = true;
        releaseTimer = releaseDelay;
        return true;
    }

    /// <summary>金の玉にする / 普通の玉に戻す(サーバーのみ)。見た目は全員の端末で変わる</summary>
    public void ServerSetGold(bool gold)
    {
        if (!IsServer) { return; }
        isGold.Value = gold;
    }

    /// <summary>
    /// 風に乗って from から to まで運ぶ(サーバーのみ)。ButsukekkoBallSpawner が、出した直後に呼ぶ。
    /// 物理の重力ではなく、決めた道すじ(ふわっと浮く山なり)を seconds 秒で動かす。
    /// そのため柵や壁にはぶつからず、画面の外からまっすぐ流れてくる。
    /// 飛んでいる間は誰も拾えない。当たり判定もない(投げられたボールではないため)
    /// </summary>
    /// <param name="from">飛び始める場所(画面の外)</param>
    /// <param name="to">落ちる場所。場外に落ちたときは、ここに戻す</param>
    /// <param name="seconds">着くまでの秒数</param>
    /// <param name="arcHeight">途中でどれだけ浮くか(m)</param>
    public void ServerBlowIn(Vector3 from, Vector3 to, float seconds, float arcHeight)
    {
        if (!IsServer) { return; }

        startPosition = to; // 最初の位置 = 落ちる場所(場外から出したので、そこへは戻さない)
        cooldownTimer = seconds;

        isBlownIn = true;
        blowInTimer = 0f;
        blowInSeconds = Mathf.Max(0.1f, seconds);
        blowInFrom = from;
        blowInTo = to;
        blowInArcHeight = arcHeight;

        rb.isKinematic = true; // 飛んでいる間は物理で動かさない
        rb.position = from;
    }

    // 風に乗って飛んでいる途中の1歩(サーバーの FixedUpdate から呼ぶ)
    private void ServerUpdateBlowIn()
    {
        blowInTimer += Time.fixedDeltaTime;
        float k = Mathf.Clamp01(blowInTimer / blowInSeconds);

        // まっすぐ近づきながら、真ん中あたりで一番高く浮く(4k(1-k) は 0 → 1 → 0 になる)
        Vector3 position = Vector3.Lerp(blowInFrom, blowInTo, k) + Vector3.up * (blowInArcHeight * 4f * k * (1f - k));
        rb.MovePosition(position);

        // 進む向きに転がるように回す
        Vector3 direction = blowInTo - blowInFrom;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Vector3 axis = Vector3.Cross(Vector3.up, direction.normalized);
            rb.MoveRotation(Quaternion.AngleAxis(windSpinSpeed * Time.fixedDeltaTime, axis) * rb.rotation);
        }

        if (k < 1f) { return; }

        // 着いた : 物理に戻して、風の向きに少しだけ転がす
        isBlownIn = false;
        rb.isKinematic = false;
        rb.linearVelocity = direction.sqrMagnitude > 0.0001f ? direction.normalized * windLandingSpeed : Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    /// <summary>最初の位置に戻して、誰でも拾える状態にする(サーバーのみ)</summary>
    public void ServerResetBall()
    {
        if (!IsServer) { return; }

        isReleasing = false;
        isBlownIn = false;
        throwerSlot = -1;
        cooldownTimer = 0f;
        noPickupSlot = -1;
        noPickupTimer = 0f;

        holderSlot.Value = -1;
        state.Value = BallState.Idle;

        rb.isKinematic = false;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (networkTransform != null)
        {
            // 補間せずに一瞬で移動させる(ほかの端末でボールが滑って見えないようにする)
            networkTransform.Teleport(startPosition, startRotation, transform.localScale);
        }
        else
        {
            transform.SetPositionAndRotation(startPosition, startRotation);
        }
        rb.position = startPosition;
        rb.rotation = startRotation;
    }

    private void ServerTryPickUp()
    {
        Vector3 ballPosition = transform.position;

        foreach (PlayerSlot player in players)
        {
            if (player == null) { continue; }
            int slot = player.SlotIndex;
            if (slot < 0 || IsHeldBy(slot)) { continue; }
            if (slot == noPickupSlot && noPickupTimer > 0f) { continue; } // 投げた直後の本人は拾えない


            if (IsInsideBody(player.transform.position, ballPosition, pickupRadius))
            {
                ServerPickUp(slot);
                return;
            }
        }
    }

    private void ServerPickUp(int slot)
    {
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;

        isReleasing = false;
        throwerSlot = -1;
        holderSlot.Value = slot;
        state.Value = BallState.Held;
        ApplyHeldCollision(true);

    }

    private void ServerUpdateHeld()
    {
        PlayerSlot holder = FindPlayer(holderSlot.Value);

        // 持っている人が抜けたら、その場に落とす
        if (holder == null)
        {
            ServerDrop();
            return;
        }

        if (!isReleasing) { return; }

        releaseTimer -= Time.fixedDeltaTime;
        if (releaseTimer <= 0f)
        {
            ServerRelease(holder);
        }
    }

    // 手から離して飛ばす
    private void ServerRelease(PlayerSlot holder)
    {
        isReleasing = false;
        throwerSlot = holderSlot.Value;

        // 投げた本人は、しばらく拾い直せないようにする
        noPickupSlot = throwerSlot;
        noPickupTimer = throwerPickupCooldown;


        // キャラクターの向き(水平方向)に投げる
        Vector3 forward = holder.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) { forward = Vector3.forward; }
        forward.Normalize();

        holderSlot.Value = -1;
        state.Value = BallState.Flying;

        // 手が低いとボールが床にめり込んだまま飛び、すぐ「床に落ちた」扱いになる。
        // それを防ぐため、ボールの下端が足元より上に来るように持ち上げてから飛ばす
        Vector3 releasePosition = transform.position;
        float minY = holder.transform.position.y + GetBallRadius() + releaseFloorMargin;
        if (releasePosition.y < minY) { releasePosition.y = minY; }
        transform.position = releasePosition;
        rb.position = releasePosition;
        ApplyHeldCollision(false);

        rb.isKinematic = false;
        rb.linearVelocity = forward * throwForwardSpeed + Vector3.up * throwUpSpeed;
        rb.angularVelocity = Vector3.zero;
    }

    private void ServerDrop()
    {
        isReleasing = false;
        holderSlot.Value = -1;
        state.Value = BallState.Idle;
        rb.isKinematic = false;
    }

    // 誰かに当たったか、当たり判定の係(ButsukekkoHitManager)に聞く
    private void ServerCheckHit()
    {
        if (hitManager == null) { return; }

        // ボールの大きさも渡して、ボールの端が体に触れたら当たりにする
        if (hitManager.ServerFindHit(transform.position, GetBallRadius(), throwerSlot, out int hitSlot))
        {
            ServerHit(hitSlot);
        }
    }

    private void ServerHit(int hitSlot)
    {
        int thrower = throwerSlot;
        Vector3 hitPoint = transform.position;
        Vector3 ballDirection = rb.linearVelocity; // 跳ね返す前の向き(エフェクトの向きに使う)

        throwerSlot = -1;
        cooldownTimer = pickupCooldown;
        state.Value = BallState.Idle;

        // 当たった人から離れる方向に、軽く跳ね返す
        PlayerSlot hitPlayer = FindPlayer(hitSlot);
        Vector3 away = hitPlayer != null ? hitPoint - hitPlayer.transform.position : -ballDirection;
        away.y = 0f;
        if (away.sqrMagnitude < 0.001f) { away = -ballDirection; away.y = 0f; }
        away.Normalize();
        rb.linearVelocity = away * hitBounceSpeed + Vector3.up * hitBounceSpeed;

        // 無敵・点数・エフェクト・音・点滅は、当たり判定の係がまとめてやる
        hitManager.OnServerHit(thrower, hitSlot, hitPoint, ballDirection, isGold.Value);
    }


    // ==================== 共通 ====================

    // 足元の位置から見て、点が体の中(横方向の距離と高さ)に入っているか
    private bool IsInsideBody(Vector3 feetPosition, Vector3 point, float radius)
    {
        float height = point.y - feetPosition.y;
        if (height < -0.1f || height > bodyHeight) { return false; }

        Vector2 flat = new Vector2(point.x - feetPosition.x, point.z - feetPosition.z);
        return flat.sqrMagnitude <= radius * radius;
    }

    // ボールの半径(コライダーの半径 × 大きさ)。大きさを変えても自動で合う
    private float GetBallRadius()
    {
        SphereCollider sphere = ballCollider as SphereCollider;
        if (sphere == null) { return 0f; }

        Vector3 s = transform.lossyScale;
        return sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
    }


    // シーンにいるプレイヤーを探し直す(1秒に1回まで)。探し直したら true
    private bool RefreshPlayers(bool force)
    {
        if (!force && Time.unscaledTime - playersRefreshedTime < 1f) { return false; }

        playersRefreshedTime = Time.unscaledTime;
        players.Clear();
        players.AddRange(FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None));
        return true;
    }

    private PlayerSlot FindPlayer(int slot)
    {
        if (slot < 0) { return null; }

        foreach (PlayerSlot player in players)
        {
            if (player != null && player.SlotIndex == slot) { return player; }
        }

        // 見つからなければ、一度だけ探し直す
        RefreshPlayers(true);
        foreach (PlayerSlot player in players)
        {
            if (player != null && player.SlotIndex == slot) { return player; }
        }
        return null;
    }

    private Transform GetHand(int slot)
    {
        if (slot == cachedHandSlot && cachedHand != null) { return cachedHand; }

        PlayerSlot holder = FindPlayer(slot);
        if (holder == null) { return null; }

        PlayerBallAnimation ballAnimation = holder.GetComponentInChildren<PlayerBallAnimation>();
        cachedHandSlot = slot;
        cachedHand = ballAnimation != null ? ballAnimation.Hand : holder.transform;
        return cachedHand;
    }

    private void IgnorePlayerColliders()
    {
        if (ballCollider == null) { return; }

        foreach (PlayerSlot player in players)
        {
            if (player == null) { continue; }
            foreach (Collider body in player.GetComponentsInChildren<Collider>(true))
            {
                if (body != ballCollider) { Physics.IgnoreCollision(ballCollider, body, true); }
            }
        }
    }
}