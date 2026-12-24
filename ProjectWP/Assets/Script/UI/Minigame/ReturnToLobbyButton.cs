using Cysharp.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ステージセレクトの「参加者リストに戻る」ボタン。全員をフェード付きで待機所(02_PlayerJoin)に戻す。
/// 戻った後は、CPU の強さを選んでいる状態から始まる(CpuSetupState)。
///
/// 画面を移せるのはホストだけなので、参加者の画面には出さない。
/// </summary>
[RequireComponent(typeof(Button))]
public class ReturnToLobbyButton : MonoBehaviour
{
    private void Awake()
    {
        bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
        gameObject.SetActive(isHost);
        GetComponent<Button>().onClick.AddListener(OnClicked);
    }

    private static void OnClicked()
    {
        // 遷移中にもう一度押されたとき(ミニゲームを選んだ直後など)は、NetworkSceneTransition 側で無視される
        NetworkSceneTransition.Instance.LoadSceneForAllAsync(SceneNames.PlayerJoin).Forget();
    }
}
