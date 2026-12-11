using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// テスト用:ダミーのプレイヤーを WASD で動かす。動く向きは画面(メインカメラ)の向きに合わせる。
/// 本物のプレイヤーに置き換えたら消してよい。
/// </summary>
public class CameraCenterDummyMover : MonoBehaviour
{
    [Tooltip("移動の速さ(m/秒)")]
    [SerializeField] private float moveSpeed = 5f;

    [Tooltip("向きを変える速さ(度/秒)")]
    [SerializeField] private float turnSpeed = 720f;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Camera viewCamera = Camera.main;
        if (keyboard == null || viewCamera == null) return;

        // WASD の入力をまとめる
        Vector2 input = Vector2.zero;
        if (keyboard.wKey.isPressed) input.y += 1f;
        if (keyboard.sKey.isPressed) input.y -= 1f;
        if (keyboard.dKey.isPressed) input.x += 1f;
        if (keyboard.aKey.isPressed) input.x -= 1f;
        if (input == Vector2.zero) return;

        // 画面の上が奥、右が右になるように、カメラの向きを地面に沿わせて使う
        Vector3 forward = Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(viewCamera.transform.right, Vector3.up).normalized;
        Vector3 move = (forward * input.y + right * input.x).normalized;

        transform.position += move * moveSpeed * Time.deltaTime;

        // 進む方向を向く
        Quaternion target = Quaternion.LookRotation(move, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
    }
}
