using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// 説明画面で、ミニゲームの遊んでいる様子の動画をくり返し流す(音なし)。
/// 動画を映す RawImage に付ける。動画は VideoPlayer の Video Clip に設定する。
///
/// 説明画面が出るたびに、最初から再生する。準備ができるまでは何も映さない(後ろの黒い枠だけが見える)。
/// </summary>
[RequireComponent(typeof(RawImage), typeof(VideoPlayer))]
public class GameRuleVideo : MonoBehaviour
{
    private RawImage image;
    private VideoPlayer player;

    private void Awake()
    {
        image = GetComponent<RawImage>();
        player = GetComponent<VideoPlayer>();

        player.playOnAwake = false;
        player.isLooping = true;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.renderMode = VideoRenderMode.APIOnly; // 映像は下の HandlePrepared で RawImage に渡す
        player.prepareCompleted += HandlePrepared;
    }

    private void OnDestroy()
    {
        player.prepareCompleted -= HandlePrepared;
    }

    private void OnEnable()
    {
        image.enabled = false;
        player.Prepare();
    }

    private void OnDisable()
    {
        player.Stop();
    }

    private void HandlePrepared(VideoPlayer source)
    {
        image.texture = source.texture;
        image.enabled = true;
        source.Play();
    }
}
