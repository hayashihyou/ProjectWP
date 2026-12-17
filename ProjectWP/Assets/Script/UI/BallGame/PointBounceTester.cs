using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>テスターの動作モード</summary>
public enum BounceTesterMode
{
    Test,   // テスト用：キーを押すと、テキストをランダムに置いて、中心に近い順に 3,2,1,0 点で再生する
    Game    // ゲーム用：ゲームのスクリプトから PlayAll(点数の配列) を呼んで再生する
}

/// <summary>
/// 4人分の PointBounceAnimation をまとめて再生するコンポーネント。
///
/// 【テスト用】キーを押すたびに、
///   1. 前の演出（獲得ポイント・合計への加算・合計の数字）をすべてリセット
///   2. 4つのテキストを、中心から ±範囲 のランダムな位置に置く
///   3. 中心に近い順に 3 → 2 → 1 → 0 点にする
///   4. 各テキストの位置で PointBounceAnimation を再生（0 点は再生しない）
///
/// 【ゲーム用】ゲームのスクリプトから PlayAll(new int[]{3,2,1,0}) を呼ぶ。
///
/// ※ テキスト・PointBounceAnimation は、同じ親（同じ Canvas の座標系）の下に置いてください。
/// </summary>
public class PointBounceTester : MonoBehaviour
{
    [Header("モード")]
    [Tooltip("Test = キーでランダム配置して再生\nGame = ゲームのスクリプトから PlayAll() を呼んで再生")]
    public BounceTesterMode mode = BounceTesterMode.Test;

    [Header("プレイヤー")]
    [Tooltip("プレイヤー1〜4 の PointBounceAnimation（合計ポイントと同じ順番で）")]
    public PointBounceAnimation[] animations = new PointBounceAnimation[4];

    [Tooltip("0 点のプレイヤーは演出を出さない")]
    public bool skipZero = true;

    [Header("テスト用")]
    [Tooltip("このキーを押すとリセットして再生（プルダウンで選択）")]
    public KeyCode testKey = KeyCode.Space;
    [Tooltip("ランダムに置くテキスト（プレイヤー1〜4 の順）。PointBounceAnimation と同じ親の下に置く")]
    public RectTransform[] testTexts = new RectTransform[4];
    [Tooltip("「中心」にする RectTransform。未設定なら親の原点（0, 0）を中心にする")]
    public RectTransform center;
    [Tooltip("中心から、X・Y それぞれ ±この値（px）の範囲にテキストを置く")]
    public float range = 50f;
    [Tooltip("中心に近い順に出す点数（1番近い → 一番遠い）")]
    public int[] rankPoints = new int[] { 3, 2, 1, 0 };
    [Tooltip("PointBounceAnimation を、テキストの位置からどれだけずらして出すか（px）。頭の上に出したいときは Y をプラスにする")]
    public Vector2 animationOffset = Vector2.zero;
    [Tooltip("ON：キーを押すたびに合計ポイントも 0 に戻す（毎回、加算の動きを確認できる）\nOFF：合計が積み上がっていく")]
    public bool resetTotalOnPlay = true;

    private void Awake()
    {
        // 登録したアニメーションは、個別の再生キーを無効にする（二重に再生されないように）
        foreach (var a in animations)
            if (a != null) a.keyHandledExternally = true;
    }

    private void Update()
    {
        if (mode == BounceTesterMode.Test && IsTestKeyPressed())
            PlayTest();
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

    // ───────────────────────── テスト用 ─────────────────────────

    /// <summary>リセット → ランダム配置 → 中心に近い順に点数を決めて再生</summary>
    [ContextMenu("Play Test")]
    public void PlayTest()
    {
        // 1) 前の演出をすべてリセット
        ResetAll();

        // 2) テキストを中心から ±range のランダムな位置に置く
        Vector2 centerPos = center != null ? center.anchoredPosition : Vector2.zero;
        int count = Mathf.Min(testTexts.Length, animations.Length);
        var positions = new Vector2[count];

        for (int i = 0; i < count; i++)
        {
            positions[i] = centerPos + new Vector2(
                UnityEngine.Random.Range(-range, range),
                UnityEngine.Random.Range(-range, range));

            if (testTexts[i] != null) testTexts[i].anchoredPosition = positions[i];
        }

        // 3) 中心に近い順に点数を決める
        int[] values = CalcRankPoints(positions, centerPos, rankPoints);

        // 4) 各テキストの位置で再生（0 点は出さない）
        for (int i = 0; i < count; i++)
        {
            var a = animations[i];
            if (a == null) continue;
            if (skipZero && values[i] == 0) continue;

            var rt = (RectTransform)a.transform;
            rt.anchoredPosition = positions[i] + animationOffset;
            a.Play(values[i]);
        }
    }

    /// <summary>演出・合計ポイントをすべてリセットする</summary>
    [ContextMenu("Reset All")]
    public void ResetAll()
    {
        foreach (var a in animations)
        {
            if (a == null) continue;
            if (resetTotalOnPlay) a.ResetTotal(0);
            else a.StopAndClear();
        }
    }

    // ───────────────────────── ゲーム用 ─────────────────────────

    /// <summary>
    /// 獲得ポイントを配列で渡して全員を再生。例: PlayAll(new int[]{3, 2, 1, 0})
    /// （ゲーム用ではこれを呼ぶ）
    /// </summary>
    public void PlayAll(int[] values)
    {
        for (int i = 0; i < animations.Length && i < values.Length; i++)
        {
            if (animations[i] == null) continue;
            if (skipZero && values[i] == 0) continue;
            animations[i].Play(values[i]);
        }
    }

    /// <summary>
    /// 各プレイヤーの位置と中心を渡すと、中心に近い順に rankPoints（3,2,1,0）を割り当てて返す。
    /// 戻り値の i 番目が、positions の i 番目のプレイヤーの点数。
    /// ゲーム用で「中心に近いほど高得点」を計算したいときに、PlayAll と組み合わせて使う。
    /// </summary>
    public static int[] CalcRankPoints(Vector2[] positions, Vector2 centerPos, int[] pointsByRank)
    {
        int n = positions.Length;
        var order = new List<int>(n);
        for (int i = 0; i < n; i++) order.Add(i);

        // 中心に近い順に並べ替える
        order.Sort((a, b) =>
            (positions[a] - centerPos).sqrMagnitude.CompareTo((positions[b] - centerPos).sqrMagnitude));

        var result = new int[n];
        for (int rank = 0; rank < n; rank++)
        {
            int player = order[rank];
            result[player] = rank < pointsByRank.Length ? pointsByRank[rank] : 0;
        }
        return result;
    }
}

#if UNITY_EDITOR
/// <summary>
/// モードに応じて表示を切り替える（同じファイル内なので Editor フォルダは不要）。
///   Test: テスト用の項目（再生キー・テキスト・範囲など）を表示
///   Game: テスト用の項目を隠す
/// </summary>
[CustomEditor(typeof(PointBounceTester))]
public class PointBounceTesterInspector : Editor
{
    private static readonly HashSet<string> TestOnly = new HashSet<string>
    {
        "testKey", "testTexts", "center", "range", "rankPoints", "animationOffset", "resetTotalOnPlay"
    };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        bool isGame = serializedObject.FindProperty("mode").enumValueIndex == (int)BounceTesterMode.Game;

        var prop = serializedObject.GetIterator();
        bool enterChildren = true;
        while (prop.NextVisible(enterChildren))
        {
            enterChildren = false;

            if (prop.propertyPath == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(prop, true);
                continue;
            }

            if (isGame && TestOnly.Contains(prop.name)) continue;

            EditorGUILayout.PropertyField(prop, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
#endif