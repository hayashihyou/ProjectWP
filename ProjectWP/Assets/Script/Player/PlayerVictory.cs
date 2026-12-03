using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// プレイヤーキャラクターの「1位の喜び」アニメーション(Victory)を再生・停止する。
/// ミニゲーム終了時は MinigameBase が全員の端末でこれを呼ぶ(Animator は各端末ローカルなので RPC で全員に再生させる)。
/// プレハブに付いていなくても、Play/Stop の static メソッドが自動で付けて使う。
///
/// カメラの方を向く:
///   キャラクターの向きは NetworkTransform の「所有者主導」で同期しているので、
///   向きを変えられるのは所有者(操作している本人)の端末だけ。所有者の端末でカメラの方へ回し、
///   その向きが NetworkTransform で他の人の画面にも届く。
///   喜んでいる間は、所有者の端末で PlayerMovement を止める(スティックで動いたり向きが変わったりしないように)。
/// </summary>
public class PlayerVictory : MonoBehaviour
{
    /// <summary>Animator Controller の Trigger とステートの名前</summary>
    public const string VictoryName = "Victory";

    /// <summary>喜び終わった後に戻るステートの名前</summary>
    public const string IdleStateName = "Idle";

    /// <summary>Victory のクリップが見つからなかったときの長さ(秒)</summary>
    public const float FallbackClipSeconds = 1.8f;

    private static readonly int VictoryHash = Animator.StringToHash(VictoryName);

    [SerializeField] private Animator animator;

    [Tooltip("喜び終わって Idle に戻すときのブレンド秒数")]
    [SerializeField, Min(0f)] private float returnBlendSeconds = 0.2f;

    [Header("カメラの方を向く")]
    [Tooltip("オン = 喜ぶときにカメラの方へ体を向ける")]
    [SerializeField] private bool faceCamera = true;

    [Tooltip("カメラの方へ向き直るのにかける秒数")]
    [SerializeField, Min(0f)] private float turnSeconds = 0.25f;

    /// <summary>今喜んでいるか</summary>
    public bool IsPlaying { get; private set; }

    private Coroutine turning;
    private PlayerMovement stoppedMovement; // 喜んでいる間止めた PlayerMovement(終わったら元に戻す)

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void OnDisable()
    {
        // 途中で消えたり無効になったりしても、移動を止めたままにしない
        RestoreMovement();
    }

    /// <summary>喜びアニメーションを始める(ループする。止めるときは StopVictory)</summary>
    public void PlayVictory()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (!animator.HasState(0, VictoryHash))
        {
            Debug.LogWarning($"[PlayerVictory] Animator に {VictoryName} ステートがありません", this);
            return;
        }

        bool hasAuthority = HasTransformAuthority();
        if (hasAuthority)
        {
            StopMovement();
            if (faceCamera) TurnToCamera();
        }

        // 走る・持つの状態は落としておく(戻ったときに走り出さないように)
        animator.SetBool("IsRunning", false);
        animator.SetFloat("Speed", 0f);

        // Trigger だと、同じフレームに他の遷移と重なったときに取りこぼすことがあるので、直接ステートへ移る
        animator.CrossFadeInFixedTime(VictoryHash, 0.15f, 0, 0f);
        IsPlaying = true;
    }

    /// <summary>喜びアニメーションを止めて Idle に戻す</summary>
    public void StopVictory()
    {
        if (!IsPlaying) return;
        IsPlaying = false;

        if (turning != null) { StopCoroutine(turning); turning = null; }
        RestoreMovement();

        if (animator == null) return;
        int idle = Animator.StringToHash(IdleStateName);
        if (animator.HasState(0, idle))
        {
            animator.CrossFadeInFixedTime(idle, returnBlendSeconds, 0);
        }
    }

    // ---------- カメラの方を向く ----------

    private void TurnToCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        // 水平方向だけ向ける(体は傾けない)
        Vector3 toCamera = cam.transform.position - transform.position;
        toCamera.y = 0f;
        if (toCamera.sqrMagnitude < 0.0001f) return;

        Quaternion target = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
        if (turning != null) StopCoroutine(turning);
        turning = StartCoroutine(TurnRoutine(target));
    }

    private IEnumerator TurnRoutine(Quaternion target)
    {
        Quaternion start = transform.rotation;
        float elapsed = 0f;
        while (elapsed < turnSeconds)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / turnSeconds));
            transform.rotation = Quaternion.Slerp(start, target, t);
            yield return null;
        }
        transform.rotation = target;
        turning = null;
    }

    // この端末でキャラクターの向き・位置を変えてよいか(NetworkTransform の所有者か)。
    // オンラインでない(テスト用に置いただけ)なら、この端末で動かしてよい
    private bool HasTransformAuthority()
    {
        NetworkTransform networkTransform = GetComponent<NetworkTransform>();
        if (networkTransform != null && networkTransform.IsSpawned)
        {
            return networkTransform.CanCommitToTransform;
        }
        NetworkObject networkObject = GetComponent<NetworkObject>();
        if (networkObject != null && networkObject.IsSpawned)
        {
            return networkObject.IsOwner;
        }
        return true;
    }

    // ---------- 喜んでいる間は動かないようにする ----------

    private void StopMovement()
    {
        PlayerMovement movement = GetComponent<PlayerMovement>();
        if (movement != null && movement.enabled)
        {
            movement.enabled = false;
            stoppedMovement = movement;
        }
    }

    private void RestoreMovement()
    {
        if (stoppedMovement != null)
        {
            stoppedMovement.enabled = true;
            stoppedMovement = null;
        }
    }

    // ---------- 枠番号から呼ぶ(MinigameBase が使う) ----------

    /// <summary>その枠(0 = 1P)のキャラクターに喜びアニメーションを再生させる。キャラクターがいなければ何もしない</summary>
    public static void Play(int slotIndex)
    {
        PlayerVictory victory = FindBySlot(slotIndex);
        if (victory != null) victory.PlayVictory();
    }

    /// <summary>その枠のキャラクターの喜びアニメーションを止めて Idle に戻す</summary>
    public static void Stop(int slotIndex)
    {
        PlayerVictory victory = FindBySlot(slotIndex);
        if (victory != null) victory.StopVictory();
    }

    /// <summary>
    /// Victory のクリップ1回分の長さ(秒)。シーンにいるキャラクターの Animator Controller から探す。
    /// 見つからなければ FallbackClipSeconds
    /// </summary>
    public static float GetClipSeconds()
    {
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            Animator a = slot.GetComponentInChildren<Animator>();
            if (a == null || a.runtimeAnimatorController == null) continue;
            foreach (AnimationClip clip in a.runtimeAnimatorController.animationClips)
            {
                if (clip != null && clip.name == VictoryName) return clip.length;
            }
        }
        return FallbackClipSeconds;
    }

    private static PlayerVictory FindBySlot(int slotIndex)
    {
        foreach (PlayerSlot slot in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (slot.SlotIndex != slotIndex) continue;
            PlayerVictory victory = slot.GetComponent<PlayerVictory>();
            if (victory == null) victory = slot.gameObject.AddComponent<PlayerVictory>();
            return victory;
        }
        return null;
    }
}
