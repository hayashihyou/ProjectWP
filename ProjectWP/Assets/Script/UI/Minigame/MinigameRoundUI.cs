using UnityEngine;

/// <summary>
/// ミニゲームの「ラウンド○」を出す(ラウンドのあるミニゲームのシーンに1つ置く)。
/// 見た目と動きは RoundAnimationController(SampleScene の RoundText と同じもの)が担当する。
///
/// 出し方は2つ
///   ・Always Visible オフ : 毎ラウンドの開始演出(RoundIntro)で、文字と点を一度だけ再生して消す。
///     文字が出ている時間は、Minigame(MinigameBase)の Round Intro Seconds より短くしておくと「スタート」と重ならない
///   ・Always Visible オン : 1ラウンド目から、ずっと出したままにする(画面の上などに置く)。ラウンドが進むと、大きい点が次へ移る
/// </summary>
public class MinigameRoundUI : MonoBehaviour
{
    [Tooltip("ラウンドの文字と点のアニメーション。Play On Key はオフにしておく")]
    [SerializeField] private RoundAnimationController roundAnimation;

    [Tooltip("オン = 1ラウンドしかないミニゲームでも出す。オフ = 2ラウンド以上のときだけ出す")]
    [SerializeField] private bool showWhenSingleRound = false;

    [Tooltip("オン = 消さずに、ずっと出したままにする。オフ = 毎ラウンドの始めに一度だけ出して消す")]
    [SerializeField] private bool alwaysVisible = false;

    [Tooltip("ずっと出すときに見えるようにする、文字の CanvasGroup(roundText に付いているもの)。点の濃さもこれに合わせて変わる")]
    [ShowIf(nameof(alwaysVisible))]
    [SerializeField] private CanvasGroup roundTextGroup;

    // 点を全ラウンド数に合わせて作ったか
    private bool dotsBuilt;

    private void OnEnable()
    {
        MinigameInfo.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        MinigameInfo.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandlePhaseChanged(MinigamePhase phase, int round)
    {
        if (phase != MinigamePhase.RoundIntro) return;

        int total = MinigameInfo.TotalRounds;
        if (total <= 1 && !showWhenSingleRound) return;

        // 点の数を全ラウンド数に合わせる(作り直しになるので、最初の1回だけ)
        if (!dotsBuilt)
        {
            roundAnimation.SetTotalRounds(total);
            dotsBuilt = true;
        }

        if (alwaysVisible)
        {
            // 文字と点を今のラウンドにして、フェードの動きは使わずにそのまま見せる
            roundAnimation.SetRound(round);
            if (roundTextGroup != null)
            {
                roundTextGroup.alpha = 1f;
                roundTextGroup.transform.localScale = Vector3.one;
            }
            return;
        }

        roundAnimation.Play(round);
    }
}
