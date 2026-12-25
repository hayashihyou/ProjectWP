using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ミニゲームの説明画面(遊び方・操作方法)を出すクラス。03_StageSelect に1つだけ置く。
///
/// 流れ: ステージ選択 →(黒フェード)→ 説明画面 → 決定 →(黒フェード)→ ミニゲーム
///
/// 説明画面は、オンラインでは全員の画面に出る。進められるのはホストだけ
/// (参加者のスタートボタンは押せない見た目になる)。
///
/// 決定の操作: パッド = A / キーボード = Space / マウス = スタートをクリック / スマホ・タブレット = スタートをタッチ
///
/// ミニゲームの説明画面を増やすとき:
///   1. 説明画面のプレハブを作って、このオブジェクトの子に置く
///   2. Inspector の Rules に1つ足して、ミニゲームの種類と、置いた説明画面を設定する
/// Rules に無いミニゲームは、説明画面を出さずにそのまま始まる。
/// </summary>
public class GameRuleScreen : MonoBehaviour
{
    [Serializable]
    private class RuleEntry
    {
        [Tooltip("どのミニゲームの説明か")]
        public MinigameType minigameType;

        [Tooltip("説明画面(このオブジェクトの子に置いたもの)")]
        public GameObject screen;

        [Tooltip("説明画面のスタートボタン")]
        public Button startButton;
    }

    [Header("ミニゲームごとの説明画面")]
    [SerializeField] private List<RuleEntry> rules = new List<RuleEntry>();

    [Header("黒フェードの秒数(暗くなる + 明るくなる の合計)")]
    [SerializeField] private float fadeSeconds = 0.8f;

    // ホスト → 参加者「この説明画面を出して」
    private const string ShowMessage = "GameRuleScreen.Show";

    private NetworkManager networkManager;
    private RuleEntry current;   // 今出している説明画面
    private Action onDecided;    // 決定したときにやること(ホストだけが持つ)
    private bool canDecide;      // 決定の操作を受け付けているか

    /// <summary>説明画面を出しているか(出し始めのフェード中も true)</summary>
    public bool IsOpen => current != null;

    /// <summary>暗くなるだけ・明るくなるだけの秒数(合計の半分ずつ)</summary>
    public float HalfFadeSeconds => fadeSeconds * 0.5f;

    private bool IsOnline => networkManager != null && networkManager.IsListening;

    private void Awake()
    {
        foreach (RuleEntry rule in rules)
        {
            rule.screen.SetActive(false);
        }

        networkManager = NetworkManager.Singleton;
        if (IsOnline)
        {
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ShowMessage, OnShowReceived);
        }
    }

    private void OnDestroy()
    {
        // 切断した後は CustomMessagingManager が null になっている
        if (networkManager != null && networkManager.CustomMessagingManager != null)
        {
            networkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ShowMessage);
        }
    }

    /// <summary>
    /// 説明画面を全員に出す。オンラインではホストだけが呼ぶ。
    /// 説明画面が用意されていないミニゲームなら、何もせず false を返す。
    /// </summary>
    /// <param name="onDecided">スタートが決定されたときに1回だけ呼ばれる処理(ミニゲームへの移動)</param>
    public bool TryShow(MinigameType type, Action onDecided)
    {
        RuleEntry rule = FindRule(type);
        if (rule == null) { return false; }

        this.onDecided = onDecided;
        SendShowToClients(type);
        ShowAsync(rule, isDecider: true, destroyCancellationToken).Forget();
        return true;
    }

    private RuleEntry FindRule(MinigameType type) => rules.Find(r => r.minigameType == type);

    private void SendShowToClients(MinigameType type)
    {
        if (!IsOnline) { return; }

        var clientIds = new List<ulong>();
        foreach (ulong id in networkManager.ConnectedClientsIds)
        {
            if (id != NetworkManager.ServerClientId) { clientIds.Add(id); }
        }
        if (clientIds.Count == 0) { return; } // 送る相手がいないのに送るとエラーになる

        using var writer = new FastBufferWriter(sizeof(int), Allocator.Temp);
        writer.WriteValueSafe((int)type);
        networkManager.CustomMessagingManager.SendNamedMessage(ShowMessage, clientIds, writer);
    }

    private void OnShowReceived(ulong senderClientId, FastBufferReader reader)
    {
        if (networkManager.IsServer) { return; }

        reader.ReadValueSafe(out int type);
        RuleEntry rule = FindRule((MinigameType)type);
        if (rule != null && !IsOpen) { ShowAsync(rule, isDecider: false, destroyCancellationToken).Forget(); }
    }

    // 暗くする → 説明画面を出す → 明るくする → 決定の操作を受け付ける
    private async UniTaskVoid ShowAsync(RuleEntry rule, bool isDecider, CancellationToken ct)
    {
        current = rule;
        canDecide = false;

        // 後ろの●が選択されたままだと、Aボタンで●まで押されてしまうので外す
        if (EventSystem.current != null) { EventSystem.current.SetSelectedGameObject(null); }

        await SceneLoader.Instance.FadeOutAsync(HalfFadeSeconds, ct);

        rule.screen.SetActive(true);
        rule.startButton.interactable = isDecider;
        // 参加者のボタンは、カーソルを乗せたりAを押したりしても反応しないようにする
        if (rule.startButton.TryGetComponent(out ButtonScaler scaler)) { scaler.enabled = isDecider; }
        // クリックとタッチは Button が受け取る
        if (isDecider) { rule.startButton.onClick.AddListener(Decide); }

        await SceneLoader.Instance.FadeInAsync(HalfFadeSeconds, ct);

        canDecide = isDecider;
    }

    // パッドのAとSpaceは、ボタンが選択されていなくても押せるように、ここで直接見る
    private void Update()
    {
        if (!canDecide || GameInputLock.IsLocked) { return; }

        bool pressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        foreach (Gamepad pad in Gamepad.all)
        {
            pressed |= pad.buttonSouth.wasPressedThisFrame;
        }

        // Button を押したのと同じ扱いにする(決定音も鳴る)。クリック直後でボタンが選択されていても、
        // Decide は1回しか動かない
        if (pressed) { current.startButton.onClick.Invoke(); }
    }

    private void Decide()
    {
        if (!canDecide) { return; }
        canDecide = false;

        current.startButton.onClick.RemoveListener(Decide);
        onDecided?.Invoke();
    }
}
