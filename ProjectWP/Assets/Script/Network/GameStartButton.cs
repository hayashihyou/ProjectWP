using Cysharp.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 待機画面(02_PlayerJoin)右下の「人数確定」→「ゲームスタート」ボタン。
///
/// 1回目(人数確定)   : 参加を締め切って、空いている枠に CPU を入れる(CpuSetupState)。
///                       ホストはこの後、枠の下の ◀▶ で CPU の強さを選ぶ。
/// 2回目(ゲームスタート): ステージセレクトへ進む。
///
/// 押せるのはホストだけ(ゲームを始めるタイミングはホストが決める、という設計)。
/// ゲームスタートを押すと、サーバー側からシーンを切り替える。NetworkConfig.EnableSceneManagementが
/// 有効なので、この後に参加してくるクライアントも自動で同じシーンに揃う。
///
/// ホスト以外にもこのボタン自体は表示したままにする。何も表示しないと
/// 「どこから始めればいいか分からない」状態になってしまうため、非ホストには
/// 見た目をグレーアウトさせ(Buttonのinteractable=falseによる標準の無効化表示)、
/// ラベルを「ホストの開始を待っています...」に変えて、今はホストの操作待ちだと
/// 分かるようにする。
/// </summary>
public class GameStartButton : MonoBehaviour
{
    [SerializeField] private Button startButton;

    // 次に遷移するシーンの名前
    private const string NextSceneName = SceneNames.StageSelect;

    [Tooltip("人数を確定してから「ゲームスタート」が押せるようになるまでの秒数(続けて押して、CPU を選ぶ前に始まるのを防ぐ)")]
    [SerializeField] private float startDelayAfterConfirm = 0.5f;

    private const string ConfirmLabelText = "{人数|にんずう}{確定|かくてい}";
    private const string StartLabelText = "ゲームスタート";
    private const string WaitingForHostLabelText = "ホストの{開始|かいし}を{待|ま}っています...";

    private TMP_Text label;
    private bool isHost;

    // 人数を確定した時刻(Time.unscaledTime)
    private float confirmedTime;

    private void OnEnable()
    {
        CpuSetupState.Changed += RefreshLabel;
    }

    private void OnDisable()
    {
        CpuSetupState.Changed -= RefreshLabel;
    }

    private void Start()
    {
        isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        if (startButton != null)
        {
            // ホスト以外は押せないようにする。Buttonのinteractable=falseは
            // 見た目も自動でグレーアウトしてくれる(Disabled Colorの標準機能)ので、
            // 「今は操作できない」ことが視覚的にも伝わる。
            startButton.interactable = isHost;
            if (isHost)
            {
                startButton.onClick.AddListener(OnStartButtonClicked);
            }
        }

        label = GetComponentInChildren<TMP_Text>();
        RefreshLabel();

        // ホストの場合、ゲームパッド/キーボードのAボタン(決定)ですぐ押せるように
        // 最初から選択状態にしておく。
        // (ステージセレクトから戻ってきて、もう人数が確定しているときは、CpuSetupUI が CPU の枠を選ぶ)
        if (isHost && !IsConfirmed && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(gameObject);
        }
    }

    private static bool IsConfirmed => CpuSetupState.Instance != null && CpuSetupState.Instance.IsConfirmed;

    private void RefreshLabel()
    {
        if (label == null) return;

        string hostText = IsConfirmed ? StartLabelText : ConfirmLabelText;
        label.SetRubyText(isHost ? hostText : WaitingForHostLabelText);
    }

    private void OnStartButtonClicked()
    {
        // 1回目: 人数を確定する
        if (!IsConfirmed)
        {
            if (CpuSetupState.Instance == null) return; // 待機所に入った直後で、まだ準備ができていない

            confirmedTime = Time.unscaledTime;
            CpuSetupState.Instance.Confirm();
            return;
        }

        // 2回目: ゲームを始める
        if (Time.unscaledTime - confirmedTime < startDelayAfterConfirm) return;

        // 全員の画面でフェードをそろえて遷移する(ホスト以外が呼んだ場合は、NetworkSceneTransition側で無視される)。
        // 遷移中にもう一度押されても、NetworkSceneTransition側で多重起動を防いでいる。
        NetworkSceneTransition.Instance.LoadSceneForAllAsync(NextSceneName).Forget();
    }
}
