using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// 待機所の「CPU の強さを選ぶ UI」の取りまとめ役。
/// CpuSetupState を見て、CPU の枠の下にだけ CpuLevelSelector を出し、操作をホストの CpuSetupState に渡す。
/// ホスト以外の画面では ◀▶ を出さず、選ばれている強さだけを見せる。
/// 人数が確定している間は、ホストにだけ「人数を選び直す」(確定の取り消し)ボタンも出す。
/// </summary>
public class CpuSetupUI : MonoBehaviour
{
    [Tooltip("1P〜4P の順に、枠の下に置いた強さの選択部品")]
    [SerializeField] private CpuLevelSelector[] selectors = new CpuLevelSelector[PlayerSlotManager.SlotCount];

    [Tooltip("選択部品の次に移る先(ゲームスタートのボタン)")]
    [SerializeField] private Button startButton;

    [Tooltip("「人数を選び直す」ボタン。押すと人数の確定を取り消す")]
    [SerializeField] private Button cancelButton;

    // 前に見たときに人数が確定していたか(確定した瞬間だけ、選択を CPU の枠へ移すため)
    private bool wasConfirmed;

    private void Awake()
    {
        cancelButton.onClick.AddListener(() =>
        {
            if (CpuSetupState.Instance != null) CpuSetupState.Instance.CancelConfirm();
        });

        for (int i = 0; i < selectors.Length; i++)
        {
            int slotIndex = i; // ラムダの中で使うので、ループ変数をコピーしておく
            selectors[i].LevelChangeRequested += direction =>
            {
                if (CpuSetupState.Instance != null) CpuSetupState.Instance.ChangeLevel(slotIndex, direction);
            };
        }
    }

    private void OnEnable()
    {
        CpuSetupState.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        CpuSetupState.Changed -= Refresh;
    }

    private void Update()
    {
        RestoreSelectionOnNavigate();
    }

    private void Refresh()
    {
        CpuSetupState state = CpuSetupState.Instance;
        bool confirmed = state != null && state.IsConfirmed;
        bool canEdit = confirmed && state.IsServer;

        var visible = new List<Selectable>();
        for (int i = 0; i < selectors.Length; i++)
        {
            bool show = confirmed && state.IsCpuSlot(i);
            if (show)
            {
                selectors[i].Show(state.GetLevel(i), canEdit, state.CanChangeLevel(i, -1), state.CanChangeLevel(i, 1));
                visible.Add(selectors[i]);
            }
            selectors[i].gameObject.SetActive(show);
        }

        cancelButton.gameObject.SetActive(canEdit);

        if (canEdit) UpdateSelection(visible);
        else if (wasConfirmed) ResetSelection();
        wasConfirmed = confirmed;
    }

    // 確定を取り消したら、消えた部品ではなく「人数確定」ボタンを選んだ状態に戻す
    private void ResetSelection()
    {
        startButton.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        if (EventSystem.current != null) SelectFirst();
    }

    // パッド・キーボードの移動先を「左の CPU → 右の CPU → ゲームスタート ⇔(左右) 人数を選び直す」の順につなぐ
    private void UpdateSelection(List<Selectable> visible)
    {
        for (int i = 0; i < visible.Count; i++)
        {
            Selectable up = i > 0 ? visible[i - 1] : null;
            Selectable down = i < visible.Count - 1 ? visible[i + 1] : startButton;
            ((CpuLevelSelector)visible[i]).SetNeighbors(up, down);
        }

        Selectable last = visible.Count > 0 ? visible[visible.Count - 1] : null;
        startButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = last, selectOnLeft = cancelButton };
        cancelButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = last, selectOnRight = startButton };

        // 確定した瞬間と、選んでいた枠が消えたとき(ちょうど人が入ってきた)は、先頭を選び直す
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null) return;

        GameObject current = eventSystem.currentSelectedGameObject;
        bool lostSelection = current != null && !current.activeInHierarchy;
        if (!wasConfirmed || lostSelection) SelectFirst();
    }

    private void SelectFirst()
    {
        Selectable first = startButton;
        foreach (CpuLevelSelector selector in selectors)
        {
            if (selector.gameObject.activeInHierarchy) { first = selector; break; }
        }

        if (first.IsInteractable()) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    // 何もない場所をクリックすると選択が外れるので、その後パッドやキーボードを動かしたら選び直す
    private void RestoreSelectionOnNavigate()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null || eventSystem.currentSelectedGameObject != null) return;

        var module = eventSystem.currentInputModule as InputSystemUIInputModule;
        if (module == null || module.move == null) return;

        if (module.move.action.WasPerformedThisFrame()) SelectFirst();
    }
}
