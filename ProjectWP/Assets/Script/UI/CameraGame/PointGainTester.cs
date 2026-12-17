using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// PointGainGroup 用のテスター（テスト専用）。PointGainGroup 自体は変更しない。
///
/// キーを押すたびに、
///   1. 前の演出（出ている数字・合計ポイント）をリセット
///   2. 4つの数字（PointGainAnimation）を、中心から ±range の範囲にランダムに置く
///   3. 中心に近い順に 3 → 2 → 1 → 0 点にする
///   4. 数字が重なって見えにくいときは、上下にずらす
///   5. 各位置で再生（0 点は再生しない）
///
/// 使い方：PointGainGroup と同じオブジェクトに付ける（別のオブジェクトなら Group 欄に指定）。
/// ※ テスト中は PointGainGroup の Mode を Game にしておくこと（Group 側のテストキーと二重に動かないように）。
/// ※ 数字（PointGainAnimation）は同じ親（同じ Canvas の座標系）の下に置く。
/// </summary>
public class PointGainTester : MonoBehaviour
{
    [Header("対象")]
    [Tooltip("プレイヤー1〜4 の PointGainAnimation を持っている PointGainGroup。未設定なら、このオブジェクトから探す")]
    public PointGainGroup group;

    [Header("再生キー")]
    [Tooltip("このキーを押すとリセットして再生（プルダウンで選択）")]
    public KeyCode testKey = KeyCode.Space;

    [Header("ランダム配置・点数")]
    [Tooltip("「中心」にする RectTransform。未設定なら親の原点（0, 0）を中心にする")]
    public RectTransform center;
    [Tooltip("中心から、X・Y それぞれ ±この値（px）の範囲に数字を置く")]
    public float range = 100f;
    [Tooltip("中心に近い順に出す点数（1番近い → 一番遠い）。0 の人は再生しない")]
    public int[] rankPoints = new int[] { 3, 2, 1, 0 };
    [Tooltip("ON：キーを押すたびに合計ポイントも 0 に戻す（毎回、加算の動きを確認できる）\nOFF：合計が積み上がっていく")]
    public bool resetTotalOnPlay = true;

    [Header("重なったときのずらし")]
    [Tooltip("ON：数字どうしが重なっているとき、下の量だけずらして見えるようにする")]
    public bool avoidOverlap = true;
    [Tooltip("横方向：これより近いと「重なっている」とみなす距離（px）。数字の横幅くらい")]
    public float overlapWidth = 150f;
    [Tooltip("縦方向：これより近いと「重なっている」とみなす距離（px）。数字の高さくらい")]
    public float overlapHeight = 110f;
    [Tooltip("重なったとき、上下にずらす量（px）。0 なら上下にはずらさない。\n中心に遠いほうの数字が、近いほうから離れる向き（上にいるなら上、下にいるなら下）に動く")]
    public float shiftY = 60f;
    [Tooltip("重なったとき、左右にずらす量（px）。0 なら左右にはずらさない。\n中心に遠いほうの数字が、近いほうから離れる向き（右にいるなら右、左にいるなら左）に動く")]
    public float shiftX = 0f;
    [Tooltip("ずらしても、まだ重なっているとき、ずらしを繰り返す回数の上限。\n例：10 なら、最大10回までずらし、それでも重なっていたらそこで止める。\n1 にすると、1回ずらすだけで、見直しはしない")]
    public int overlapMaxTries = 10;

    private void Awake()
    {
        if (group == null) group = GetComponent<PointGainGroup>();

        // テスター側でキーを受け付けるので、個別の再生キーは無効にする
        if (group != null)
            foreach (var p in group.players)
                if (p != null) p.keyHandledByGroup = true;
    }

    private void Update()
    {
        if (IsTestKeyPressed()) PlayTest();
    }

    private bool IsTestKeyPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(testKey);
#elif ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        string name = testKey.ToString()
            .Replace("Alpha", "Digit")
            .Replace("Return", "Enter")
            .Replace("Keypad", "Numpad");
        if (Enum.TryParse(name, out Key key))
        {
            var control = Keyboard.current[key];
            return control != null && control.wasPressedThisFrame;
        }
        return false;
#else
        return false;
#endif
    }

    /// <summary>リセット → ランダム配置 → 中心に近い順に点数 → 重なり回避 → 再生</summary>
    [ContextMenu("Play Test")]
    public void PlayTest()
    {
        if (group == null || group.players == null)
        {
            Debug.LogWarning("[PointGainTester] PointGainGroup が見つかりません。", this);
            return;
        }

        var players = group.players;
        int count = players.Length;

        // 1) 前の演出をすべてリセット
        foreach (var p in players)
        {
            if (p == null) continue;
            if (resetTotalOnPlay) p.ResetTotal(0);
            else p.StopAndClear();
        }

        // 2) 中心から ±range のランダムな位置に置く
        Vector2 centerPos = center != null ? center.anchoredPosition : Vector2.zero;
        var positions = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            positions[i] = centerPos + new Vector2(
                UnityEngine.Random.Range(-range, range),
                UnityEngine.Random.Range(-range, range));
        }

        // 3) 中心に近い順に点数を決める（ずらす前の位置で決める）
        var order = GetRankOrder(positions, centerPos);
        var values = new int[count];
        for (int rank = 0; rank < count; rank++)
            values[order[rank]] = rank < rankPoints.Length ? rankPoints[rank] : 0;

        // 4) 重なるときは上下にずらす（点数の順位は変えない）
        if (avoidOverlap) SeparateOverlaps(positions, order);

        // 5) 各位置で再生（0 点は出さない）
        for (int i = 0; i < count; i++)
        {
            var p = players[i];
            if (p == null || values[i] == 0) continue;

            // テストでは、キャラ追従ではなくランダムな位置に出したいので、一時的に外す
            Transform savedTarget = p.characterTarget;
            p.characterTarget = null;

            ((RectTransform)p.transform).anchoredPosition = positions[i];
            p.Play(values[i]);

            p.characterTarget = savedTarget;
        }
    }

    /// <summary>中心に近い順（近い → 遠い）のプレイヤー番号の並び</summary>
    private static List<int> GetRankOrder(Vector2[] positions, Vector2 centerPos)
    {
        var order = new List<int>(positions.Length);
        for (int i = 0; i < positions.Length; i++) order.Add(i);
        order.Sort((a, b) =>
            (positions[a] - centerPos).sqrMagnitude.CompareTo((positions[b] - centerPos).sqrMagnitude));
        return order;
    }

    /// <summary>
    /// 近い順に1つずつ置いていき、すでに置いたものと重なるときは、離れる向きにずらす。
    /// 近いほうは動かさず、遠いほうをずらす。
    /// ずらしても重なっているときは、重なりがなくなるまで繰り返す（最大 overlapMaxTries 回）。
    /// ずらす量は shiftY（上下）と shiftX（左右）。0 の方向にはずらさない。
    /// </summary>
    private void SeparateOverlaps(Vector2[] positions, List<int> order)
    {
        if (shiftX <= 0f && shiftY <= 0f) return; // どちらも 0 ならずらさない

        for (int k = 1; k < order.Count; k++)
        {
            int idx = order[k];

            for (int tries = 0; tries < overlapMaxTries; tries++)
            {
                // すでに置いたもののうち、いま重なっている相手を1つ探す
                int hit = -1;
                for (int j = 0; j < k; j++)
                {
                    Vector2 d = positions[idx] - positions[order[j]];
                    if (Mathf.Abs(d.x) < overlapWidth && Mathf.Abs(d.y) < overlapHeight)
                    {
                        hit = order[j];
                        break;
                    }
                }
                if (hit < 0) break; // もう重なっていない

                // その相手から離れる向きにずらす（上にいるなら上へ、下にいるなら下へ。左右も同じ）。
                // ぴったり同じ位置のときは 上・右
                Vector2 diff = positions[idx] - positions[hit];
                float dirY = diff.y >= 0f ? 1f : -1f;
                float dirX = diff.x >= 0f ? 1f : -1f;

                if (shiftY > 0f) positions[idx].y += dirY * shiftY;
                if (shiftX > 0f) positions[idx].x += dirX * shiftX;
            }
        }
    }
}