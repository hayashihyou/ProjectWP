using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using TMPro;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

/// <summary>
/// タイトル画面 → サーバー選択画面 の流れを担当するクラス。
///
/// 「Server 1/2/3」は常時起動している専用サーバーではなく、
/// 最初にそのサーバーを選んだ人がその場でホストになる方式(専用サーバーは用意しない)。
/// Unity Lobbyサービスを「今どのサーバーに何人いるか」の一覧板として使う:
///   - サーバーが空 → Lobbyがまだ存在しない → 選ぶと自分がホストになり、新しくLobbyを作る
///   - サーバーに誰かいる → Lobbyが既にある → 選ぶとそのLobbyに参加し、
///     Lobbyに保存されているRelayの参加コードを使って自動で接続する
///     (参加コードを手入力する必要はない)
///
/// Relayへの接続自体(参加コードを使ってホスト/参加する処理)はNetworkBootstrapに任せ、
/// このクラスは「どのサーバーを選ぶか」の画面表示とLobbyサービスとのやり取りだけを担当する。
/// </summary>
public class ServerListUI : MonoBehaviour
{
    [Header("画面切り替え")]
    [Tooltip("最初に表示するタイトル画面")]
    [SerializeField] private GameObject titlePanel;

    [Tooltip("サーバー選択画面全体の背景パネル(ServerListPanelとStatusTextを含む箱)。" +
        "タイトル画面表示中はこれごと隠す")]
    [SerializeField] private GameObject connectionPanel;

    [Tooltip("スタートボタンを押すと表示するサーバー選択画面")]
    [SerializeField] private GameObject serverListPanel;

    [SerializeField] private Button startButton;

    [Header("タイトル演出(TitleUIプレハブの中のもの)")]
    [Tooltip("TitleUI > Canvas に付いている TitleSequenceController")]
    [SerializeField] private TitleSequenceController titleSequence;

    [Tooltip("TitleUI > Canvas > TitleStartText に付いている StartTextBlink")]
    [SerializeField] private StartTextBlink startTextBlink;

    [Header("サーバーの行(上から Server 1, 2, 3 の順で並べる)")]
    [SerializeField] private Button[] serverRowButtons = new Button[3];
    [SerializeField] private TextMeshProUGUI[] serverRowLabels = new TextMeshProUGUI[3];

    [Header("ほかのボタン")]
    [Tooltip("サーバー一覧の下に置く。押すと、サーバー一覧(人数・プレイ中)を取り直す")]
    [SerializeField] private Button refreshButton;

    [Tooltip("画面の右下に置く(サーバー一覧の外)。押すと、タイトルの最初の画面に戻る。サーバー選択画面の間だけ表示する")]
    [SerializeField] private Button backButton;

    // 更新ボタンを続けて押せない秒数。Lobby への問い合わせが多すぎると断られる(429)ため
    private const float RefreshCooldownSeconds = 2f;

    // Lobby上でのサーバー名。この名前で「どのサーバーか」を判定する(画面には出さない)。
    // ※変えると、変える前の版で遊んでいる人と部屋が見えなくなるので、表示を直すときは DisplayNames の方を変える
    private static readonly string[] ServerNames = { "Server 1", "Server 2", "Server 3" };

    // 画面に出すサーバー名。並びは ServerNames と同じ
    private static readonly string[] DisplayNames = { "サーバー 1", "サーバー 2", "サーバー 3" };

    // Lobbyのデータに、Relayの参加コードを保存するときのキー名
    private const string RelayJoinCodeKey = "relayJoinCode";

    // 直近のQueryLobbiesAsyncの結果。index([0]=Server1, [1]=Server2, [2]=Server3)に
    // 対応するLobbyが見つかっていればそれを、無ければnullを入れる。
    private readonly Lobby[] cachedLobbies = new Lobby[3];

    // タイトルからもう進んだか(キーとタッチが同時に来ても、進む処理は1回だけにする)
    private bool titleInputDone;

    // タイトル中にタッチを見張っているか / タッチした位置(歯車の上か)を調べている最中か / 直前に触っていたか
    private bool watchingTitleTouch;
    private bool titleTouchChecking;
    private bool titleTouchWasPressed;

    private void Awake()
    {
        // 「Start」ボタンはクリックでも押せるようにしておく(マウス操作用)。
        // それとは別に、下のShowTitlePanel()で「何かボタンを押したら進む」も仕込む。
        if (startButton != null) startButton.onClick.AddListener(OnStartButtonClicked);

        // 「はじめる」が消え終わったら、サーバー選択画面に切り替える
        if (titleSequence != null) titleSequence.onSequenceCompleted.AddListener(OnStartButtonClicked);

        for (int i = 0; i < serverRowButtons.Length; i++)
        {
            int index = i; // ラムダに渡すインデックスがずれないよう、ループ変数をローカルにコピーしておく
            if (serverRowButtons[i] != null)
            {
                serverRowButtons[i].onClick.AddListener(() => OnServerRowClicked(index));
            }
        }

        if (refreshButton != null) refreshButton.onClick.AddListener(OnRefreshButtonClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackButtonClicked);

        ShowTitlePanel();
    }

    private void ShowTitlePanel()
    {
        if (titlePanel != null) titlePanel.SetActive(true);
        // サーバー選択画面の背景ごと隠す(空の箱が画面端に残らないようにする)
        if (connectionPanel != null) connectionPanel.SetActive(false);
        if (serverListPanel != null) serverListPanel.SetActive(false);
        if (backButton != null) backButton.gameObject.SetActive(false);

        // 「何かボタン(キーボード/マウス/ゲームパッド)を押したら次に進む」を1回だけ待つ。
        // ここで押されたデバイスを、この端末の操作デバイスとして記録しておく。
        titleInputDone = false;
        InputSystem.onAnyButtonPress.CallOnce(OnAnyButtonPressedOnTitle);

        // タッチは onAnyButtonPress には届かない(Input System がタッチを「ボタンを押した」と数えない)ので、
        // スマホ用に別で見張って、画面のどこかを触ったら進むようにする
        StartWatchingTitleTouch();
    }

    private void OnDestroy()
    {
        StopWatchingTitleTouch();
    }

    // ==================== タイトルでのタッチ(スマホ対応) ====================
    // このスクリプトはタイトル中は非表示の ConnectionPanel に付いていて Update が動かないので、
    // Input System の更新のたびに呼ばれる onAfterUpdate でタッチを見る

    private void StartWatchingTitleTouch()
    {
        titleTouchChecking = false;
        titleTouchWasPressed = Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed;
        if (watchingTitleTouch) return;
        watchingTitleTouch = true;
        InputSystem.onAfterUpdate += PollTitleTouch;
    }

    private void StopWatchingTitleTouch()
    {
        if (!watchingTitleTouch) return;
        watchingTitleTouch = false;
        InputSystem.onAfterUpdate -= PollTitleTouch;
    }

    private void PollTitleTouch()
    {
        if (this == null) { InputSystem.onAfterUpdate -= PollTitleTouch; return; } // シーンごと消えた

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen == null) return;

        // 触り始めた瞬間だけを拾う(触りっぱなしで何度も反応しないように)
        bool pressed = touchscreen.primaryTouch.press.isPressed;
        bool began = pressed && !titleTouchWasPressed;
        titleTouchWasPressed = pressed;
        if (!began) return;

        if (titleInputDone || titleTouchChecking) return;

        // ロゴの演出中(まだ「はじめる」が出ていない)・設定画面を開いている間は進まない
        if (startTextBlink != null && !startTextBlink.IsPlaying) return;
        if (IsAnySettingsOpen) return;

        titleTouchChecking = true;
        ProceedIfTouchNotOnGearButton(touchscreen);
    }

    // 1フレーム待ってから、触った位置が歯車の上でなければ「はじめる」に進む(マウスのときと同じ考え方)
    private async void ProceedIfTouchNotOnGearButton(Touchscreen touchscreen)
    {
        await Task.Yield();
        if (this == null) { return; }
        titleTouchChecking = false;

        if (titleInputDone) return;
        if (IsAnySettingsOpen || IsOverGearButton(touchscreen.primaryTouch.position.ReadValue())) return; // 歯車を押しただけ

        ProceedFromTitle(touchscreen.primaryTouch.press);
    }

    private void OnAnyButtonPressedOnTitle(InputControl control)
    {
        // タッチなどでもう進んだ後なら何もしない(待ち直しもしない)
        if (titleInputDone) return;

        // ロゴの演出中(まだ「はじめる」が出ていない)に押されたときは進まず、もう一度待ち直す
        if (startTextBlink != null && !startTextBlink.IsPlaying)
        {
            InputSystem.onAnyButtonPress.CallOnce(OnAnyButtonPressedOnTitle);
            return;
        }

        // 設定画面が開いている間のキー/クリックは設定画面の操作なので、「はじめる」には進まない
        if (IsAnySettingsOpen)
        {
            InputSystem.onAnyButtonPress.CallOnce(OnAnyButtonPressedOnTitle);
            return;
        }

        // マウス/タッチで押されたときは、右上の歯車を押しただけかもしれないので、1フレーム待ってから調べる。
        // (この通知が来た瞬間は、押した位置がまだ反映されていないことがあるため。特にタッチ)
        if (control.device is Pointer pointer)
        {
            ProceedIfNotOnGearButton(control, pointer);
            return;
        }

        ProceedFromTitle(control);
    }

    // 1フレーム待って押した位置が反映されてから、歯車の上でなければ「はじめる」に進む。
    // ※このスクリプトはタイトル中は非表示の ConnectionPanel に付いているので、
    //   コルーチン(StartCoroutine)は使えない。代わりに await Task.Yield() で1フレーム待つ
    private async void ProceedIfNotOnGearButton(InputControl control, Pointer pointer)
    {
        await Task.Yield();
        if (this == null) { return; } // 待っている間にシーンが切り替わったら何もしない

        if (IsAnySettingsOpen || IsOverGearButton(pointer.position.ReadValue()))
        {
            // 歯車を押しただけなので進まず、もう一度「何かボタン」を待ち直す
            InputSystem.onAnyButtonPress.CallOnce(OnAnyButtonPressedOnTitle);
            return;
        }

        ProceedFromTitle(control);
    }

    // 「せってい」メニューか音量設定の画面が開いているか
    private static bool IsAnySettingsOpen => SettingsMenu.IsOpen || SoundSettingsMenu.IsOpen;

    // 画面上のこの位置に歯車ボタン(SettingsMenuOpener / SoundSettingsOpener 付きのボタン)があるかどうか
    private static bool IsOverGearButton(Vector2 screenPosition)
    {
        if (EventSystem.current == null) { return false; }

        var eventData = new PointerEventData(EventSystem.current) { position = screenPosition };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(eventData, hits);
        foreach (RaycastResult hit in hits)
        {
            // ※スタートボタンなど他のUIはこれまでどおり「はじめる」に進ませたいので、歯車だけを見る
            if (hit.gameObject.GetComponentInParent<SettingsMenuOpener>() != null) { return true; }
            if (hit.gameObject.GetComponentInParent<SoundSettingsOpener>() != null) { return true; }
        }
        return false;
    }

    // タイトルから「はじめる」に進む(押したデバイスの記録 → 決定音 → 「はじめる」を消す)
    private void ProceedFromTitle(InputControl control)
    {
        // 進むのは1回だけ(キーとタッチが重なっても、決定音が2回鳴ったりしないように)
        if (titleInputDone) return;
        titleInputDone = true;
        StopWatchingTitleTouch();

        if (LocalInputDeviceService.Instance != null)
        {
            LocalInputDeviceService.Instance.SetChosenDevice(control.device);
        }

        // 「はじめる」で押したときの決定音(ボタンではないので ButtonSound は付かない)
        SoundManager.Instance.PlaySe(ButtonSound.DefaultDecideId);

        // 「はじめる」をフェードアウトさせる。
        // 消え終わると titleSequence.onSequenceCompleted が呼ばれ、OnStartButtonClicked でサーバー選択画面に切り替わる
        if (startTextBlink != null)
        {
            startTextBlink.StartExit();
        }
        else
        {
            OnStartButtonClicked();
        }
    }

    private async void OnStartButtonClicked()
    {
        if (titlePanel != null) titlePanel.SetActive(false);
        if (connectionPanel != null) connectionPanel.SetActive(true);
        if (serverListPanel != null) serverListPanel.SetActive(true);
        if (backButton != null) backButton.gameObject.SetActive(true);

        // 最初の一覧を取る(取っている間はサーバーの行を、その後しばらくは更新ボタンを押せない)
        _ = RefreshWithCooldownAsync();

        // 行が押せるようになる(一覧を取り終わる)まで待つ
        await UniTask.WaitUntil(() => this == null || serverRowButtons.Length == 0 || serverRowButtons[0] == null || serverRowButtons[0].interactable);
        if (this == null) return;

        // ゲームパッド/キーボードで上下移動を始められるように、最初の行を選択状態にしておく。
        // 一度nullにしてから選び直すことで、既に同じものが選ばれていた場合でも
        // 選択イベント(縁の点灯など)が確実に発火するようにしている。
        if (EventSystem.current != null && serverRowButtons.Length > 0 && serverRowButtons[0] != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(serverRowButtons[0].gameObject);
        }
    }

    /// <summary>
    /// Lobbyサービスに問い合わせて、Server 1/2/3それぞれの現在の状態
    /// (誰もいない/何人いるか)を取得し、一覧の表示を更新する。
    /// </summary>
    private async Task RefreshServerListAsync()
    {
        await NetworkBootstrap.Instance.EnsureSignedInAsync();

        NetworkBootstrap.Instance.SetStatus("サーバーを{探|さが}しています...");

        QueryResponse response;
        try
        {
            response = await LobbyService.Instance.QueryLobbiesAsync();
        }
        catch (Exception e)
        {
            NetworkBootstrap.Instance.SetStatus($"サーバー{{一覧|いちらん}}の{{取得|しゅとく}}に{{失敗|しっぱい}}しました: {e.Message}");
            Debug.LogException(e);
            return;
        }

        // 一旦全部「空」に戻してから、見つかったものだけ埋めていく
        for (int i = 0; i < cachedLobbies.Length; i++)
        {
            cachedLobbies[i] = null;
        }

        foreach (Lobby lobby in response.Results)
        {
            int index = Array.IndexOf(ServerNames, lobby.Name);
            if (index >= 0)
            {
                cachedLobbies[index] = lobby;
            }
        }

        for (int i = 0; i < ServerNames.Length; i++)
        {
            Lobby lobby = cachedLobbies[i];
            int playerCount = lobby != null ? lobby.MaxPlayers - lobby.AvailableSlots : 0;
            int maxPlayers = lobby != null ? lobby.MaxPlayers : NetworkBootstrap.Instance.MaxPlayersPerRoom;

            if (serverRowLabels[i] != null)
            {
                // 遊び始めている部屋は、人数の後ろに「ゲームプレイ中」と出す(押しても入れない)
                string playing = lobby != null && NetworkBootstrap.IsLobbyPlaying(lobby) ? "   ゲームプレイ中" : "";
                serverRowLabels[i].text = $"{DisplayNames[i]}   {playerCount} / {maxPlayers}{playing}";
            }
        }

        NetworkBootstrap.Instance.SetStatus("サーバーを{選|えら}んでください。");
    }

    private async void OnServerRowClicked(int index)
    {
        isLeavingServerList = true; // 入ろうとしている間は、更新の待ち時間が終わってもボタンを戻さない
        SetServerRowsInteractable(false);

        try
        {
            // 一覧を開いた時点の情報は古い可能性がある(その間に他の人がホストになっているかも)。
            // 「ホストになるか参加するか」を決める直前に、必ず最新の状態を取り直す。
            await RefreshServerListAsync();

            Lobby target = cachedLobbies[index];
            if (target != null && NetworkBootstrap.IsLobbyPlaying(target))
            {
                // もう遊び始めている部屋には入らない(Lobbyの席も取らない)
                NetworkBootstrap.Instance.SetStatus(PlayingMessage);
                isLeavingServerList = false;
                SetServerRowsInteractable(true);
                return;
            }

            if (target != null)
            {
                await JoinServerAsync(target.Id, DisplayNames[index]);
            }
            else
            {
                await HostServerAsync(index);
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);

            // 途中までLobbyに入っていたら、その席を返す。
            // (返さないと、入れていないのに人数に数えられたままになり、次の人が入れなくなる)
            // Relayにつなぎかけていた場合の切断も、この中でまとめて行われる。
            await NetworkBootstrap.Instance.LeaveSessionAsync();

            // 失敗したあとの、最新の人数を表示し直す
            // ※この中でステータスが「サーバーを選んでください。」に上書きされるので、失敗の文は後で出す
            await RefreshServerListAsync();

            NetworkBootstrap.Instance.SetStatus(ToFailureMessage(e));
            isLeavingServerList = false;
            SetServerRowsInteractable(true);
        }
    }

    private const string FullMessage = "{満員|まんいん}です。ほかのサーバーを{選|えら}んでください。";
    private const string PlayingMessage = "このサーバーはゲーム{中|ちゅう}です。ほかのサーバーを{選|えら}んでください。";

    // 失敗の理由を、参加者に見せる文に直す
    private static string ToFailureMessage(Exception e)
    {
        // Lobbyに断られた = ほぼ同時に押した別の人が先に届いて、席が埋まった
        if (e is LobbyServiceException lobbyError && lobbyError.Reason == LobbyExceptionReason.LobbyFull)
        {
            return FullMessage;
        }

        // ホストの承認で断られた(Lobbyはすり抜けたが、ホストの時点で埋まっていた/遊び始めていた)
        if (e.Message == Connectionapprovalhandler.RoomFullReason) return FullMessage;
        if (e.Message == Connectionapprovalhandler.RoomPlayingReason) return PlayingMessage;

        return $"{{接続|せつぞく}}に{{失敗|しっぱい}}しました: {e.Message}";
    }

    // ============================== ホスト側(その場でホストになる) ==============================

    private async Task HostServerAsync(int index)
    {
        NetworkBootstrap.Instance.SetStatus($"{DisplayNames[index]} を{{起動|きどう}}しています...");

        // まずRelayの部屋だけ確保する(この時点ではまだホストとして起動しない)
        string joinCode = await NetworkBootstrap.Instance.PrepareRelayHostAsync();

        // 作ったRelayの参加コードをLobbyのデータとして保存しておく。
        // Visibility.Member = 「そのLobbyに参加した人にだけ見える」設定。
        // (参加コードを不特定多数に公開する必要は無いため)
        var options = new CreateLobbyOptions
        {
            Data = new Dictionary<string, DataObject>
            {
                { RelayJoinCodeKey, new DataObject(DataObject.VisibilityOptions.Member, joinCode) }
            }
        };

        Lobby lobby = await LobbyService.Instance.CreateLobbyAsync(
            ServerNames[index], NetworkBootstrap.Instance.MaxPlayersPerRoom, options);

        try
        {
            await DecideHostAndStartAsync(index, lobby);
        }
        catch
        {
            // ホストとして始める前に失敗したら、作ったLobbyを消しておく。
            // (残すと、ホストのいない部屋が一覧に出て、他の人がそこに入ろうとして失敗してしまう)
            // ※ホストとして始めた後なら、hostedLobbyId に登録済みなので LeaveSessionAsync が消してくれる
            if (!Unity.Netcode.NetworkManager.Singleton.IsHost)
            {
                try { await LobbyService.Instance.DeleteLobbyAsync(lobby.Id); }
                catch (Exception deleteError) { Debug.LogWarning($"[ServerListUI] 作ったLobbyを消せませんでした: {deleteError.Message}"); }
            }
            throw;
        }
    }

    // 同名のLobbyが他にもできていないか調べて、自分が勝ったらホストとして始める。負けたら勝った方に参加する
    private async Task DecideHostAndStartAsync(int index, Lobby lobby)
    {
        // 同じタイミングで別の人も同じサーバーを選んでいた場合、同名のLobbyが2つできてしまう。
        // 全員が同じ基準(作成時刻が古い方、同時刻ならID順)で勝者を決めれば、
        // 通信の順序に関係なく必ず1つに絞れる。負けた側はホストにならず、勝者に参加する。
        QueryResponse response = await LobbyService.Instance.QueryLobbiesAsync();
        Lobby winner = lobby;
        foreach (Lobby other in response.Results)
        {
            if (other.Name != ServerNames[index]) continue;

            bool otherIsOlder = other.Created < winner.Created
                || (other.Created == winner.Created && string.CompareOrdinal(other.Id, winner.Id) < 0);
            if (otherIsOlder) winner = other;
        }

        if (winner.Id != lobby.Id)
        {
            await LobbyService.Instance.DeleteLobbyAsync(lobby.Id);
            await JoinServerAsync(winner.Id, DisplayNames[index]);
            return;
        }

        // 自分が勝者と確定してから、初めてホストとして起動して待機画面へ進む
        NetworkBootstrap.Instance.StartHostAndEnterWaitingRoom();

        // シーンを跨いで生き続けるNetworkBootstrap側にハートビートを任せる。
        // (このServerListUIは02_PlayerJoinに移ったら消えてしまうため)
        NetworkBootstrap.Instance.RegisterHostedLobby(lobby.Id);
    }

    // ============================== 参加側 ==============================

    private async Task JoinServerAsync(string lobbyId, string displayName)
    {
        NetworkBootstrap.Instance.SetStatus($"{displayName} に{{参加|さんか}}しています...");

        // Lobbyに参加する(これで「参加人数」に自分がカウントされるようになる)
        Lobby lobby = await LobbyService.Instance.JoinLobbyByIdAsync(lobbyId);

        // 抜けるとき(タイトルに戻るとき)にLobbyから自分を外せるよう、IDを覚えておいてもらう
        NetworkBootstrap.Instance.RegisterJoinedLobby(lobby.Id);

        // Lobbyに保存されている参加コードを取り出して、それでRelayに接続する
        if (lobby.Data == null || !lobby.Data.TryGetValue(RelayJoinCodeKey, out DataObject joinCodeData))
        {
            // 例外にして呼び出し元の catch に任せる(そこで Lobby の席を返してから、メッセージを出す)
            throw new Exception("このサーバーには{参加|さんか}コードがありません({内部|ないぶ}エラー)。");
        }

        await NetworkBootstrap.Instance.JoinRelayAsync(joinCodeData.Value);
    }

    // ============================== 一覧の下のボタン ==============================

    // 「更新」: サーバー一覧を取り直す。ゲームが終わったのに「プレイ中」のまま、などを直せる
    private async void OnRefreshButtonClicked()
    {
        await RefreshWithCooldownAsync();

        // ゲームパッド/キーボードで続けて操作できるよう、更新ボタンを選んだままにする
        if (this != null && EventSystem.current != null && refreshButton != null && refreshButton.interactable)
        {
            EventSystem.current.SetSelectedGameObject(refreshButton.gameObject);
        }
    }

    // サーバーに入ろうとしている(またはタイトルに戻ろうとしている)最中か。
    // この間は、更新の待ち時間が終わっても、ボタンを押せるように戻さない
    private bool isLeavingServerList;

    // 一覧を取り直す。押せなくするのは必要なものだけにする:
    //   ・サーバーの行 … 一覧を取っている間だけ(取り終わる前に押すと、問い合わせが重なって断られるため)
    //   ・更新ボタン … 取っている間 + その後の待ち時間(続けて押されて Lobby に断られないように。グレーになる)
    //   ・タイトルに戻る … 通信を使わないので、押せないようにはしない
    private async Task RefreshWithCooldownAsync()
    {
        if (refreshButton != null) refreshButton.interactable = false;
        SetRowsOnlyInteractable(false);
        try
        {
            await RefreshServerListAsync();
            if (this == null) return; // 待っている間にシーンが変わった
            if (!isLeavingServerList) SetRowsOnlyInteractable(true);

            await Task.Delay(TimeSpan.FromSeconds(RefreshCooldownSeconds));
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            if (this != null && !isLeavingServerList) SetRowsOnlyInteractable(true);
        }

        if (this == null) return;
        if (!isLeavingServerList && refreshButton != null) refreshButton.interactable = true;
    }

    // サーバーの行だけを、押せる/押せないにする
    private void SetRowsOnlyInteractable(bool interactable)
    {
        foreach (Button button in serverRowButtons)
        {
            if (button != null) button.interactable = interactable;
        }
    }

    // 「もどる」: タイトルの最初の画面に戻る。
    // ロゴの演出などを最初からやり直すため、タイトルのシーンを読み込み直す(まだどのサーバーにも入っていないので通信は関係ない)
    private async void OnBackButtonClicked()
    {
        isLeavingServerList = true;
        SetServerRowsInteractable(false);
        SceneLoader loader = SceneLoader.Instance;

        // 暗くしてから、NetworkManager(シーンをまたいで残っている)を消す。
        // 消さずにタイトルを読み込み直すと、タイトルに置いてある NetworkManager と2つになってしまう
        // (NetworkSceneTransition の「タイトルに戻る」と同じやり方)
        await loader.FadeOutAsync();
        Unity.Netcode.NetworkManager manager = Unity.Netcode.NetworkManager.Singleton;
        if (manager != null)
        {
            Destroy(manager.gameObject);
            await UniTask.WaitUntil(() => Unity.Netcode.NetworkManager.Singleton == null);
        }

        await loader.LoadSceneAsync(SceneNames.Title, useFade: false);
        await loader.FadeInAsync();
    }

    // サーバーの行と、一覧の下のボタンを、まとめて押せる/押せないにする(通信中に押されないように)
    private void SetServerRowsInteractable(bool interactable)
    {
        foreach (Button button in serverRowButtons)
        {
            if (button != null) button.interactable = interactable;
        }
        if (refreshButton != null) refreshButton.interactable = interactable;
        if (backButton != null) backButton.interactable = interactable;
    }
}
