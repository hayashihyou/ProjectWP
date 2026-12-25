using System;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

/// <summary>
/// 「インターネット越しにPC同士を繋げる」ところだけを担当するクラス。
///
/// 全体の流れ:
///   1. 起動時に Unity Gaming Services にサインインする(匿名サインイン。アカウント登録は不要)
///   2. ホスト役のPC: Unity Relay に部屋(Allocation)を作ってもらい、
///      その部屋に対応する「参加コード」を発行してもらう → Netcodeのホストとして起動
///   3. 参加側のPC: 参加コードを使って同じ部屋(Relay)に入り、Netcodeのクライアントとして接続する
///
/// 注意: これは「PCとPCがネットワーク的に繋がる」ところまでの責務。
/// - 「どのサーバー(部屋)を選ぶか」というUI/一覧表示は ServerListUI が担当する
///   (ServerListUIがLobbyサービスを使って部屋を探し/作り、参加コードのやり取りだけ
///    このクラスに任せる、という役割分担)
/// - 繋がった後の、キャラクターの生成は ClientSessionHandler、
///   「誰がどのキャラクターを操作するか」は PlayerOwnerControl が別途担当する
/// 役割をあえて分けることで、後から機能を足しても混ざって複雑にならないようにしている。
/// </summary>
public class NetworkBootstrap : MonoBehaviour
{
    // GameSessionStateなどと同じく、他のスクリプトから簡単に参照できるようにしておく
    public static NetworkBootstrap Instance { get; private set; }

    [Tooltip("進行状況・エラーメッセージを表示するテキスト")]
    [SerializeField] private TextMeshProUGUI statusText;

    [Header("Relay設定")]
    [Tooltip("ホスト自身を除く、Relayの部屋に入れる最大人数。ここが実質の「1部屋あたりの人数上限-1」になる")]
    [SerializeField] private int maxConnections = 3;

    // Relayサーバーの場所。asia-northeast1 = 東京。
    private const string RelayRegion = "asia-northeast1";

    // 1部屋あたりの人数上限(ホスト込み)。ServerListUI側でLobbyのmaxPlayersに使う。
    public int MaxPlayersPerRoom => maxConnections + 1;

    // 実行中(または完了済み)のサインイン処理。
    // 同時に何度呼ばれても、全員が同じこの処理の完了を待つようにする(2重サインインも防げる)。
    private Task signInTask;

    // 自分がホストとして作ったLobbyのID。ハートビート(生存通知)を送り続けるために使う。
    // ホストでなければnullのまま。
    private string hostedLobbyId;
    private bool heartbeatRunning;

    // 参加者として入ったLobbyのID。抜けるときに、Lobbyの参加人数から自分を外すために使う。
    // (外さないと、サーバー一覧の「X/4」に抜けた人が数えられたまま残ってしまう)
    private string joinedLobbyId;

    // Lobbyは一定時間(既定30秒)ハートビートが無いと自動的に消えてしまう。
    // それより短い間隔で送り続ける。
    private const float HeartbeatIntervalSeconds = 15f;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        heartbeatRunning = false;

        // タイトルに戻るときはNetworkManagerごと(=このコンポーネントも)作り直すので、
        // 古い自分を指したままにならないようにする
        if (Instance == this) Instance = null;
    }

    private async void Start()
    {
        // ゲーム起動直後にサインインを済ませておく(あとで待たされないように)
        await EnsureSignedInAsync();
    }

    /// <summary>
    /// Unity Gaming Servicesの初期化 + 匿名サインインを行う。
    /// すでにサインイン済みなら何もしない。
    ///
    /// サインイン中にもう一度呼ばれた場合は、すぐに戻らず、実行中のサインインが終わるまで待つ。
    /// (すぐに戻ってしまうと、まだサインインしていないままLobbyに問い合わせてしまい、
    ///  「401 Unauthorized」(ログインしていない)のエラーになる。
    ///  起動直後にすぐサーバー一覧を開いたときに起きていた)
    /// </summary>
    public Task EnsureSignedInAsync()
    {
        // まだ一度も始めていない、または前回失敗した場合だけ、新しくサインインを始める。
        // (失敗したままにすると、二度とサインインし直せなくなるため)
        if (signInTask == null || signInTask.IsFaulted || signInTask.IsCanceled)
        {
            signInTask = SignInAsync();
        }

        return signInTask;
    }

    private async Task SignInAsync()
    {
        SetStatus("サインイン{中|ちゅう}...");

        // UnityServices自体がまだ初期化されていなければ初期化する。
        // 注意: AuthenticationService.Instance は、UnityServicesの初期化が
        // 完了する前にアクセスすると例外を投げる。なので必ずこちらを先に済ませる。
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var options = new InitializationOptions();

            // プロフィールを指定すると、ログイン情報の保存場所がプロフィールごとに分かれ、
            // 別のプレイヤーとしてログインされる(PlayerIdが変わる)。
            string profile = GetAuthenticationProfile();
            if (profile != null)
            {
                options.SetProfile(profile);
                Debug.Log($"[NetworkBootstrap] Authenticationのプロフィール: {profile}");
            }

            await UnityServices.InitializeAsync(options);
        }

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            // 匿名サインイン。同じ端末なら次回起動時も同じIDでサインインされる。
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        // サインイン完了は画面には表示しない(タイトル画面が煩雑になるため)。
        // ログにだけ残しておく。
        Debug.Log($"[NetworkBootstrap] Signed in. PlayerId: {AuthenticationService.Instance.PlayerId}");
    }

    /// <summary>
    /// Multiplayer Play Modeで、ウィンドウごとに使うプロフィール名を返す。
    ///
    /// 匿名ログインのIDは、PCに保存された前回のログイン情報から決まる。
    /// Multiplayer Play Modeのウィンドウは全員同じPCの同じ保存場所を見るので、
    /// 何もしないと全員が同じPlayerIdになり、Lobbyから同じ1人に見えてしまう
    /// (人数表示がずれる、回数制限の429エラーが出る、など)。
    ///
    ///   メインエディタ     → "Player1"
    ///   追加のエディタ     → Play Mode Scenarioで付けたタグ("Player2"〜"Player4")
    ///   ビルドしたゲーム   → null(プロフィールを分けない。今まで通り)
    /// </summary>
    private static string GetAuthenticationProfile()
    {
#if UNITY_EDITOR
        if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor)
        {
            return "Player1";
        }

        // 追加のエディタは、タグのうち "Player" で始まるものをプロフィール名に使う
        foreach (string tag in Unity.Multiplayer.PlayMode.CurrentPlayer.Tags)
        {
            if (tag.StartsWith("Player")) return tag;
        }

        Debug.LogWarning("[NetworkBootstrap] 追加のエディタに \"Player2\"〜\"Player4\" のタグが付いていません。" +
            "Play Mode Scenarioでタグを付けないと、メインエディタと同じPlayerIdになります。");
#endif
        return null;
    }

    // ============================== ホスト側 ==============================

    /// <summary>
    /// Relayに部屋を確保する(まだホストとしては起動しない)。
    /// 成功したら、他の人に共有するための「参加コード」を返す。
    /// (このコードはServerListUIがLobbyのデータとして保存し、
    ///  参加者がコードを手入力しなくても自動で使えるようにする)
    /// </summary>
    public async Task<string> PrepareRelayHostAsync()
    {
        await EnsureSignedInAsync();

        SetStatus("{部屋|へや}を{作成中|さくせいちゅう}...");

        // Relayサーバー上に部屋を確保してもらう。
        // maxConnectionsは「自分以外」が入れる最大人数。
        // 場所(リージョン)は東京に決め打ちしている(遊ぶのは日本国内の想定)。
        // 指定しないと、Relayが「一番近いサーバー」を測る処理(QosJob)を裏のスレッドで動かし、
        // そのログがMultiplayer Play Modeの追加のエディタで
        // "GetBool can only be called from the main thread" のエラーになってしまう。
        // 指定すれば測る処理自体が動かないので、ホストの開始も少し速くなる。
        Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxConnections, RelayRegion);

        // 他の人に伝えるための短い参加コードを発行してもらう
        string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

        // NetworkManagerが使う通信部品(UnityTransport)に、
        // 「直接IP接続」ではなく「Relay経由で通信する」ための情報を教える
        UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));

        return joinCode;
    }

    /// <summary>
    /// PrepareRelayHostAsyncで準備した内容でホストとして起動し、待機画面へ進む。
    /// 「本当に自分がホストになってよいか」をLobby側で確認し終えてから呼ぶこと
    /// (先に起動してしまうと、同時に押した相手とホストが二重になる)。
    /// </summary>
    public void StartHostAndEnterWaitingRoom()
    {
        // Netcodeのホストとして起動。この端末がサーバー役も兼ねる。
        NetworkManager.Singleton.StartHost();

        // ホスト(サーバー)側からシーンを切り替える。
        // NetworkConfig.EnableSceneManagement が有効なので、この後に参加してくる
        // クライアントにも自動で同じシーンが適用される(クライアント側で個別に
        // シーンを読み込む処理は不要)。
        // 参加コードを手入力していた頃はホストが「コードが見える画面」に
        // 留まる必要があったが、Lobby一覧からの自動参加に変えたので、
        // 今はもうその必要が無い。ホストになったら即座に待機画面へ進む。
        // 接続後の遷移は、全員の画面でフェードをそろえるために NetworkSceneTransition を通す。
        // (この時点ではホスト1人なので、実際にはホスト自身のフェードだけが動く)
        // 遷移の完了は待たなくてよいので、Forget()で投げっぱなしにする。
        NetworkSceneTransition.Instance.LoadSceneForAllAsync(SceneNames.PlayerJoin).Forget();

        SetStatus("ホストとして{開始|かいし}しました。");
    }

    // ============================== 参加側 ==============================

    /// <summary>
    /// 参加コードを使ってRelayの部屋に入り、Netcodeのクライアントとして接続する。
    ///
    /// 満員などでホスト側のConnectionApprovalCallbackに拒否された場合、Netcodeは
    /// 例外を投げてくれず、代わりに(接続できないまま)切断イベントが来るだけなので、
    /// ここで接続完了/切断のどちらが先に起きるかを見張って、拒否されたときは
    /// 自前で例外に変換している。そうすることで、呼び出し元(ServerListUI)の
    /// 既存のtry/catchがそのまま使え、「接続に失敗しました: 満員です」のように
    /// 拒否理由が参加者の画面にも表示されるようになる。
    /// </summary>
    public async Task JoinRelayAsync(string joinCode)
    {
        await EnsureSignedInAsync();

        SetStatus("{部屋|へや}に{参加中|さんかちゅう}...");

        // 参加コードから、ホストが作った部屋の情報をRelayサーバーに教えてもらう
        JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(joinCode);

        UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        transport.SetRelayServerData(AllocationUtils.ToRelayServerData(joinAllocation, "dtls"));

        var connectionResult = new TaskCompletionSource<bool>();
        void OnConnected(ulong clientId) => connectionResult.TrySetResult(true);
        void OnDisconnected(ulong clientId) => connectionResult.TrySetResult(false);

        NetworkManager.Singleton.OnClientConnectedCallback += OnConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnDisconnected;

        // 接続するときに、自分のLobbyでのプレイヤーIDをホストに渡しておく。
        // (アプリが落ちるなどして自分でLobbyから抜けられなかったとき、ホストが代わりに外せるように)
        NetworkManager.Singleton.NetworkConfig.ConnectionData =
            System.Text.Encoding.UTF8.GetBytes(AuthenticationService.Instance.PlayerId);

        try
        {
            // Netcodeのクライアントとして接続を開始する
            NetworkManager.Singleton.StartClient();

            SetStatus("{接続中|せつぞくちゅう}...");

            bool connected = await connectionResult.Task;
            if (!connected)
            {
                string reason = string.IsNullOrEmpty(NetworkManager.Singleton.DisconnectReason)
                    ? "{接続|せつぞく}できませんでした。"
                    : NetworkManager.Singleton.DisconnectReason;
                throw new Exception(reason);
            }
        }
        finally
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnDisconnected;
        }
    }

    /// <summary>
    /// このマシンがホストとして作ったLobbyのIDを登録し、生存通知(ハートビート)を
    /// 送り続ける。NetworkManager(=このコンポーネント)はシーンをまたいで生き続ける
    /// (DontDestroyOnLoadされる)ので、02_PlayerJoinに移った後もLobbyが消えずに残り、
    /// 3人目・4人目がサーバー一覧から見つけて参加できる状態を保てる。
    /// </summary>
    public void RegisterHostedLobby(string lobbyId)
    {
        hostedLobbyId = lobbyId;
        StartHeartbeat();
    }

    private async void StartHeartbeat()
    {
        if (heartbeatRunning) return;
        heartbeatRunning = true;

        while (heartbeatRunning && hostedLobbyId != null)
        {
            await Task.Delay(TimeSpan.FromSeconds(HeartbeatIntervalSeconds));
            if (!heartbeatRunning || hostedLobbyId == null) break;

            try
            {
                await Unity.Services.Lobbies.LobbyService.Instance.SendHeartbeatPingAsync(hostedLobbyId);
            }
            catch (Exception e)
            {
                // ハートビート1回の失敗くらいでは進行を止めない(ログだけ残す)
                Debug.LogWarning($"[NetworkBootstrap] Lobby heartbeat failed: {e.Message}");
            }
        }
    }

    /// <summary>
    /// 参加者として入ったLobbyのIDを覚えておく(ServerListUIがLobbyに参加した直後に呼ぶ)。
    /// </summary>
    public void RegisterJoinedLobby(string lobbyId)
    {
        joinedLobbyId = lobbyId;
    }

    // ============================== 部屋の状態(ホスト側) ==============================

    // Lobbyのデータに「遊び始めたかどうか」を書くときのキー名と値
    private const string RoomStateKey = "roomState";
    private const string RoomStatePlaying = "playing";
    private const string RoomStateWaiting = "waiting";

    /// <summary>
    /// 遊び始めたかどうか(ホスト側)。true の間は、新しい人の参加を断る。
    /// </summary>
    public bool IsRoomPlaying { get; private set; }

    /// <summary>
    /// サーバー一覧で見たLobbyが、もう遊び始めているかどうか。
    /// </summary>
    public static bool IsLobbyPlaying(Unity.Services.Lobbies.Models.Lobby lobby)
    {
        return lobby.Data != null
            && lobby.Data.TryGetValue(RoomStateKey, out var state)
            && state.Value == RoomStatePlaying;
    }

    /// <summary>
    /// 参加を締め切った/また募集し始めたことを、Lobbyにも書いて一覧から分かるようにする(ホストだけ)。
    /// 待機所の「人数確定」「人数を選び直す」(CpuSetupState)と、シーンを移るとき(NetworkSceneTransition)に呼ぶ。
    /// </summary>
    public void SetRoomPlaying(bool playing)
    {
        if (IsRoomPlaying == playing) return;
        IsRoomPlaying = playing;

        WriteRoomStateToLobbyAsync();
    }

    // Lobbyに書くのに失敗したとき、もう一度試すまでの秒数と、続けて失敗したら諦める回数
    private const float RoomStateRetrySeconds = 1.5f;
    private const int RoomStateMaxFailures = 5;

    private bool isWritingRoomState;

    // 今の IsRoomPlaying を Lobby に書く。書いている間にまた切り替わったら、最後の状態になるまで書き直す。
    // (同時に2つ送ると、届く順番が入れ替わって、一覧の表示が実際と逆のまま残ることがあるため)
    private async void WriteRoomStateToLobbyAsync()
    {
        if (isWritingRoomState) return;
        isWritingRoomState = true;

        int failures = 0;
        bool written = false;
        bool writtenState = false;

        // ホストとしてLobbyを作っていない(ミニゲームのシーンから直接始めた等)・もう抜けたなら、Lobbyには書かない
        while (hostedLobbyId != null && (!written || writtenState != IsRoomPlaying))
        {
            bool playing = IsRoomPlaying;
            var options = new Unity.Services.Lobbies.UpdateLobbyOptions
            {
                // Public = Lobbyに入っていない人(サーバー一覧を見ている人)にも見える
                // ※指定したキーだけが書き換わる(参加コードなど、他のデータは消えない)
                Data = new System.Collections.Generic.Dictionary<string, Unity.Services.Lobbies.Models.DataObject>
                {
                    {
                        RoomStateKey,
                        new Unity.Services.Lobbies.Models.DataObject(
                            Unity.Services.Lobbies.Models.DataObject.VisibilityOptions.Public,
                            playing ? RoomStatePlaying : RoomStateWaiting)
                    }
                }
            };

            try
            {
                await Unity.Services.Lobbies.LobbyService.Instance.UpdateLobbyAsync(hostedLobbyId, options);
                written = true;
                writtenState = playing;
                failures = 0;
            }
            catch (Exception e)
            {
                // 書けなくても、ホストの承認で断るので進行は止めない(ログだけ残す)
                Debug.LogWarning($"[NetworkBootstrap] Lobbyに部屋の状態を書けませんでした: {e.Message}");

                failures++;
                if (failures >= RoomStateMaxFailures) break;
                await Task.Delay(TimeSpan.FromSeconds(RoomStateRetrySeconds));
            }
        }

        isWritingRoomState = false;
    }

    /// <summary>
    /// 切断された参加者を、ホストが作ったLobbyから外す(ホストだけ)。
    /// 参加者が自分で抜けられなかったとき(アプリが落ちた、回線が切れた等)に、席が残らないようにする。
    /// </summary>
    public async void RemovePlayerFromHostedLobby(string lobbyPlayerId)
    {
        if (hostedLobbyId == null || string.IsNullOrEmpty(lobbyPlayerId)) return;

        try
        {
            await Unity.Services.Lobbies.LobbyService.Instance.RemovePlayerAsync(hostedLobbyId, lobbyPlayerId);
        }
        catch (Unity.Services.Lobbies.LobbyServiceException e)
            when (e.Reason == Unity.Services.Lobbies.LobbyExceptionReason.PlayerNotFound)
        {
            // 本人が先に自分で抜けていた(普通に「タイトルに戻る」で抜けたとき)。何もしなくてよい
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NetworkBootstrap] 切断した人をLobbyから外せませんでした: {e.Message}");
        }
    }

    // ============================== 抜ける ==============================

    /// <summary>
    /// 今の部屋から抜ける。Lobbyの後始末をしてから、ネットワークを切断(Shutdown)する。
    ///   ホスト  : Lobbyを削除する(サーバー一覧から消え、新しい人が入ってこなくなる)。
    ///            切断すると、参加者も全員切断される(=部屋の解散)。
    ///   参加者  : Lobbyから自分だけを外す(サーバー一覧の人数が1人減る)。
    /// Lobbyの後始末に失敗しても(通信エラー、ホストが先にLobbyを消していた等)、切断は必ず行う。
    /// 切断しないまま01_Titleに戻ると、次にサーバーを選んだときに「既に動いている」状態のまま
    /// もう一度ホストやクライアントを始めようとしてしまう。
    /// </summary>
    public async Task LeaveSessionAsync()
    {
        // ハートビートを止める(削除したLobbyに送り続けないように)
        heartbeatRunning = false;

        string lobbyToDelete = hostedLobbyId;
        string lobbyToLeave = joinedLobbyId;
        hostedLobbyId = null;
        joinedLobbyId = null;

        try
        {
            if (lobbyToDelete != null)
            {
                await Unity.Services.Lobbies.LobbyService.Instance.DeleteLobbyAsync(lobbyToDelete);
            }
            else if (lobbyToLeave != null)
            {
                await Unity.Services.Lobbies.LobbyService.Instance.RemovePlayerAsync(
                    lobbyToLeave, AuthenticationService.Instance.PlayerId);
            }
        }
        catch (Exception e)
        {
            // ホストが先に解散してLobbyが消えていた場合などに起きる。切断は続けて行う。
            Debug.LogWarning($"[NetworkBootstrap] Lobbyの後始末に失敗しました(切断は続けます): {e.Message}");
        }

        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsListening)
        {
            networkManager.Shutdown();
        }
    }

    public void SetStatus(string message)
    {
        Debug.Log($"[NetworkBootstrap] {RubyText.Strip(message)}");
        if (statusText != null) statusText.SetRubyText(message);
    }
}
