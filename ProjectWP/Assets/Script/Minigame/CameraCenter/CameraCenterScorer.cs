using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>採点のやり方</summary>
public enum CameraCenterScoringMode
{
    /// <summary>案B : 中心点 × 見えている率(隠れた分は強めに減点) × 近さ補正 × 前ライン の順位で点数を決める</summary>
    PlanB_Multiply,

    /// <summary>案A : 見えている部分を「中心ほど重く」数えた量の順位で点数を決める</summary>
    PlanA_WeightedArea,
}

/// <summary>
/// 採点の設定。CameraCenterMinigame のインスペクターで変える。
/// 同じ計算を採点レポート(report.html)でもしているので、ここを変えたらレポートの計算もそろえる。
/// </summary>
[Serializable]
public class CameraCenterScoreSettings
{
    [Tooltip("どちらのやり方で点数を決めるか。もう片方も計算はして、採点レポートに並べて出す")]
    public CameraCenterScoringMode mode = CameraCenterScoringMode.PlanB_Multiply;

    [Tooltip("順位ごとの点数(1位が先頭)。写っていない人は 0点")]
    public int[] rankScores = { 3, 2, 1, 0 };

    [Header("写っている判定")]
    [Tooltip("見えている率がこれより低い人は「写っていない」(0点)。見えている率 = 隠れていない割合 × 画面に入っている割合")]
    [Range(0f, 1f)] public float minVisibleRatio = 0.3f;

    [Tooltip("中心点がこれより低い人(写真の端ギリギリにしか写っていない人)も「写っていない」(0点)。" +
             "前ラインで甘くする前の中心点で判定する")]
    [Range(0f, 1f)] public float minCenterScore = 0.1f;

    [Header("中心点(案B)")]
    [Tooltip("中心点が 0 になる、中心からの距離(写真の高さ = 1)。16:9 の写真の左右の端は 0.89")]
    [Min(0.05f)] public float centerEdgeDistance = 0.9f;

    [Tooltip("他の人に隠れた分の減点の強さ。「隠れていない割合」をこの回数だけ掛ける" +
             "(1 = そのまま、2 = 2回掛ける。2 なら 77% 見えている人は 59% として数える)")]
    [Min(1f)] public float hiddenPenaltyPower = 2f;

    [Tooltip("上下のずれをどれだけ数えるか(0 = 左右だけで測る、1 = 左右と同じ)。" +
             "ほぼ水平のカメラだと、近い人ほど写真の下に写るので、上下は弱めにする")]
    [Range(0f, 1f)] public float verticalWeight = 0.3f;

    [Header("近さ補正(案B)")]
    [Tooltip("これより近い(m)と、いちばん高い補正(Near Multiplier)")]
    [Min(0f)] public float nearDistance = 9f;

    [Tooltip("これより遠い(m)と、いちばん低い補正(Far Multiplier)")]
    [Min(0f)] public float farDistance = 23f;

    [Tooltip("いちばん近いときに掛ける数")]
    [Min(0f)] public float nearMultiplier = 1.2f;

    [Tooltip("いちばん遠いときに掛ける数")]
    [Min(0f)] public float farMultiplier = 0.8f;

    [Header("前ライン(案B)")]
    [Tooltip("カメラからこの距離(m)より手前にいる人は、写り点に Front Line Bonus を掛ける。" +
             "全員が同じ側なら順位は変わらず、「手前の人 と 奥の人」を比べるときだけ効く")]
    [Min(0f)] public float frontLineDistance = 15f;

    [Tooltip("ラインの前後この幅(m)の間は、倍率をなめらかに変える(ラインちょうどで点がガクッと変わらないように)")]
    [Min(0f)] public float frontLineBlend = 2f;

    [Tooltip("ラインより手前の人に掛ける数(1 = 前ラインなし)")]
    [Min(1f)] public float frontLineBonus = 1.3f;

    [Tooltip("ラインより手前の人は、中心からのずれを甘く見る。中心点が 0 になる距離をこの倍にする" +
             "(1.3 = ずれを3割甘く見る。手前の人は少し横にずれていても、奥の真ん中の人に勝てるように)")]
    [Min(1f)] public float frontLineCenterRelax = 1.3f;

    [Header("案A")]
    [Tooltip("中心からの重みの広がり(写真の高さ = 1)。小さいほど中心だけが重くなる")]
    [Min(0.01f)] public float planASigma = 0.25f;
}

/// <summary>
/// 写真の色分け画像から、プレイヤーごとの写り方を測って点数を決める係。
/// 案A・案B の両方を計算し、settings.mode のほうを実際の点数にする。
/// </summary>
public static class CameraCenterScorer
{
    /// <summary>1人分の採点の結果。採点レポートにもそのまま出す</summary>
    [Serializable]
    public class Result
    {
        public int slot;              // 枠番号(0 = 1P)
        public string name;           // オブジェクト名(ログ用)
        public string maskColor;      // 色分け画像での色(#RRGGBB)

        // 測った値
        public int visiblePixels;     // 色分け画像で見えている点の数
        public int fullPixels;        // だれにも隠されなかったときの点の数
        public float hiddenFreeRatio; // 隠れていない割合 = visiblePixels / fullPixels
        public float inFrameRatio;    // 画面に入っている割合
        public float visibleRatio;    // 見えている率 = 隠れていない割合 × 画面に入っている割合
        public float centroidX;       // 見えている部分の真ん中(画面の左下 0 〜 右上 1)
        public float centroidY;
        public float offsetX;         // 写真の中心からのずれ(写真の高さ = 1)
        public float offsetY;
        public float distance;        // カメラからの距離(m)

        // 案B
        public float centerScore;     // 中心点(0〜1)
        public float nearness;        // 近さ補正
        public float frontBonus;      // 前ライン(手前なら frontLineBonus、奥なら 1)
        public float planBScore;      // 写り点 = 中心点 × 隠れていない割合^hiddenPenaltyPower × 画面に入っている割合 × 近さ補正 × 前ライン
        public int planBRank;         // 順位(1〜。写っていなければ 0)
        public int planBPoints;

        // 案A
        public float planAScore;      // 中心ほど重く数えた、見えている量
        public int planARank;
        public int planAPoints;

        public bool inPhoto;          // 写っている判定(見えている率と中心点が基準以上)
        public int points;            // 実際に入る点数(settings.mode のほう)
    }

    /// <summary>
    /// 写真を採点する。写真に色分け画像が無ければ、全員「写っていない」になる。
    /// </summary>
    public static List<Result> Evaluate(CameraCenterPhoto photo, CameraCenterScoreSettings settings)
    {
        List<Result> results = new List<Result>();
        Dictionary<int, int> indexByColor = new Dictionary<int, int>();

        foreach (CameraCenterPhoto.Subject subject in photo.Subjects)
        {
            Result result = new Result();
            result.slot = subject.SlotIndex;
            result.name = subject.Name;
            result.maskColor = "#" + ColorUtility.ToHtmlStringRGB(subject.MaskColor);
            result.fullPixels = subject.FullPixels;
            result.inFrameRatio = subject.InFrameRatio;
            result.distance = subject.Distance;
            indexByColor[PackColor(subject.MaskColor)] = results.Count;
            results.Add(result);
        }

        if (photo.MaskPixels != null) MeasurePixels(photo, settings, results, indexByColor);

        foreach (Result result in results)
        {
            result.hiddenFreeRatio = result.fullPixels > 0 ? Mathf.Clamp01((float)result.visiblePixels / result.fullPixels) : 0f;
            result.visibleRatio = result.hiddenFreeRatio * result.inFrameRatio;

            // 前ライン : ラインより手前なら 0、奥なら 1。ラインの前後 frontLineBlend の間はなめらかに変わる
            float halfBlend = settings.frontLineBlend * 0.5f;
            float behind = settings.frontLineBlend > 0f
                ? Mathf.InverseLerp(settings.frontLineDistance - halfBlend, settings.frontLineDistance + halfBlend, result.distance)
                : (result.distance > settings.frontLineDistance ? 1f : 0f);
            // 手前の人は写り点を frontLineBonus 倍し、中心からのずれも甘く見る
            result.frontBonus = Mathf.Lerp(settings.frontLineBonus, 1f, behind);
            float edgeDistance = settings.centerEdgeDistance * Mathf.Lerp(settings.frontLineCenterRelax, 1f, behind);

            // 中心点 : 中心で 1、edgeDistance 離れると 0
            float distanceFromCenter = new Vector2(result.offsetX, result.offsetY * settings.verticalWeight).magnitude;
            result.centerScore = Mathf.Clamp01(1f - distanceFromCenter / edgeDistance);

            // 写っている判定 : ある程度見えていて、写真の端ギリギリではないこと
            // (端かどうかは写真の中の実際の位置で決めるので、前ラインで甘くする前の中心点で見る)
            float rawCenterScore = Mathf.Clamp01(1f - distanceFromCenter / settings.centerEdgeDistance);
            result.inPhoto = result.visiblePixels > 0
                && result.visibleRatio >= settings.minVisibleRatio
                && rawCenterScore >= settings.minCenterScore;

            // 近さ補正 : nearDistance で nearMultiplier、farDistance で farMultiplier、その間はなめらかに変わる
            float t = Mathf.InverseLerp(settings.nearDistance, settings.farDistance, result.distance);
            result.nearness = Mathf.Lerp(settings.nearMultiplier, settings.farMultiplier, t);

            // 他の人に隠れた分は強めに減点する(手前で丸見えの人が、後ろで隠れている人に負けないように)
            float hiddenFactor = Mathf.Pow(result.hiddenFreeRatio, settings.hiddenPenaltyPower);
            result.planBScore = result.inPhoto
                ? result.centerScore * hiddenFactor * result.inFrameRatio * result.nearness * result.frontBonus
                : 0f;
            if (!result.inPhoto) result.planAScore = 0f;
        }

        // 順位をつけて点数を決める(同じ値なら同じ順位)
        AssignRanks(results, settings.rankScores, r => r.planBScore, (r, rank, points) => { r.planBRank = rank; r.planBPoints = points; });
        AssignRanks(results, settings.rankScores, r => r.planAScore, (r, rank, points) => { r.planARank = rank; r.planAPoints = points; });

        foreach (Result result in results)
        {
            result.points = settings.mode == CameraCenterScoringMode.PlanA_WeightedArea ? result.planAPoints : result.planBPoints;
        }
        return results;
    }

    /// <summary>
    /// 色分け画像の点を1つずつ見て、だれの点かを数える。
    /// 見えている点の数・見えている部分の真ん中・案A の量(中心ほど重く数えた量)を出す。
    /// </summary>
    private static void MeasurePixels(CameraCenterPhoto photo, CameraCenterScoreSettings settings,
        List<Result> results, Dictionary<int, int> indexByColor)
    {
        int width = photo.MaskWidth;
        int height = photo.MaskHeight;
        float aspect = (float)width / height;
        float sigmaSquared2 = 2f * settings.planASigma * settings.planASigma;

        double[] sumX = new double[results.Count];
        double[] sumY = new double[results.Count];
        double[] weighted = new double[results.Count];

        for (int y = 0; y < height; y++)
        {
            // 点の真ん中の位置(画面の下 0 〜 上 1)。色分け画像は下の行から並んでいる
            float viewportY = (y + 0.5f) / height;
            float offsetY = (viewportY - 0.5f) * settings.verticalWeight;
            for (int x = 0; x < width; x++)
            {
                Color32 pixel = photo.MaskPixels[y * width + x];
                if (!indexByColor.TryGetValue(PackColor(pixel), out int index)) continue;

                float viewportX = (x + 0.5f) / width;
                float offsetX = (viewportX - 0.5f) * aspect;

                results[index].visiblePixels++;
                sumX[index] += viewportX;
                sumY[index] += viewportY;
                weighted[index] += Math.Exp(-(offsetX * offsetX + offsetY * offsetY) / sigmaSquared2);
            }
        }

        for (int i = 0; i < results.Count; i++)
        {
            Result result = results[i];
            if (result.visiblePixels == 0) continue;

            result.centroidX = (float)(sumX[i] / result.visiblePixels);
            result.centroidY = (float)(sumY[i] / result.visiblePixels);
            result.offsetX = (result.centroidX - 0.5f) * aspect;
            result.offsetY = result.centroidY - 0.5f;
            // 写真の大きさ(点の数)が変わっても同じ値になるように、写真全体の点の数で割って 1000 倍する
            result.planAScore = (float)(weighted[i] / (width * height) * 1000.0);
        }
    }

    /// <summary>
    /// 値の大きい順に順位をつけ、rankScores の点数を入れる。写っていない人は順位 0・0点。
    /// </summary>
    private static void AssignRanks(List<Result> results, int[] rankScores, Func<Result, float> getValue, Action<Result, int, int> setRank)
    {
        List<Result> ranked = new List<Result>();
        foreach (Result result in results)
        {
            if (result.inPhoto) ranked.Add(result);
            else setRank(result, 0, 0);
        }
        ranked.Sort((a, b) => getValue(b).CompareTo(getValue(a)));

        int previousRank = 0;
        float previousValue = 0f;
        for (int i = 0; i < ranked.Count; i++)
        {
            // 1つ前の人と同じ値なら同じ順位
            float value = getValue(ranked[i]);
            int rank = i > 0 && Mathf.Approximately(value, previousValue) ? previousRank : i + 1;
            int points = rank - 1 < rankScores.Length ? rankScores[rank - 1] : 0;
            setRank(ranked[i], rank, points);

            previousRank = rank;
            previousValue = value;
        }
    }

    // 色を1つの数にまとめる(辞書で引くため)。透明度は見ない
    private static int PackColor(Color32 color)
    {
        return (color.r << 16) | (color.g << 8) | color.b;
    }
}
