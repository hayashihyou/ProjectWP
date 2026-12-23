using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

/// <summary>
/// Aボタン(Confirm)でパンチするスクリプトと、殴られたときの怯み・ノックバック。
/// プレイヤーの一番上(Animator と同じオブジェクト)に付ける。
///
/// 【殴る側】
/// ・自分のキャラクター : ボタンを押したらその場でパンチを再生し、他の人へも「パンチした」を送る
/// ・他人のキャラクター : 届いた「パンチした」でパンチを再生する
///   (Animatorのトリガーは自動では同期されないため、Rpcで送る)
/// ・拳が伸びきる瞬間(hitDelay 秒後)に、目の前の相手に当たったかを殴った本人のPCで調べる
///
/// 【殴られた側】
/// ・全員の画面で怯みアニメーションを再生する(正面からなら Hit、後ろからなら HitBack)
/// ・ノックバック(殴られた方向へ少し下がる)と操作不能になる(向きは変えない)。これはそのキャラクターを操作している本人のPCだけで行う
///   (位置は所有者主導の NetworkTransform で他の人へ届くため)
///
/// アニメーションは ChibiCharacter_Controler の UpperBody_Action レイヤー。
/// Punch トリガー1回につきパンチ1回(上半身だけなので歩きながらでも殴れる)。
/// Hit トリガーで怯む(パンチ中でも割り込む)。
///
/// Aボタンをすでに別の操作に使っている場面(準備確認・トメテジャスト・ぶつけっこ)では殴らない。
/// 連打で殴り続けられないように、一度殴ったらクールタイムの間は次のパンチを受け付けない。
/// </summary>
public class PlayerPunch : NetworkBehaviour
{
    // 入力アクション名(PlayerControls.inputactions の Confirm = ゲームパッドのA / キーボードのSpace)
    private const string PunchActionName = "Confirm";

    private static readonly int PunchHash = Animator.StringToHash("Punch");

    // パンチはトリガーではなく、ステートを直接再生する(1回呼ぶと必ず1回だけ再生される)
    private const string UpperBodyLayerName = "UpperBody_Action";
    private static readonly int PunchStateHash = Animator.StringToHash("Punch");
    private const float PunchFadeSeconds = 0.05f;
    private static readonly int HitHash = Animator.StringToHash("Hit");
    private static readonly int HitBackHash = Animator.StringToHash("HitBack");

    // 当たり判定で相手を探すための、今いるプレイヤーの一覧
    private static readonly List<PlayerPunch> allPlayers = new List<PlayerPunch>();

    // ===== ほかのスクリプトへの知らせ(音・エフェクトなど。全員の画面で1回ずつ呼ばれる) =====

    /// <summary>だれかがパンチを振った(振ったプレイヤー)。当たったかどうかに関係なく呼ばれる</summary>
    public static event System.Action<PlayerPunch> Punched;

    /// <summary>だれかがパンチを受けた(受けたプレイヤー, 殴った人から受けた人へ向かう向き)。怯みが始まる瞬間に呼ばれる</summary>
    public static event System.Action<PlayerPunch, Vector3> HitReceived;

    [SerializeField] private Animator animator;

    [Header("クールタイム(秒)")]
    [Tooltip("一度殴ってから、次に殴れるようになるまでの時間")]
    [SerializeField] private float punchCooldown = 0.4f;

    [Header("当たり判定")]
    [Tooltip("ボタンを押してから拳が当たるまでの時間(パンチのアニメーションで腕が伸びきる瞬間)")]
    [SerializeField] private float hitDelay = 0.16f;

    [Tooltip("パンチが届く距離(自分の中心から相手の中心まで)")]
    [SerializeField] private float hitRange = 1.7f;

    [Tooltip("正面から左右何度までを当たりにするか")]
    [SerializeField] private float hitAngle = 60f;

    [Header("殴られたとき")]
    [Tooltip("後ろに下がる距離")]
    [SerializeField] private float knockbackDistance = 1.2f;

    [Tooltip("後ろに下がりきるまでの時間(最初が速く、だんだん止まる)")]
    [SerializeField] private float knockbackDuration = 0.3f;

    [Tooltip("怯んで操作できない時間(移動もパンチもできない)")]
    [SerializeField] private float stunDuration = 0.4f;

    [Tooltip("殴られた人の「真後ろ」から左右何度までを、後ろから殴られたことにするか(後ろからなら HitBack を再生する)")]
    [SerializeField] private float backHitAngle = 70f;

    private PlayerInput playerInput;
    private PlayerMovement playerMovement;
    private CharacterController characterController;

    // 次に殴れるようになる時刻(Time.time)
    private float nextPunchTime;

    // 当たり判定の待ち(殴られたら取り消す)
    private Coroutine hitCheckRoutine;

    // ノックバック中の速さと残り時間
    private Vector3 knockbackVelocity;
    private float knockbackTimeLeft;

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        playerMovement = GetComponent<PlayerMovement>();
        characterController = GetComponent<CharacterController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void OnEnable()
    {
        if (!allPlayers.Contains(this)) allPlayers.Add(this);
    }

    private void OnDisable()
    {
        allPlayers.Remove(this);
        knockbackTimeLeft = 0f;
        hitCheckRoutine = null;
    }

    private void Update()
    {
        UpdateKnockback();

        // 自分のキャラクター以外(PlayerOwnerControl が PlayerInput を無効にしている)は入力を見ない
        if (playerInput == null || !playerInput.enabled) return;

        if (IsConfirmUsedByMinigame()) return;

        // ミニゲーム中は、プレイ中(Playing)以外は殴れない(動けない間に殴られて、ノックバックで動かされないように)
        if (PlayerMovement.IsBlockedByMinigamePhase) return;

        if (!WasPunchPressedThisFrame()) return;

        // 怯んでいる間は殴れない
        if (IsStunned()) return;

        // クールタイム中は殴れない(押した入力も覚えておかず、そのまま捨てる)
        if (Time.time < nextPunchTime) return;
        nextPunchTime = Time.time + punchCooldown;

        // 自分の画面ではすぐに再生する(通信を待つと押した感触が遅れるため)
        PlayPunch();

        // オンライン中なら他の人の画面にも伝える
        if (IsSpawned)
        {
            PunchRpc();
        }

        // 拳が伸びきる瞬間に当たり判定をする
        if (hitCheckRoutine != null) StopCoroutine(hitCheckRoutine);
        hitCheckRoutine = StartCoroutine(HitCheckAfterDelay());
    }

    // Aボタンがすでにほかの操作に使われている場面か
    private bool IsConfirmUsedByMinigame()
    {
        if (MinigameInfo.IsReadyCheck) return true; // 準備OKの送信

        switch (MinigameInfo.CurrentType)
        {
            case MinigameType.TometeJust: // ストップ
            case MinigameType.Butsukekko: // 投げる
                return true;
        }

        return false;
    }

    private bool WasPunchPressedThisFrame()
    {
        InputAction action = playerInput.actions != null ? playerInput.actions.FindAction(PunchActionName) : null;
        bool pressed = action != null && action.WasPressedThisFrame();

        // スマホの画面の「パンチ」ボタン(MobileTouchControls)。押されていなくても必ず読んで、古い押下を残さない
        bool touched = TouchInput.ConsumeAction();
        return pressed || touched;
    }

    private bool IsStunned()
    {
        return playerMovement != null && playerMovement.IsStunned;
    }

    // 操作した本人以外の画面で、パンチを再生する
    [Rpc(SendTo.NotOwner)]
    private void PunchRpc()
    {
        PlayPunch();
    }

    // パンチを1回再生する。
    // 以前はトリガー(SetTrigger)で再生していたが、トリガーはすぐに使われないと残り続け、
    // パンチの終わり際に押したときや、通信で「パンチした」が2つ続けて届いたときに、遅れてもう1回出ていた。
    // ステートを直接頭から再生すれば、呼んだ瞬間に1回だけ出て、後に残らない
    private void PlayPunch()
    {
        Punched?.Invoke(this);

        if (animator == null) return;

        int layer = animator.GetLayerIndex(UpperBodyLayerName);
        if (layer < 0)
        {
            // レイヤーが見つからない(別の Animator を使っている)ときは、今までどおりトリガーで再生する
            animator.SetTrigger(PunchHash);
            return;
        }

        animator.ResetTrigger(PunchHash); // 古いトリガーが残っていたら消す
        animator.CrossFadeInFixedTime(PunchStateHash, PunchFadeSeconds, layer, 0f);
    }

    // ===== 当たり判定(殴った本人のPCで行う) =====

    private IEnumerator HitCheckAfterDelay()
    {
        yield return new WaitForSeconds(hitDelay);
        hitCheckRoutine = null;

        Vector3 origin = transform.position;
        Vector3 forward = transform.forward;
        forward.y = 0f;
        forward.Normalize();

        // 当たった相手の処理中に一覧が変わっても大丈夫なように、コピーしてから調べる
        foreach (PlayerPunch target in allPlayers.ToArray())
        {
            if (target == null || target == this || !target.isActiveAndEnabled) continue;

            // 高さは無視して、地面の上での距離と向きだけで判定する
            Vector3 toTarget = target.transform.position - origin;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;

            if (distance > hitRange) continue;
            if (distance > 0.01f && Vector3.Angle(forward, toTarget) > hitAngle) continue;

            // 殴った人から相手へ向かう向きに飛ばす(重なっているときは殴った人の正面へ)
            Vector3 direction = distance > 0.01f ? toTarget / distance : forward;
            target.ReceiveHit(direction);
        }
    }

    private void ReceiveHit(Vector3 direction)
    {
        // 後ろから殴られたかは、殴った本人のPCで決めて全員に送る(端末ごとに向きが少しずれても、全員同じアニメーションになるように)
        bool fromBehind = IsFromBehind(direction);

        if (IsSpawned)
        {
            HitRpc(direction, fromBehind);
        }
        else
        {
            // オンライン接続していない(Test_Player などで直接置いた)ときは、その場で反映する
            ApplyHit(direction, fromBehind);
        }
    }

    // 飛ばされる向き(殴った人 → 殴られた人)が、殴られた人の正面と同じ向きなら、後ろから殴られている
    private bool IsFromBehind(Vector3 direction)
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        direction.y = 0f;
        if (forward.sqrMagnitude < 0.0001f || direction.sqrMagnitude < 0.0001f) return false;
        return Vector3.Angle(forward, direction) <= backHitAngle;
    }

    // ===== 殴られた側 =====

    // 全員の画面で怯みを再生し、操作している本人のPCだけノックバックさせる
    [Rpc(SendTo.Everyone)]
    private void HitRpc(Vector3 direction, bool fromBehind)
    {
        ApplyHit(direction, fromBehind);
    }

    private void ApplyHit(Vector3 direction, bool fromBehind)
    {
        if (animator != null)
        {
            animator.ResetTrigger(PunchHash); // 殴ろうとしていた入力は取り消す

            // 正面からなら Hit(頭が後ろにのけぞって怯む)、後ろからなら HitBack(前につんのめって腕が前に投げ出される)
            animator.ResetTrigger(fromBehind ? HitHash : HitBackHash);
            animator.SetTrigger(fromBehind ? HitBackHash : HitHash);
        }

        // 殴られたら、自分のパンチの当たり判定は取り消す(怯みながら当たらないように)
        if (hitCheckRoutine != null)
        {
            StopCoroutine(hitCheckRoutine);
            hitCheckRoutine = null;
        }

        // 動かすのは、このキャラクターを操作している本人のPCだけ(CharacterController が有効なのは本人だけ)
        if (characterController == null || !characterController.enabled) return;

        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) direction = -transform.forward;
        direction.Normalize();

        // 向きは変えない(殴られても今の向きのまま、殴られた方向へ下がるだけ)

        // 速さを時間とともに 0 まで落とすので、最初の速さは「距離 × 2 ÷ 時間」にすると、ちょうど knockbackDistance 下がる
        float duration = Mathf.Max(0.01f, knockbackDuration);
        knockbackVelocity = direction * (2f * knockbackDistance / duration);
        knockbackTimeLeft = duration;

        if (playerMovement != null) playerMovement.Stun(stunDuration);
    }

    private void UpdateKnockback()
    {
        if (knockbackTimeLeft <= 0f) return;

        if (characterController == null || !characterController.enabled)
        {
            knockbackTimeLeft = 0f;
            return;
        }

        // 残り時間に合わせて速さを落とす(最初にドンと下がって、スッと止まる)
        float rate = knockbackTimeLeft / Mathf.Max(0.01f, knockbackDuration);
        characterController.Move(knockbackVelocity * rate * Time.deltaTime);

        knockbackTimeLeft -= Time.deltaTime;
    }
}
