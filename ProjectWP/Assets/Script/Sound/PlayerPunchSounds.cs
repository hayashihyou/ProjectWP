using UnityEngine;

/// <summary>
/// パンチの音を鳴らす。シーンには何も置かなくてよい(ゲームが始まったら自動で PlayerPunch の知らせを聞く)。
///
///   だれかがパンチを振った  → 振る音(当たらなくても鳴る)
///   だれかがパンチを受けた  → 当たった音
///
/// どちらも PlayerPunch が全員の画面で知らせてくるので、全員の端末で鳴る。
/// パンチはどのシーンでもできるので、音もどのシーンでも鳴る(パンチできない場面では、そもそも知らせが来ない)。
/// 音を変えたいときは SoundLibrary の Player_Punch / Player_PunchHit の音を差し替える。
/// </summary>
public static class PlayerPunchSounds
{
    private const string PunchId = "Player_Punch";
    private const string HitId = "Player_PunchHit";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        // ドメインリロードなしで Play し直したときに二重に登録しないよう、先に外してから登録する
        PlayerPunch.Punched -= HandlePunched;
        PlayerPunch.Punched += HandlePunched;
        PlayerPunch.HitReceived -= HandleHitReceived;
        PlayerPunch.HitReceived += HandleHitReceived;
    }

    private static void HandlePunched(PlayerPunch player)
    {
        SoundManager.Instance.PlaySe(PunchId);
    }

    private static void HandleHitReceived(PlayerPunch player, Vector3 direction)
    {
        SoundManager.Instance.PlaySe(HitId);
    }
}
