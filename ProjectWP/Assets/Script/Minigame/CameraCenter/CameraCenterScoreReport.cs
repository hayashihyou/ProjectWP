using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// カメラの中心に写れ！ の採点レポート(調整用)。
/// ラウンドごとに、写真・色分け画像・採点の中身をフォルダに書き足していく。
/// フォルダの report.html をブラウザで開くと、全部のラウンドを並べて見られ、採点の数値を変えて試せる。
///
/// 置き場所 : エディターではプロジェクトの CameraCenterReports フォルダ(Assets の隣。git には入らない)
///           ビルドでは Application.persistentDataPath/CameraCenterReports
/// 消したいときは、フォルダごと消してよい(次に遊んだときにまた作られる)。
/// </summary>
public static class CameraCenterScoreReport
{
    private const string FolderName = "CameraCenterReports";
    private const string RoundsFileName = "rounds.jsonl";
    private const string DataFileName = "data.js";
    private const string ViewerFileName = "report.html";
    private const string ImageFolderName = "images";

    /// <summary>レポートを書き出すフォルダ</summary>
    public static string FolderPath
    {
        get
        {
            if (!Application.isEditor) return Path.Combine(Application.persistentDataPath, FolderName);

            // MPPMの仮想プレイヤーは Library/VP/xxx/ の中で動くので、本体プロジェクトのフォルダに書き出す
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string normalized = projectRoot.Replace('\\', '/');
            int vpIndex = normalized.IndexOf("/Library/VP/", StringComparison.OrdinalIgnoreCase);
            if (vpIndex >= 0) projectRoot = normalized.Substring(0, vpIndex);
            return Path.GetFullPath(Path.Combine(projectRoot, FolderName));
        }
    }

    // 1ラウンド分の記録(rounds.jsonl の1行)
    [Serializable]
    private class RoundRecord
    {
        public string session;     // 遊び始めた日時(同じプレイのラウンドをまとめる)
        public int round;          // ラウンド番号(1〜)
        public int stand;          // 撮影した台(0 = 台1)
        public string time;        // 書き出した日時
        public string photo;       // 写真のファイル(report.html から見た場所)
        public string mask;        // 色分け画像(PNG を文字にしたもの。ブラウザで点を数え直すのに使う)
        public int maskWidth;
        public int maskHeight;
        public float aspect;
        public CameraCenterScoreSettings settings;      // このとき使った採点の設定
        public List<CameraCenterScorer.Result> players; // 1人ずつの採点の結果
    }

    // 今回の起動中に、レポートの場所をもうログに出したか
    private static bool hasLoggedPath;

    /// <summary>
    /// 1ラウンド分を書き足す。失敗してもゲームは止めない(警告だけ出す)。
    /// </summary>
    public static void Save(string session, int round, int stand, CameraCenterPhoto photo,
        List<CameraCenterScorer.Result> results, CameraCenterScoreSettings settings, TextAsset viewer)
    {
        try
        {
            string folder = FolderPath;
            Directory.CreateDirectory(Path.Combine(folder, ImageFolderName));

            RoundRecord record = new RoundRecord();
            record.session = session;
            record.round = round;
            record.stand = stand;
            record.time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            record.maskWidth = photo.MaskWidth;
            record.maskHeight = photo.MaskHeight;
            record.aspect = photo.Aspect;
            record.settings = settings;
            record.players = results;

            // 写真(JPG)は別のファイルにする
            if (photo.Image != null)
            {
                string photoName = $"{session}_r{round}.jpg";
                File.WriteAllBytes(Path.Combine(folder, ImageFolderName, photoName), photo.Image.EncodeToJPG(90));
                record.photo = ImageFolderName + "/" + photoName;
            }

            // 色分け画像は、記録の中に文字として入れる(ブラウザがファイルを直接開いても点を読めるように)
            if (photo.MaskPixels != null)
            {
                Texture2D mask = new Texture2D(photo.MaskWidth, photo.MaskHeight, TextureFormat.RGBA32, false, true);
                mask.SetPixels32(photo.MaskPixels);
                record.mask = "data:image/png;base64," + Convert.ToBase64String(mask.EncodeToPNG());
                UnityEngine.Object.Destroy(mask);
            }

            // 記録を1行書き足し、全部の行から data.js を作り直す
            string roundsPath = Path.Combine(folder, RoundsFileName);
            File.AppendAllText(roundsPath, JsonUtility.ToJson(record) + "\n");
            WriteDataScript(folder, roundsPath);

            // 見た目(report.html)は毎回上書きする(見た目を直したときに新しいほうになるように)
            if (viewer != null) File.WriteAllText(Path.Combine(folder, ViewerFileName), viewer.text);

            if (!hasLoggedPath)
            {
                hasLoggedPath = true;
                Debug.Log($"[CameraCenter] 採点レポート : {Path.Combine(folder, ViewerFileName)}");
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[CameraCenter] 採点レポートを書き出せませんでした : {exception.Message}");
        }
    }

    // rounds.jsonl の全部の行を、report.html が読める形(data.js)にまとめる
    private static void WriteDataScript(string folder, string roundsPath)
    {
        List<string> lines = new List<string>();
        foreach (string line in File.ReadAllLines(roundsPath))
        {
            if (!string.IsNullOrWhiteSpace(line)) lines.Add(line);
        }
        string script = "window.CAMERA_CENTER_ROUNDS = [\n" + string.Join(",\n", lines) + "\n];\n";
        File.WriteAllText(Path.Combine(folder, DataFileName), script);
    }
}
