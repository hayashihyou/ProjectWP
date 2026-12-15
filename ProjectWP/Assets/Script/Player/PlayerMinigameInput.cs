using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// ミニゲーム用プレイヤー入力
/// </summary>

// プレイヤーオブジェクトに,playerMovementと一緒にアタッチする。
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerMinigameInput : MonoBehaviour
{
    // 入力アクション名(PlayerControls.inputActions の Player マップに同じ名前で追加する)
    private const string ConfirmActionName = "Confirm";

    // ミニゲーム側(TometeJustMinigame.cs)の StopActionName と同じにする(1文字でも違うと届かない)
    private const string StopwatchAction = "Stop";

    private PlayerInput playerInput; // 入力管理
    private PlayerMovement playerMovement; // 移動ロックの切り替えを行う

    private MinigameType currentType = MinigameType.None; // 現在のミニゲームタイプ

    // アクションが見つからない警告を毎フレーム出さないためのフラグ
    private bool warnedMissingAction;

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        playerMovement = GetComponent<PlayerMovement>();
    }

    private void Update()
    {
        // ミニゲームが切り替わったら移動ロックなどのルールを切り替える
        MinigameType type = GetCurrentMinigameType();
        if (type != currentType)
        {
            currentType = type;
            ApplyControlRules(type);
        }

        //自身のキャラクター以外(PlayerOwnerControl が PlayerInput を無効にしている)
        if(!playerInput.enabled) return;

        // 準備確認の間は、決定ボタンで「準備OK」を送る(どのミニゲームでも同じ。ミニゲームの種類が None でも動く)
        if (MinigameInfo.IsReadyCheck)
        {
            // ReadyUI が出る前(全員の画面にそろって出るまでの一瞬)は受け付けない
            if (MinigameInfo.CanSendReady && !MinigameInfo.IsLocalPlayerReady && WasPressedThisFrame(ConfirmActionName))
            {
                MinigameInfo.SendReady();
            }
            return;
        }

        if (type == MinigameType.None) return;

        if (!MinigameInfo.CanControl) return;

        HandleMinigameInput(type);
    }

    private void HandleMinigameInput(MinigameType type)
    {
        switch(type)
        {
            case MinigameType.TometeJust:
                // 決定ボタン、またはスマホの「ストップ」ボタン
                if(IsActionPressed())
                {
                    MinigameInfo.SendAction(StopwatchAction);
                }
                break;
            case MinigameType.Butsukekko:
                // 決定ボタン、またはスマホの「なげる」ボタンで投げる。持っているか・投げて良いかはサーバーが判定する
                if(IsActionPressed())
                {
                    MinigameInfo.SendAction(ButsukekkoMinigame.ThrowActionName);
                }
                break;
        }
    }

    // 決定ボタン(キーボード/ゲームパッド)か、スマホの画面のアクションボタンが押されたか。
    // 両方の入力を必ず読む(読まなかったタッチの押下が残らないように)
    private bool IsActionPressed()
    {
        bool pressed = WasPressedThisFrame(ConfirmActionName);
        bool touched = TouchInput.ConsumeAction();
        return pressed || touched;
    }

    // ミニゲームごとの操作ルール(移動できるか等)
    private void ApplyControlRules(MinigameType type)
    {
        switch(type)
        {
            case MinigameType.TometeJust:
                // 移動禁止。決定ボタンのみ操作可能にする
                playerMovement.SetMovementLocked(true);
                break;

            default:
                // ミニゲーム外、またはルール未設定のミニゲームは移動可能にする
                playerMovement.SetMovementLocked(false);
                break;
        }
    }

    // 指定したアクションがこのフレームで押されたか
    private bool WasPressedThisFrame(string actionName)
    {
       InputAction action = playerInput.actions != null ? playerInput.actions.FindAction(actionName) : null;
        if(action == null)
        {
            if(!warnedMissingAction)
            {
                Debug.LogWarning($"入力アクションが見つかりません。PlayerControls.inputactionsに追加してください");
                warnedMissingAction = true;
            }
            return false;
        }
        return action.WasPressedThisFrame();
    }

    // 現在のミニゲームタイプを取得する
    private MinigameType GetCurrentMinigameType()
    {
       return MinigameInfo.CurrentType;
    }
}