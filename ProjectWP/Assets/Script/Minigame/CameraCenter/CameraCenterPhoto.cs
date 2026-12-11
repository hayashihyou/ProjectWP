using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 1枚の写真のデータ。
/// 表示用の画像と、採点用のデータ(カメラの位置・向き、各被写体が画面のどこに写ったか)をまとめて持つ。
/// オンライン化のときは「画像はホストが撮って共有、採点はこのデータで行う」想定。
/// </summary>
public class CameraCenterPhoto
{
    /// <summary>撮った画像(表示用)。採点用のデータだけ撮ったときは null</summary>
    public Texture2D Image;

    /// <summary>撮影したときのカメラの位置</summary>
    public Vector3 CameraPosition;

    /// <summary>撮影したときのカメラの向き</summary>
    public Quaternion CameraRotation;

    /// <summary>撮影したときのカメラの画角</summary>
    public float FieldOfView;

    /// <summary>写っている(かもしれない)被写体ごとの記録</summary>
    public readonly List<Subject> Subjects = new List<Subject>();

    /// <summary>
    /// 被写体1人分の記録。
    /// </summary>
    public struct Subject
    {
        /// <summary>被写体の名前(オブジェクト名。ログ用)</summary>
        public string Name;

        /// <summary>プレイヤーの枠番号(0 = 1P)</summary>
        public int SlotIndex;

        /// <summary>撮影した瞬間のワールド座標</summary>
        public Vector3 WorldPosition;

        /// <summary>撮影した瞬間の回転</summary>
        public Quaternion Rotation;

        /// <summary>画面上の位置(左下が(0,0)、右上が(1,1))</summary>
        public Vector2 ViewportPosition;

        /// <summary>カメラの前にいて、画面の中に入っているか</summary>
        public bool IsInFrame;

        /// <summary>
        /// 画面の中心から見たずれ。縦も横も「画面の高さ」を 1 として測る
        /// (横長の画面でも、縦横で同じ物差しになるようにするため)
        /// </summary>
        public Vector2 CenterOffset;

        /// <summary>画面の中心からの距離(画面の高さ = 1)。小さいほど中心に近い</summary>
        public float DistanceFromCenter
        {
            get { return CenterOffset.magnitude; }
        }
    }

    /// <summary>
    /// 画像を破棄する(撮り直すときに呼ぶ。Texture2D は自動で消えないため)。
    /// </summary>
    public void Dispose()
    {
        if (Image != null)
        {
            Object.Destroy(Image);
            Image = null;
        }
    }
}
