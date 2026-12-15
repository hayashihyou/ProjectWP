using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// スマホのタッチ操作を、プレイヤーの入力スクリプトへ渡すための窓口。
///
/// 画面のスティック・ボタン(MobileTouchControls)がここに値を書き込み、
/// PlayerMovement / PlayerMinigameInput / PlayerPunch がここを読む。
///
/// PlayerInput(キーボード/ゲームパッド)とは別に持っているので、
/// オンラインで PlayerInput がどのデバイスと紐づいていても、タッチ操作は必ず届く。
/// 設定画面などで操作を止めている間(GameInputLock)は、何も入力していない扱いになる。
/// </summary>
public static class TouchInput
{
#if UNITY_EDITOR
    // エディタでタッチUIを試すための設定(メニュー: Tools/スマホ操作/エディタでタッチUIを表示)
    public const string EditorForceKey = "TouchInput.ForceShowInEditor";
#endif

    // ボタンを押してから、この秒数の間に読まれなければ捨てる(押しっぱなしの扱いで後から暴発しないように)
    private const float ActionBufferSeconds = 0.2f;

    private static Vector2 move;
    private static float actionPressedTime = -1f;

    // 端末の種類(起動中に変わらないので、最初に1回だけ調べて覚えておく)
    private static DeviceClass? deviceClass;

    /// <summary>端末の種類(PC / Tablet / Phone)。DeviceClassDetecter の結果</summary>
    public static DeviceClass DeviceClass
    {
        get
        {
            if (!deviceClass.HasValue) deviceClass = DeviceClassDetecter.Detect();
            return deviceClass.Value;
        }
    }

    /// <summary>
    /// タッチ操作を使う端末か(DeviceClassDetecter でスマホかタブレットと判定された端末)。
    /// エディタでは Device Simulator で動かしたときや、メニューで表示をオンにしたときも true。
    /// </summary>
    public static bool IsTouchDevice
    {
        get
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetBool(EditorForceKey, false)) return true;
#endif
            return DeviceClass != DeviceClass.PC;
        }
    }

    /// <summary>エディタでマウスをタッチの代わりに使うか(メニューで表示をオンにしたときだけ)</summary>
    public static bool SimulateWithMouse
    {
        get
        {
#if UNITY_EDITOR
            return UnityEditor.EditorPrefs.GetBool(EditorForceKey, false);
#else
            return false;
#endif
        }
    }

    /// <summary>画面のスティックの傾き(-1〜1)。何も触っていなければ 0</summary>
    public static Vector2 Move => GameInputLock.IsLocked ? Vector2.zero : move;

    /// <summary>スティックの値を書き込む(MobileTouchControls から呼ぶ)</summary>
    public static void SetMove(Vector2 value)
    {
        move = Vector2.ClampMagnitude(value, 1f);
    }

    /// <summary>アクションボタン(ストップ / なげる / パンチ)が押されたことを記録する(MobileTouchControls から呼ぶ)</summary>
    public static void PressAction()
    {
        actionPressedTime = Time.unscaledTime;
    }

    /// <summary>
    /// アクションボタンが押されていたら true を返し、押されたことを消す(1回押したら1回だけ true)。
    /// 押した直後(ActionBufferSeconds 以内)でなければ false。
    /// </summary>
    public static bool ConsumeAction()
    {
        if (actionPressedTime < 0f) return false;

        bool fresh = Time.unscaledTime - actionPressedTime <= ActionBufferSeconds;
        actionPressedTime = -1f;
        return fresh && !GameInputLock.IsLocked;
    }

    /// <summary>
    /// このフレームで画面を触り始めた位置(スクリーン座標)をすべて results に入れる。
    /// タッチに加えて、マウスの左クリックも含む(PCでもクリックで押せるように)。
    /// </summary>
    public static void GetTapsThisFrame(List<Vector2> results)
    {
        results.Clear();

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].press.wasPressedThisFrame)
                {
                    results.Add(touches[i].position.ReadValue());
                }
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            results.Add(mouse.position.ReadValue());
        }
    }

    // ドメインリロードなしで Play し直したとき、前回の値が残らないようにする
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        move = Vector2.zero;
        actionPressedTime = -1f;
        deviceClass = null;
    }
}
