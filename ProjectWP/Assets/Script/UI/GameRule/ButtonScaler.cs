using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// スタートボタン(UIのButton)にアタッチする
public class ButtonScaler : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private float scaleRate = 1.2f; // 何倍に大きくするか
    [SerializeField] private float speed = 15f;      // 大きさが変わる速さ
    [SerializeField] private Color pressedTint = new Color(0.7f, 0.7f, 0.7f, 1f); // 押している間の色味

    private Vector3 defaultScale;
    private bool isPointerOver;
    private bool isPointerDown;
    private Graphic graphic; // ボタンの画像
    private Color defaultColor;

    private void Awake()
    {
        defaultScale = transform.localScale;
        graphic = GetComponent<Graphic>();
        defaultColor = graphic.color;
    }

    // マウスの左ボタンを押した
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) isPointerDown = true;
    }

    // マウスの左ボタンを離した
    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) isPointerDown = false;
    }

    // カーソルがボタンに乗った
    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
    }

    // カーソルがボタンから離れた
    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
    }

    private void Update()
    {
        bool controllerPressed = IsControllerPressed();

        // 押している間は元の色に灰色を掛けて暗くする
        bool pressed = isPointerDown || controllerPressed;
        graphic.color = pressed ? defaultColor * pressedTint : defaultColor;

        bool enlarge = isPointerOver || controllerPressed;
        Vector3 target = enlarge ? defaultScale * scaleRate : defaultScale;
        transform.localScale = Vector3.Lerp(transform.localScale, target, speed * Time.unscaledDeltaTime);
    }

    // コントローラーの決定ボタンを押している間 true
    private bool IsControllerPressed()
    {
#if ENABLE_INPUT_SYSTEM
        // 下側のボタン(XboxのA、PSの×)
        return Gamepad.current != null && Gamepad.current.buttonSouth.isPressed;
#else
        // 旧Input Manager(Submitにはキーボードの Enter / Space も含まれる)
        return Input.GetButton("Submit");
#endif
    }

    private void OnDisable()
    {
        isPointerOver = false;
        isPointerDown = false;
        transform.localScale = defaultScale;
        graphic.color = defaultColor;
    }
}