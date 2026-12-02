using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// 机の上のめくり式スコアボード1人分。ScoreFlipBoard プレハブの一番上に付ける。
///
/// SetScore(点数) を呼ぶと、2枚のカード(十の位・一の位)の数字が変わる。
/// 表示できるのは -9 〜 99。マイナスのときは十の位のカードに「-」を出す。
/// 範囲外の点数は、表示だけ端の値に丸める(Score には渡した値がそのまま入る)。
///
/// インスペクターの「最初の点数」を変えると、再生しなくても見た目に反映される(確認用)。
///
/// BlowAway() を呼ぶと、板ごと(台・柱・カード全部)風で舞い上がって飛んでいき、見えなくなる。
/// Restore() で元の場所に戻る。呼ぶのは ButsukekkoScoreUI(「風」の出来事と、ゲーム終了のとき)。
/// </summary>
public class ButsukekkoScoreBoard : MonoBehaviour
{
    private const int MinDisplayScore = -9;
    private const int MaxDisplayScore = 99;

    [Header("どのプレイヤーの板か")]
    [Tooltip("枠番号(0 = 1P, 1 = 2P …)。スコアを書き換える側が、どの板を使うか探すときの目印")]
    [SerializeField] private int slotIndex = 0;

    [Header("数字")]
    [Tooltip("十の位のカードの文字")]
    [SerializeField] private TMP_Text tensDigit;

    [Tooltip("一の位のカードの文字")]
    [SerializeField] private TMP_Text onesDigit;

    [Tooltip("最初に表示しておく点数")]
    [SerializeField] private int initialScore = 0;

    [Header("風で飛ばされる")]
    [Tooltip("飛んでいって見えなくなるまでの秒数")]
    [SerializeField] private float blowSeconds = 1.0f;

    [Tooltip("横(画面の右)へ飛ぶ距離(m)")]
    [SerializeField] private float blowDistance = 4f;

    [Tooltip("上へ舞い上がる高さ(m)")]
    [SerializeField] private float blowHeight = 2f;

    [Tooltip("飛びながら回る量(1秒あたりの角度)")]
    [SerializeField] private float blowSpinSpeed = 540f;

    [Tooltip("回るときの中心(板の真ん中あたり。この板からの位置)")]
    [SerializeField] private Vector3 spinCenter = new Vector3(0f, 0.3f, 0f);

    // 飛ばす前の位置と角度(Restore で戻す)
    private Vector3 homeLocalPosition;
    private Quaternion homeLocalRotation;
    private bool isBlown;

    public int SlotIndex => slotIndex;

    /// <summary>今表示している点数(SetScore で渡した値)</summary>
    public int Score { get; private set; }


    private void Awake()
    {
        SetScore(initialScore);

        homeLocalPosition = transform.localPosition;
        homeLocalRotation = transform.localRotation;
    }

    // インスペクターで値を変えたときに、エディター上の見た目にもすぐ反映する
    private void OnValidate()
    {
        ApplyDigits(initialScore);
    }

    /// <summary>点数を変えて、カードの数字を書き換える</summary>
    public void SetScore(int score)
    {
        Score = score;
        ApplyDigits(score);
    }

    /// <summary>
    /// 板ごと風で飛ばす。飛んだ後は見えなくなる。もう飛んでいるときは何もしない
    /// </summary>
    /// <param name="delay">飛び始めるまでの秒数(風が左から順に当たるように見せる)</param>
    public void BlowAway(float delay)
    {
        if (isBlown) { return; }
        isBlown = true;

        // 画面の右へ飛ばす(風が画面の左から吹いてくるので)
        Vector3 right = Vector3.right;
        Camera cam = Camera.main;
        if (cam != null)
        {
            right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
        }

        StartCoroutine(FlyRoutine(delay, right));
    }

    /// <summary>飛ばした板を元の場所に戻して、見えるようにする</summary>
    public void Restore()
    {
        StopAllCoroutines();
        if (!isBlown) { return; }
        isBlown = false;

        gameObject.SetActive(true);
        transform.SetLocalPositionAndRotation(homeLocalPosition, homeLocalRotation);
    }

    private IEnumerator FlyRoutine(float delay, Vector3 right)
    {
        if (delay > 0f) { yield return new WaitForSeconds(delay); }

        Vector3 start = transform.position;
        Quaternion startRotation = transform.rotation;
        // 板の真ん中を中心に回す(足元を中心に回すと、倒れるように見えてしまうため)
        Vector3 center = transform.TransformVector(spinCenter);
        // 回る向きを板ごとに少し変える(同じ動きに見えないように)
        Vector3 spinAxis = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-1f, 1f), -1f).normalized;

        for (float t = 0f; t < blowSeconds; t += Time.deltaTime)
        {
            float k = t / blowSeconds;
            // 横へはだんだん速く(風に押される)、上へは最初に一気に舞い上がる
            Vector3 offset = right * (blowDistance * k * k) + Vector3.up * (blowHeight * Mathf.Sin(k * Mathf.PI * 0.5f));
            Quaternion spin = Quaternion.AngleAxis(blowSpinSpeed * t, spinAxis);
            transform.SetPositionAndRotation(start + offset + center - spin * center, spin * startRotation);
            yield return null;
        }

        // 飛んでいった後は見えなくする(Restore で戻す)
        gameObject.SetActive(false);
    }

    private void ApplyDigits(int score)
    {
        int shown = Mathf.Clamp(score, MinDisplayScore, MaxDisplayScore);

        string tens;
        string ones;
        if (shown < 0)
        {
            // マイナスは「-3」のように、十の位に「-」、一の位に数字を出す
            tens = "-";
            ones = (-shown).ToString();
        }
        else
        {
            // 1桁のときも十の位は「0」を出す(めくり式の板らしく、常に2枚とも数字にする)
            tens = (shown / 10).ToString();
            ones = (shown % 10).ToString();
        }

        if (tensDigit != null) tensDigit.text = tens;
        if (onesDigit != null) onesDigit.text = ones;
    }
}
