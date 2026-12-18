// カメラの中心に写れ！ のエフェクトを生成するエディタースクリプト
// メニュー: Tools/Camera Center Effects/Generate
//
// 生成物:
//   Assets/Art/Effects/CameraCenter/T_StandRing.png … 光の輪の絵(白。色はコンポーネントで付ける)
//   Assets/Art/Effects/CameraCenter/M_StandRing.mat
//   CameraStand.prefab に子「Marker」(CameraCenterStandMarker)を追加する … 撮影する台の足元に光の輪を出す
//   Cameraman.prefab に子「LandingDust」を追加する                      … 台に飛び乗ったときの土煙
//
// 輪の形・土煙の量を変えたいときは、下の値を変えてもう一度 Generate する(前に作った Marker / LandingDust は作り直される)。
// 輪の色・大きさ・速さは、Marker の CameraCenterStandMarker コンポーネントで調整する(Generate し直すと初期値に戻る)。
using System.IO;
using UnityEditor;
using UnityEngine;

public static class CameraCenterEffectsGenerator
{
    const string ArtFolder = "Assets/Art/Effects/CameraCenter";
    const string StandPrefabPath = "Assets/Prefabs/Stage/CameraCenter/CameraStand.prefab";
    const string CameramanPrefabPath = "Assets/Prefabs/Cameraman/Cameraman.prefab";
    const string PuffMaterialPath = "Assets/Art/Effects/PlayerJoin/M_JoinPuff.mat";   // 参加時の煙と同じ見た目の煙

    // ---- 台の足元の目印 ----
    const int RingCount = 2;              // 同時に広がる輪の数(順番に出る)
    const float RingRadius = 0.88f;       // 絵の中の輪の位置(絵の端を1としたとき)
    const float RingThickness = 0.05f;    // 輪の太さ(絵の端を1としたとき)
    const float MarkerHeight = 0.02f;     // 地面から浮かせる高さ(m)。地面とちらつかないように

    // ---- 着地の土煙 ----
    const int DustCount = 8;                                            // 粒の数
    const float DustRadius = 0.35f;                                     // 足元から出る円の半径(m)。体に隠れないよう少し外から出す
    static readonly Vector2 DustSpeed = new Vector2(1.6f, 2.4f);        // 外へ広がる速さ(m/秒)
    static readonly Vector2 DustSize = new Vector2(0.25f, 0.42f);       // 粒の大きさ(m)
    static readonly Vector2 DustLifetime = new Vector2(0.35f, 0.5f);    // 消えるまでの秒数
    static readonly Color DustColor = new Color(0.96f, 0.93f, 0.86f, 0.9f); // 白っぽいベージュ

    [MenuItem("Tools/Camera Center Effects/Generate")]
    public static void Generate()
    {
        Directory.CreateDirectory(ArtFolder);

        var ringTex = SaveTexture(MakeRingTexture(256), ArtFolder + "/T_StandRing.png");
        var ringMat = MakeMarkerMaterial(ArtFolder + "/M_StandRing.mat", ringTex);

        AddStandMarker(ringMat);
        AddLandingDust();

        AssetDatabase.SaveAssets();
        Debug.Log("[CameraCenterEffects] 台の足元の目印と、カメラマンの着地の土煙を生成しました");
    }

    // ================= 台の足元の目印 =================

    // 光の輪 : 細い輪のまわりが、ふわっとにじむ(中心からの距離 r は絵の端 = 1)
    static Texture2D MakeRingTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float d = (r - RingRadius) / RingThickness;
                pixels[y * size + x] = new Color(1f, 1f, 1f, r >= 1f ? 0f : Mathf.Exp(-d * d));
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    static void AddStandMarker(Material ringMat)
    {
        var root = PrefabUtility.LoadPrefabContents(StandPrefabPath);
        try
        {
            RemoveChild(root.transform, "Glow");   // 前に作っていた縁の光
            RemoveChild(root.transform, "Marker");

            var marker = new GameObject("Marker");
            marker.transform.SetParent(root.transform, false);
            marker.transform.localPosition = new Vector3(0f, MarkerHeight, 0f);

            var rings = new MeshRenderer[RingCount];
            for (int i = 0; i < RingCount; i++)
            {
                rings[i] = MakeFlatQuad(marker.transform, "Ring" + (i + 1), ringMat);
            }

            var component = marker.AddComponent<CameraCenterStandMarker>();
            var so = new SerializedObject(component);
            var ringsProperty = so.FindProperty("rings");
            ringsProperty.arraySize = rings.Length;
            for (int i = 0; i < rings.Length; i++)
            {
                ringsProperty.GetArrayElementAtIndex(i).objectReferenceValue = rings[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, StandPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // 地面に寝かせた板(Unity の Quad を上向きにする)。大きさはコンポーネントが毎フレーム決める
    static MeshRenderer MakeFlatQuad(Transform parent, string name, Material mat)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        obj.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    // 既存のエフェクトと同じ URP Particles/Unlit・半透明
    static Material MakeMarkerMaterial(string path, Texture2D tex)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;
        if (isNew) mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));

        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.SetFloat("_ColorMode", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);

        if (isNew) AssetDatabase.CreateAsset(mat, path);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Texture2D SaveTexture(Texture2D tex, string path)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================= 着地の土煙 =================

    static void AddLandingDust()
    {
        var root = PrefabUtility.LoadPrefabContents(CameramanPrefabPath);
        try
        {
            RemoveChild(root.transform, "LandingDust");

            var obj = new GameObject("LandingDust");
            obj.transform.SetParent(root.transform, false);
            obj.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            var ps = obj.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(DustLifetime.x, DustLifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(DustSpeed.x, DustSpeed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(DustSize.x, DustSize.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = DustColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 16;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, DustCount) });

            // 足元の円のふちから、地面に沿って外へ広がる
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = DustRadius;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            // 少し浮き上がりながら、だんだん止まる
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 0f;
            velocity.y = 0.35f;
            velocity.z = 0f;
            velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.2f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PuffMaterialPath);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var cameraman = root.GetComponent<CameraCenterCameraman>();
            var so = new SerializedObject(cameraman);
            so.FindProperty("landingDust").objectReferenceValue = ps;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, CameramanPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void RemoveChild(Transform parent, string name)
    {
        Transform old = parent.Find(name);
        if (old != null) Object.DestroyImmediate(old.gameObject);
    }
}
