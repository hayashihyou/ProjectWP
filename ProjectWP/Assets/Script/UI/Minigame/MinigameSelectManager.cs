using Cysharp.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;


/// <summary>
/// ミニゲームセレクト管理
/// </summary>
public class MinigameSelectManager : MonoBehaviour
{
    [Header("コントローラー、キーボード操作で、最初に選択状態にするボタン")]
    [SerializeField] private Button firstSelectedButton;

    [Header("説明画面(未設定なら、説明を出さずにすぐミニゲームへ移動する)")]
    [SerializeField] private GameRuleScreen gameRuleScreen;


    // 画面表示時に最初のボタンを選択状態にする
    private void Start()
    {
        SelectFirstButton();
    }


    // 更新処理
    private void Update()
    {
        // 説明画面を出している間は、後ろの●を選択状態に戻さない
        if (gameRuleScreen != null && gameRuleScreen.IsOpen) { return; }

        RestoreSelectionOnNavigate();
    }


    // 最初のボタンを選択状態にする
    private void SelectFirstButton()
    {
        if(firstSelectedButton == null || EventSystem.current ==null)
        {
            return;
        }

        EventSystem.current.SetSelectedGameObject(firstSelectedButton.gameObject);
    }


    // マウスやタップで何もない場所を押すと選択状態が解除される為
    // その状態で十字キーやスティックを操作したら、最初のボタンを選択状態に戻す
    private void RestoreSelectionOnNavigate()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null || eventSystem.currentSelectedGameObject != null)
        {
            return;
        }

        InputSystemUIInputModule module = eventSystem.currentInputModule as InputSystemUIInputModule;

        if(module == null || module == null || module.move == null)
        {
            return;
        }

        if(module.move.action.WasPerformedThisFrame())
        {
            SelectFirstButton();
        }
    }


    // 選ばれたミニゲームを保存し、説明画面を出す。説明画面で決定されたらミニゲームへ移動する
    public void StartMinigame(MinigameType type, string sceneName)
    {
        // 説明画面を出している間に、後ろの●が押されても無視する
        if (gameRuleScreen != null && gameRuleScreen.IsOpen) { return; }

        if(MinigameManager.Instance != null)
        {
            MinigameManager.Instance.SetSelectedMinigame(type);
        }

        NetworkManager networkManager = NetworkManager.Singleton;
        bool isOnline = networkManager != null && networkManager.IsListening;

        // オンラインで決められるのはホストだけ(参加者が押しても何も起きない)。
        // ステージ選択に来た直後のフェード中も、まだ受け付けない
        if (isOnline && NetworkSceneTransition.Instance != null
            && (!networkManager.IsServer || NetworkSceneTransition.Instance.IsTransitioning))
        {
            return;
        }

        // 説明画面があれば出す。無いミニゲームは、今までどおりすぐ移動する
        if (gameRuleScreen != null
            && gameRuleScreen.TryShow(type, () => LoadMinigame(sceneName, gameRuleScreen.HalfFadeSeconds)))
        {
            return;
        }

        LoadMinigame(sceneName);
    }


    // ミニゲームのシーンへフェード付きで移動する(fadeDuration が0未満なら、フェードの秒数は共通の設定のまま)
    private void LoadMinigame(string sceneName, float fadeDuration = -1f)
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        bool isOnline = networkManager != null && networkManager.IsListening;

        if (isOnline && NetworkSceneTransition.Instance != null)
        {
            // 接続後：ホストが全員をフェード付きで移動させる
            NetworkSceneTransition.Instance.LoadSceneForAllAsync(sceneName, fadeDuration).Forget();
        }

        else
        {
            // 接続前：このシーンを単体で再生した時など
            SceneLoader.Instance.LoadSceneAsync(
                sceneName, useFade: true, fadeOutDuration: fadeDuration, fadeInDuration: fadeDuration).Forget();
        }
    }
}
