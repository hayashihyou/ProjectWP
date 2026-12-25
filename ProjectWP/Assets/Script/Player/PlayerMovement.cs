using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// プレイヤーを動かすためのスクリプト
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerMovement : MonoBehaviour
{
    [Header("移動速度")]
    [SerializeField] private float moveSpeed = 5f;

    [Header("回転速度")]
    [SerializeField] private float rotationSpeed = 10f;

    [Header("重力")]
    [SerializeField] private float gravity = -9.81f;

    private CharacterController characterController; // 移動、当たり判定を担当するコンポーネント
    private PlayerInput playerInput; // 入力を管理するコンポーネント
    private InputAction moveAction; // 移動入力を取得するためのアクション
    private Animator animator; // アニメーションを再生するためのコンポーネント
    private Transform mainCameraTransform; // メインカメラのTransform

    private Vector2 moveInput; // 入力された移動方向
    private float verticalVelocity; // 重力によって落ちていく速さ
    private bool isMovementLocked; // 移動をロックするかどうか
    private float stunEndTime; // 怯み(殴られた)が終わる時刻。それまでは入力を受け付けない

    // CPU が動かすキャラクターか。true の間は入力を読まず、SetCpuMove で渡された向きに動く
    private bool isCpuControlled;
    private Vector3 cpuMoveDirection; // CPU が動きたい向き(ワールドの向き。ゼロなら止まる)

    private static readonly int RunningHash = Animator.StringToHash("IsRunning"); // アニメーションのSpeedパラメータのハッシュ値


    private void Awake()
    {
        // コンポーネントの取得
        characterController = GetComponent<CharacterController>();
        playerInput = GetComponent<PlayerInput>();
        animator = GetComponentInChildren<Animator>();

        if(Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }
    }

    // 移動入力アクションはAwakeではなくOnEnableで取得する。
    // オンラインでは、PlayerInputが有効化された後(=自分専用の入力設定が
    // 作られた後)に、このコンポーネントが有効化されるため。
    // Awakeで取ると、有効化前の共有アクションを掴んでしまい入力が読めない。
    private void OnEnable()
    {
        if (!isCpuControlled) moveAction = playerInput.actions["Move"];

        // オンラインではキャラクターが別のシーンで作られ、その後シーンをまたいで使われるため、
        // Awakeで掴んだカメラは既に無くなっている。有効になるたびに取り直す。
        if(Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }
    }

    private void Update()
    {
       ReadInput();

       Vector3 moveDirection = GetMoveDirection();

       RotateCharacter(moveDirection);
       ApplyGravity();
       Move(moveDirection);
       UpdateAnimator(moveDirection);
    }

    // 現在の入力を取得する
    private void ReadInput()
    {
        if(isMovementLocked || IsStunned || IsBlockedByMinigamePhase)
        {
            moveInput = Vector2.zero;
            return;
        }

        if (isCpuControlled) return; // CPU の向きは GetMoveDirection で使う

        moveInput = moveAction.ReadValue<Vector2>();

        // スマホの画面スティック(MobileTouchControls)。キーボード/ゲームパッドより大きく傾いている方を使う
        Vector2 touchMove = TouchInput.Move;
        if (touchMove.sqrMagnitude > moveInput.sqrMagnitude)
        {
            moveInput = touchMove;
        }
    }

    /// <summary>CPU が動かすキャラクターにする(PlayerOwnerControl が、有効にする前に呼ぶ)</summary>
    public void SetCpuControlled(bool isCpu)
    {
        isCpuControlled = isCpu;
        cpuMoveDirection = Vector3.zero;
    }

    /// <summary>
    /// CPU の動く向きを決める(ホストだけ。ワールドの向きで渡す。Vector3.zero で止まる)。次に呼ぶまで同じ向きに動き続ける。
    /// 速さ・重力・当たり判定・怯み・動けないフェーズの決まりは、人間とまったく同じ
    /// </summary>
    public void SetCpuMove(Vector3 worldDirection)
    {
        worldDirection.y = 0f;
        cpuMoveDirection = worldDirection;
    }

    public void SetMovementLocked(bool locked)
    {
        isMovementLocked = locked;
    }

    /// <summary>
    /// ミニゲームの進行の都合で動けないか。
    /// ミニゲーム中は、プレイ中(Playing)以外は動かせない
    /// (シーンが明るくなるのを待つ間・イントロ・ラウンド表示・準備確認・カウントダウン・終わった後の演出で、動き回れないように)。
    /// ミニゲームの外(ロビーなど)では、これまでどおり動ける
    /// </summary>
    public static bool IsBlockedByMinigamePhase => MinigameInfo.IsActive && MinigameInfo.Phase != MinigamePhase.Playing;

    /// <summary>怯んでいる(殴られた直後で操作できない)か</summary>
    public bool IsStunned => Time.time < stunEndTime;

    /// <summary>
    /// 指定した秒数だけ怯ませる(移動の入力を受け付けない)。
    /// ミニゲームの移動ロック(SetMovementLocked)とは別に管理するので、時間が来たら勝手に解ける。
    /// </summary>
    public void Stun(float seconds)
    {
        stunEndTime = Mathf.Max(stunEndTime, Time.time + seconds);
    }

    // 入力に応じてキャラクターを回転させる
    private void RotateCharacter(Vector3 direction)
    {
        if(direction.sqrMagnitude < 0.01f)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);

        // 毎フレーム少しずつ回転させることで滑らかな回転を実現する
        transform.rotation = Quaternion.Slerp(
            transform.rotation, 
            targetRotation, 
            rotationSpeed * Time.deltaTime
        );
    }


    private void ApplyGravity()
    {
        if(characterController.isGrounded && verticalVelocity < 0f)
        {
            // 地面にいるときは少し下方向に力を加えて地面に張り付かせる
            verticalVelocity = -2f; 
        }

        verticalVelocity += gravity * Time.deltaTime;
    }

    // キャラクターを移動する処理
    private void Move(Vector3 direction)
    {
        // 斜め移動の速度を一定にするために必要
        Vector3 verocity = direction.normalized * moveSpeed;

        // 重力の影響を加える
        verocity.y = verticalVelocity;

        // 当たり判定を自動で計算して移動する
        characterController.Move(verocity * Time.deltaTime);
    }


    // 移動量に応じてアニメーションを切り替える処理
    private void UpdateAnimator(Vector3 direction)
    {
        if(animator == null)
        {
            return;
        }

        animator.SetBool(RunningHash, direction.sqrMagnitude > 0f);
    }

    private Vector3 GetMoveDirection()
    {
        if (isCpuControlled)
        {
            return isMovementLocked || IsStunned || IsBlockedByMinigamePhase ? Vector3.zero : cpuMoveDirection;
        }

        // シーンが変わってカメラが消えていたら、今のシーンのカメラを取り直す(「もう一度」で同じシーンを読み直したときなど)
        if (mainCameraTransform == null && Camera.main != null)
        {
            mainCameraTransform = Camera.main.transform;
        }

        // カメラが見つからない場合は、従来通りワールド基準で計算する(保険)
        if (mainCameraTransform == null)
        {
            return new Vector3(moveInput.x, 0f, moveInput.y);
        }

        // カメラの前方向・右方向を取得し、上下方向(Y)を無視して水平面だけにする
        Vector3 cameraForward = mainCameraTransform.forward;
        Vector3 cameraRight = mainCameraTransform.right;
        cameraForward.y = 0f;
        cameraRight.y = 0f;
        cameraForward.Normalize();
        cameraRight.Normalize();

        return cameraForward * moveInput.y + cameraRight * moveInput.x;
    }
}