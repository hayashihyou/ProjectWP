using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// テスト用:カメラを WASD で水平に動かす。向きは変えない。
/// </summary>
public class CameraCenterCameraMover : MonoBehaviour
{
    [Tooltip("移動の速さ(m/秒)")]
    [SerializeField] private float moveSpeed = 5f;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        // WASD の入力をまとめる
        Vector2 input = Vector2.zero;
        if (keyboard.wKey.isPressed) input.y += 1f;
        if (keyboard.sKey.isPressed) input.y -= 1f;
        if (keyboard.dKey.isPressed) input.x += 1f;
        if (keyboard.aKey.isPressed) input.x -= 1f;
        if (input == Vector2.zero) return;

        // カメラの向きを地面に沿わせた前・右を使う(W で前に進んでも地面にもぐらない)
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        Vector3 move = (forward * input.y + right * input.x).normalized;

        transform.position += move * moveSpeed * Time.deltaTime;
    }
}
