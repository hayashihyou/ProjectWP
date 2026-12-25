using Unity.Netcode;
using UnityEngine;

/// <summary>
/// CPU のキャラクターを出すクラス。ステージセレクト(03_StageSelect)に1つだけ置く。
///
/// 待機所で決めた強さ(CpuSlotSettings)を見て、人間がいない枠すべてに CPU のキャラクターを出す(いつも4人で対戦するため)。
/// 出したキャラクターは人間と同じくシーンをまたいで残り、そのままミニゲームの参加者になる(MinigameBase が IsCpu を付ける)。
/// ステージセレクトではキャラクターの見た目が隠れているので、出てくるところは見えない。
///
/// 出すのはサーバー(ホスト)だけ。待機所に戻ると CpuSetupState が DespawnAll で片付ける。
/// </summary>
public class CpuPlayerSpawner : MonoBehaviour
{
    [Tooltip("キャラクターのプレハブ(SM_Chibi_Character)。人間と同じものを使う")]
    [SerializeField] private GameObject characterPrefab;

    [Tooltip("強さが決まっていない枠(確定した後に人が抜けた枠)に入れる CPU の強さ")]
    [SerializeField] private CpuLevel defaultLevel = CpuLevel.Normal;

    // ステージセレクトにいる間に人が抜けることもあるので、空いた枠がないかを調べ続ける
    private const float CheckIntervalSeconds = 0.5f;
    private float nextCheckTime;

    private void Update()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsServer) return;

        // 全員の読み込みが終わってから出す(読み込みの途中に出すと、その人の画面ではシーンと一緒に消えてしまう)
        if (NetworkSceneTransition.Instance == null || NetworkSceneTransition.Instance.IsTransitioning) return;

        if (Time.unscaledTime < nextCheckTime) return;
        nextCheckTime = Time.unscaledTime + CheckIntervalSeconds;

        FillEmptySlots();
    }

    private void FillEmptySlots()
    {
        var hasCharacter = new bool[PlayerSlotManager.SlotCount];
        foreach (PlayerSlot player in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            int slot = player.SlotIndex;
            if (slot >= 0 && slot < hasCharacter.Length) hasCharacter[slot] = true;
        }

        for (int i = 0; i < hasCharacter.Length; i++)
        {
            if (!hasCharacter[i]) Spawn(i);
        }
    }

    private void Spawn(int slotIndex)
    {
        CpuLevel level = CpuSlotSettings.GetLevel(slotIndex);
        if (level == CpuLevel.None) level = defaultLevel;

        GameObject character = Instantiate(characterPrefab);
        character.GetComponent<PlayerSlot>().SetupAsCpu(slotIndex, level);
        character.GetComponent<NetworkObject>().Spawn();
    }

    /// <summary>CPU のキャラクターを全部消す(サーバーだけ)</summary>
    public static void DespawnAll()
    {
        foreach (PlayerSlot player in FindObjectsByType<PlayerSlot>(FindObjectsSortMode.None))
        {
            if (player.IsCpu && player.IsSpawned) player.NetworkObject.Despawn();
        }
    }
}
