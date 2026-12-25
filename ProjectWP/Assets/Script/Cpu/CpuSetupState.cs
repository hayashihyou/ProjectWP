using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 待機所(02_PlayerJoin)の「人数確定」と「CPU の枠」の状態を、全員に同期するクラス。シーンに1つだけ置く。
///
/// 流れ:
///   1. 参加者を待っている間(IsConfirmed = false)
///   2. ホストが「人数確定」を押す → 新しい人の参加を締め切り、空いている枠を CPU の枠にする(IsConfirmed = true)
///   3. ホストが ◀▶ で、CPU の枠ごとに強さ(やさしい / ふつう / つよい / たつじん)を選ぶ
///      いつも4人で対戦するので、CPU を入れない枠は作れない
///   4. ホストが「ゲームスタート」を押す(GameStartButton)
///
/// 3 の間に「人数を選び直す」を押すと 1 に戻り、また参加できるようになる(選んだ強さは覚えておく)。
/// ステージセレクトから待機所に戻ってきたときは、前に選んだ強さのまま 3 から始まる。
///
/// 値を変えられるのはサーバー(ホスト)だけ。見た目(CpuSetupUI / CpuWaitingCharacters)は Changed を聞いて作り直す。
/// 決まった強さは CpuSlotSettings に写しておくので、待機所を出た後はそちらを読む。
/// </summary>
public class CpuSetupState : NetworkBehaviour
{
    // 「CPU の枠ではない」(人間がいる、またはまだ人数が決まっていない)ことを表す値
    private const int NotCpuSlot = -1;

    public static CpuSetupState Instance { get; private set; }

    /// <summary>人数確定・CPU の枠・強さのどれかが変わったとき(全員の画面でそれぞれ呼ばれる)</summary>
    public static event Action Changed;

    [Tooltip("人数を確定したとき、空いている枠に最初に入れておく CPU の強さ")]
    [SerializeField] private CpuLevel defaultLevel = CpuLevel.Normal;

    // ステージセレクトから戻ってきたときに元の設定に戻すための控え(サーバーだけが使う)。
    // このオブジェクトは待機所を出ると消えるので、static で覚えておく
    private static readonly int[] SavedSlotLevels = new int[PlayerSlotManager.SlotCount];

    // 人数が決まったか。サーバーだけが書き換え、全員に同期される
    private readonly NetworkVariable<bool> isConfirmed = new NetworkVariable<bool>(false);

    // 枠ごとの CPU の強さ(CpuLevel の番号)。CPU の枠でなければ NotCpuSlot。サーバーだけが書き換え、全員に同期される
    private readonly NetworkList<int> slotLevels = new NetworkList<int>();

    /// <summary>人数が決まったか(true の間は CPU の強さを選べる)</summary>
    public bool IsConfirmed => IsSpawned && isConfirmed.Value;

    /// <summary>その枠(0 = 1P)が CPU 用の枠か</summary>
    public bool IsCpuSlot(int slotIndex)
    {
        return IsConfirmed && slotIndex >= 0 && slotIndex < slotLevels.Count && slotLevels[slotIndex] != NotCpuSlot;
    }

    /// <summary>その枠の CPU の強さ。CPU の枠でなければ None</summary>
    public CpuLevel GetLevel(int slotIndex)
    {
        return IsCpuSlot(slotIndex) ? (CpuLevel)slotLevels[slotIndex] : CpuLevel.None;
    }

    public override void OnNetworkSpawn()
    {
        Instance = this;

        if (IsServer)
        {
            // 参加を締め切ったまま待機所に来た = ステージセレクトから戻ってきた。
            // (部屋を作り直すと IsRoomPlaying は false に戻るので、前の部屋の設定は残らない)
            bool isReturning = NetworkBootstrap.Instance != null && NetworkBootstrap.Instance.IsRoomPlaying;

            for (int i = 0; i < PlayerSlotManager.SlotCount; i++)
            {
                slotLevels.Add(isReturning ? SavedSlotLevels[i] : NotCpuSlot);
            }

            if (isReturning)
            {
                ServerSyncCpuSlots(); // 待機所にいない間に抜けた人の枠を CPU の枠にする
                isConfirmed.Value = true;
            }
        }

        isConfirmed.OnValueChanged += OnConfirmedChanged;
        slotLevels.OnListChanged += OnSlotLevelsChanged;

        // 前に遊んだときの設定が残っていれば、ここで今の値に置き換わる
        NotifyChanged();
    }

    public override void OnNetworkDespawn()
    {
        isConfirmed.OnValueChanged -= OnConfirmedChanged;
        slotLevels.OnListChanged -= OnSlotLevelsChanged;
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        // ステージセレクトから戻ってきたら、CPU のキャラクターを片付ける(待機所では、見た目だけの人形を立たせる)
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer) CpuPlayerSpawner.DespawnAll();
    }

    private void Update()
    {
        if (IsServer && IsConfirmed) ServerSyncCpuSlots();
    }

    /// <summary>人数を確定して、空いている枠を CPU の枠にする(ホストだけ)</summary>
    public void Confirm()
    {
        if (!IsServer || !IsSpawned || isConfirmed.Value) return;

        // ここで新しい人の参加を締め切る(サーバー一覧には「プレイ中」と出る)
        if (NetworkBootstrap.Instance != null) NetworkBootstrap.Instance.SetRoomPlaying(true);

        ServerSyncCpuSlots();
        isConfirmed.Value = true;
    }

    /// <summary>
    /// 人数の確定を取り消して、また参加できるようにする(ホストだけ)。
    /// 強さの値は消さないので、もう一度確定すると、まだ空いている枠は前に選んだ強さのまま出る
    /// </summary>
    public void CancelConfirm()
    {
        if (!IsServer || !IsConfirmed || IsTransitioning) return;

        isConfirmed.Value = false;
        if (NetworkBootstrap.Instance != null) NetworkBootstrap.Instance.SetRoomPlaying(false);
    }

    // 「ゲームスタート」を押した後(画面が暗くなっている途中)か。この間は設定を変えない
    private static bool IsTransitioning =>
        NetworkSceneTransition.Instance != null && NetworkSceneTransition.Instance.IsTransitioning;

    /// <summary>CPU の強さを1つ切り替える(ホストだけ)。端まで行ったら、それ以上は変わらない</summary>
    /// <param name="direction">1 = 強く(▶)、-1 = 弱く(◀)</param>
    public void ChangeLevel(int slotIndex, int direction)
    {
        if (!CanChangeLevel(slotIndex, direction) || IsTransitioning) return;

        slotLevels[slotIndex] += direction;
    }

    /// <summary>その方向にまだ変えられるか(ホストだけ)。変えられない側の矢印を薄くするのに使う</summary>
    public bool CanChangeLevel(int slotIndex, int direction)
    {
        if (!IsServer || !IsCpuSlot(slotIndex)) return false;

        int next = slotLevels[slotIndex] + direction;
        return next >= (int)CpuLevel.Easy && next <= (int)CpuLevel.Expert;
    }

    // 人間がいる枠は CPU の枠から外し、空いている枠は CPU の枠にする(いつも4人で対戦するため、空きは残さない)。
    // 確定した後も毎フレーム見ておくことで、次の場合にも枠がずれない
    //   ・確定した瞬間に、ちょうど接続の途中だった人が後から枠に入ったとき
    //   ・確定した後に、誰かが抜けたとき
    private void ServerSyncCpuSlots()
    {
        PlayerSlotManager slots = PlayerSlotManager.Instance;
        if (slots == null) return;

        for (int i = 0; i < slotLevels.Count; i++)
        {
            bool hasPlayer = slots.IsOccupied(i);
            bool isCpuSlot = slotLevels[i] != NotCpuSlot;

            if (hasPlayer && isCpuSlot) slotLevels[i] = NotCpuSlot;
            else if (!hasPlayer && !isCpuSlot) slotLevels[i] = (int)defaultLevel;
        }
    }

    private void OnConfirmedChanged(bool previousValue, bool newValue) => NotifyChanged();

    private void OnSlotLevelsChanged(NetworkListEvent<int> changeEvent) => NotifyChanged();

    private void NotifyChanged()
    {
        for (int i = 0; i < PlayerSlotManager.SlotCount; i++)
        {
            CpuSlotSettings.SetLevel(i, GetLevel(i));
            if (IsServer && i < slotLevels.Count) SavedSlotLevels[i] = slotLevels[i];
        }

        Changed?.Invoke();
    }
}
