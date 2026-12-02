using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// みんなでぶつけっこのボールを、時間に合わせて出す係。
/// MG_Butsukekko の Minigame オブジェクト(ButsukekkoMinigame と同じ所)に付ける。
///
/// 「何秒たったら、どこに、何個(そのうち金の玉は何個)」を waves に並べておく。
///   例: 0秒 → 4個 / 15秒 → 4個 / 25秒 → 4個(うち金1個)
/// 0秒のボールは、カウントダウンより前(ゲームの準備のとき)に出しておく。
/// ボールはサーバーで作って、全員に同期する(NetworkObject.Spawn)。呼ぶのは ButsukekkoMinigame。
/// </summary>
public class ButsukekkoBallSpawner : MonoBehaviour
{
    /// <summary>1回分の「ボールを出す」設定</summary>
    [Serializable]
    public class BallWave
    {
        [Tooltip("プレイが始まってから何秒で出すか。0 = 最初から置いておく")]
        public float time;

        [Tooltip("ボールを出す場所(1か所に1個)")]
        public Transform[] points;

        [Tooltip("このうち何個を金の玉にするか(どれが金になるかはランダム)")]
        public int goldCount;
    }

    [Tooltip("Prefabs/Butsukekko/ButsukekkoBall")]
    [SerializeField] private ButsukekkoBall ballPrefab;

    [Tooltip("時間の早い順に並べる")]
    [SerializeField] private BallWave[] waves = new BallWave[0];

    // 出したボール(ラウンドをやり直すときに消す)
    private readonly List<ButsukekkoBall> spawnedBalls = new List<ButsukekkoBall>();

    // 次に出す waves の番号
    private int nextWave;


    /// <summary>
    /// 出したボールを全部消して、最初(0秒)のボールを出し直す(サーバーのみ)。
    /// ゲームの準備のときと、次のラウンドの前に呼ぶ
    /// </summary>
    public void ServerSpawnFirstBalls()
    {
        if (!IsServer()) { return; }

        ServerDespawnAll();
        nextWave = 0;
        ServerUpdate(0f);
    }

    /// <summary>
    /// プレイ中、毎フレーム呼ぶ(サーバーのみ)。経過時間が来た wave のボールを出す
    /// </summary>
    /// <param name="elapsedTime">プレイが始まってからの秒数</param>
    public void ServerUpdate(float elapsedTime)
    {
        if (!IsServer()) { return; }

        while (nextWave < waves.Length && elapsedTime >= waves[nextWave].time)
        {
            ServerSpawnWave(waves[nextWave]);
            nextWave++;
        }
    }

    private void ServerSpawnWave(BallWave wave)
    {
        if (ballPrefab == null || wave.points == null) { return; }

        // どの場所を金にするか、ランダムに選ぶ
        List<int> goldIndexes = PickRandomIndexes(wave.points.Length, wave.goldCount);

        for (int i = 0; i < wave.points.Length; i++)
        {
            Transform point = wave.points[i];
            if (point == null) { continue; }

            ButsukekkoBall ball = Instantiate(ballPrefab, point.position, point.rotation);
            ball.GetComponent<NetworkObject>().Spawn(true); // シーンが変わったら一緒に消える
            if (goldIndexes.Contains(i)) { ball.ServerSetGold(true); }

            spawnedBalls.Add(ball);
        }

        Debug.Log($"[Butsukekko] ボールを {wave.points.Length} 個出した(金 {goldIndexes.Count} 個)");
    }

    private void ServerDespawnAll()
    {
        foreach (ButsukekkoBall ball in spawnedBalls)
        {
            if (ball != null && ball.IsSpawned) { ball.NetworkObject.Despawn(true); }
        }
        spawnedBalls.Clear();
    }

    // 0〜count-1 の中から、重ならないように pick 個えらぶ
    private static List<int> PickRandomIndexes(int count, int pick)
    {
        List<int> all = new List<int>();
        for (int i = 0; i < count; i++) { all.Add(i); }

        List<int> picked = new List<int>();
        while (picked.Count < pick && all.Count > 0)
        {
            int r = Random.Range(0, all.Count);
            picked.Add(all[r]);
            all.RemoveAt(r);
        }
        return picked;
    }

    private static bool IsServer()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
    }
}
