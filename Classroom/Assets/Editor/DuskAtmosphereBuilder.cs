using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ClassroomVR.EditorTools
{
    /// <summary>
    /// 给教室场景搭一套"黄昏/黄金时刻"氛围。
    ///
    /// 关键事实：这块教室资产的后墙(x 方向一整条)本来就有真实窗洞——
    /// 一条 y≈0.9~2.95 的窗带，中间被一根立柱分成左右两段。
    /// 原场景把相机清屏色设成深色，窗洞外面是空的，所以看不出来。
    ///
    /// 于是这里不做"假窗户"，而是：
    ///   1. 用射线扫描真实窗洞，拿到精确的开口矩形；
    ///   2. 沿开口做窗框/中挺/窗台/窗帘；
    ///   3. 在墙外很远的地方放一块"远景幕布"（程序化黄昏天空 + 城市剪影），
    ///      透过真实窗洞看过去，有正确视差；
    ///   4. 夕阳方向对准窗带，阳光真正从洞口射进来（有投影），加光柱、地面光斑、浮尘；
    ///   5. 天花板灯改暖色 + 逐像素点光；
    ///   6. 雾 + 环境光 + ACES/调色/Bloom 后处理。
    ///
    /// 全部程序化，不需要任何贴图资源；可重复执行（幂等）。
    /// </summary>
    public static class DuskAtmosphereBuilder
    {
        public const string RootName = "Dusk_Atmosphere";
        public const string MaterialDir = "Assets/Materials/Environment";
        public const string VolumeProfilePath = "Assets/Settings/Project Configuration/Dusk Volume Profile.asset";

        // ------------------------------------------------------------------
        // 画面调色（按 sRGB 直觉给值，写入材质/灯光前统一转 linear）
        // ------------------------------------------------------------------
        static readonly Color SkyZenith = new Color(0.055f, 0.070f, 0.150f);
        static readonly Color SkyMid = new Color(0.300f, 0.180f, 0.320f);
        static readonly Color SkyHorizon = new Color(1.000f, 0.420f, 0.160f);
        static readonly Color SkySunColor = new Color(1.000f, 0.780f, 0.460f);
        static readonly Color SkylineColor = new Color(0.020f, 0.024f, 0.045f);

        static readonly Color SunLightColor = new Color(1.00f, 0.80f, 0.62f);
        const float SunLightIntensity = 2.7f;

        static readonly Color LampColor = new Color(1.00f, 0.72f, 0.45f);
        const float LampIntensity = 2.6f;

        // 天花板法线朝下（实测 avg=(0,-1,0)），吊灯在它下方；
        // 把附加灯改成逐像素 + 每物体 3 盏之后，天花会自然出现三片暖光斑，不需要额外补光。

        static readonly Color AmbientColor = new Color(0.165f, 0.170f, 0.205f);
        static readonly Color FogColor = new Color(0.255f, 0.150f, 0.118f);

        static readonly Color FrameColor = new Color(0.760f, 0.720f, 0.650f);
        static readonly Color CurtainColor = new Color(0.420f, 0.245f, 0.150f);

        // 指向太阳的方向：太阳在后墙窗外，右后方，仰角约 5°（贴近地平线）
        static readonly Vector3 SunToSun = new Vector3(0.68f, 0.09f, 0.72f).normalized;

        // 后墙窗带默认参数（检测失败时的兜底）
        const float FallbackWallZ = 3.80f;

        // 记录最近一次扫描到的窗洞，供外部日志/调试查看
        static readonly List<Opening> s_Openings = new List<Opening>();
        static float s_WallInnerZ = FallbackWallZ;

        public struct Opening
        {
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;

            public float Width { get { return MaxX - MinX; } }
            public float Height { get { return MaxY - MinY; } }
            public float CenterX { get { return (MinX + MaxX) * 0.5f; } }
            public float CenterY { get { return (MinY + MaxY) * 0.5f; } }
        }

        // ==================================================================
        // 菜单
        // ==================================================================
        [MenuItem("Tools/Classroom VR/Apply Dusk Atmosphere (Open Scene)", priority = 20)]
        public static void ApplyToOpenSceneFromMenu()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
                return;

            Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("DUSK_OK scene=" + scene.name);
        }

        [MenuItem("Tools/Classroom VR/Apply Dusk Atmosphere (Both Scenes)", priority = 21)]
        public static void ApplyToBothScenesFromMenu()
        {
            ApplyToBothScenes();
            Debug.Log("DUSK_OK both scenes");
        }

        /// <summary>对 Classroom_VR 与 Classroom_VR_Desktop 两个场景各应用一次。</summary>
        public static void ApplyToBothScenes()
        {
            const string mainPath = "Assets/Scenes/Classroom_VR.unity";
            const string desktopPath = "Assets/Scenes/Classroom_VR_Desktop.unity";

            foreach (var path in new[] { mainPath, desktopPath })
            {
                var open = SceneManager.GetSceneByPath(path);
                if (open.IsValid() && open.isLoaded)
                {
                    Apply(open);
                    EditorSceneManager.MarkSceneDirty(open);
                    EditorSceneManager.SaveScene(open);
                    continue;
                }

                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                Apply(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                EditorSceneManager.CloseScene(scene, true);
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>把黄昏氛围应用到指定场景（幂等）。调用方负责保存场景。</summary>
        public static void Apply(Scene scene)
        {
            // RenderSettings / RenderSettings.sun 是按场景保存的，只有"活跃场景"的设置会被写入。
            // 所以这里临时把目标场景设为活跃场景，结束再还原，避免写错场景。
            var previousActive = SceneManager.GetActiveScene();
            var switched = scene.IsValid() && previousActive != scene && scene.isLoaded;
            if (switched)
                SceneManager.SetActiveScene(scene);

            try
            {
                EnsureAdditionalLightsPerPixel();
                ConfigureRenderSettings();
                DetectWallOpenings(scene);
                BuildDuskRoot(scene);
                ConfigureSunLight(scene);
                ConfigureLampLights(scene);
                MarkSceneDirty(scene);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (switched && previousActive.IsValid() && previousActive.isLoaded)
                    SceneManager.SetActiveScene(previousActive);
            }
        }

        // ==================================================================
        // 渲染管线：附加灯改逐像素
        // ==================================================================
        /// <summary>
        /// 工程默认的 URP 配置有两个问题：
        ///   1. Additional Lights = Per Vertex（逐顶点）——教室的墙/天花都是大面片，
        ///      逐顶点采样几乎采不到灯，灯会"看起来没亮"；
        ///   2. Additional Lights Per Object Limit = 1 —— 每个物体只吃一盏附加灯，
        ///      3 盏吊灯实际只有 1 盏生效，天花板几乎是黑的。
        /// 这里把渲染模式切成逐像素、每物体上限提到 3（正好对应 3 盏吊灯）。
        /// 只影响附加灯，主光/阴影设置不变。
        /// </summary>
        static void EnsureAdditionalLightsPerPixel()
        {
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null)
                return;

            var so = new SerializedObject(pipeline);
            bool changed = false;

            var mode = so.FindProperty("m_AdditionalLightsRenderingMode");
            if (mode != null && mode.intValue != 2)
            {
                mode.intValue = 2; // 0=Disabled 1=PerVertex 2=PerPixel
                changed = true;
            }

            var limit = so.FindProperty("m_AdditionalLightsPerObjectLimit");
            if (limit != null && limit.intValue < 3)
            {
                limit.intValue = 3;
                changed = true;
            }

            if (!changed)
                return;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            Debug.Log("DUSK_URP additionalLights -> PerPixel, perObjectLimit=3");
        }

        // ==================================================================
        // 环境光照
        // ==================================================================
        public static void ConfigureRenderSettings()
        {
            var sky = GetOrCreateMaterial("Dusk_Sky", "ClassroomVR/Dusk Skybox", ApplySkyPalette);
            RenderSettings.skybox = sky;

            RenderSettings.sun = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ToLinear(AmbientColor);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 0.25f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = ToLinear(FogColor);
            RenderSettings.fogStartDistance = 5f;
            RenderSettings.fogEndDistance = 42f;
        }

        // ==================================================================
        // 灯光
        // ==================================================================
        static void ConfigureSunLight(Scene scene)
        {
            var all = AllComponents<Light>(scene);
            var suns = all.Where(l => l.type == LightType.Directional).ToArray();

            Light sun = null;
            for (int i = 0; i < suns.Length; i++)
            {
                if (sun == null) sun = suns[i];
                else suns[i].enabled = false;
            }

            if (sun == null)
            {
                var root = FindDuskRoot(scene);
                var go = new GameObject("Dusk_Sun");
                go.transform.SetParent(root.transform, false);
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }

            sun.transform.rotation = Quaternion.LookRotation(-SunToSun, Vector3.up);
            sun.color = ToLinear(SunLightColor);
            sun.intensity = SunLightIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.25f;
            sun.shadowNearPlane = 0.15f;
            sun.renderMode = LightRenderMode.ForcePixel;
            sun.enabled = true;
            EditorUtility.SetDirty(sun);

            RenderSettings.sun = sun;
        }

        static void ConfigureLampLights(Scene scene)
        {
            var lamps = AllComponents<Light>(scene)
                .Where(l => l.type == LightType.Point)
                .OrderBy(l => l.transform.position.z)
                .ThenBy(l => l.transform.position.x)
                .ToList();

            var root = FindDuskRoot(scene);
            float[] lampX = { -2.4f, 0f, 2.4f };

            for (int i = 0; i < lampX.Length; i++)
            {
                Light lamp;
                if (i < lamps.Count)
                {
                    lamp = lamps[i];
                }
                else
                {
                    var go = new GameObject("Dusk_Ceiling_Light_" + i);
                    go.transform.SetParent(root.transform, false);
                    lamp = go.AddComponent<Light>();
                    lamp.type = LightType.Point;
                }

                // 略低于灯管：灯管本身是自发光，光源放低一点才不会把天花横梁打爆
                lamp.transform.position = new Vector3(lampX[i], 2.98f, 0.2f);
                lamp.color = ToLinear(LampColor);
                lamp.intensity = LampIntensity;
                lamp.range = 6.8f;
                lamp.shadows = LightShadows.None;
                lamp.renderMode = LightRenderMode.ForcePixel;
                lamp.enabled = true;
                EditorUtility.SetDirty(lamp);
            }
        }

        /// <summary>把天花板灯管材质调成暖色，配合 Bloom 形成发光灯管。</summary>
        static void WarmUpCeilingLampMaterial()
        {
            const string path = "Assets/Materials/Classroom/Demo_CeilingLight.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
                return;

            var warm = ToLinear(new Color(1.00f, 0.80f, 0.55f));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", warm);
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", warm * 3.2f);
            mat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
        }

        // ==================================================================
        // 真实窗洞扫描
        // ==================================================================
        static void DetectWallOpenings(Scene scene)
        {
            s_Openings.Clear();
            s_WallInnerZ = FallbackWallZ;

            Renderer wall = FindWallRenderer(scene);
            if (wall == null)
                return;

            var meshFilter = wall.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null)
                return;

            var duskRoot = FindExistingRoot(scene);
            bool wasActive = duskRoot != null && duskRoot.activeSelf;
            if (duskRoot != null)
                duskRoot.SetActive(false);

            var collider = wall.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = meshFilter.sharedMesh;
            Physics.SyncTransforms();

            try
            {
                const float step = 0.05f;
                const float startZ = 3.30f;
                const float rayLength = 2.5f;

                int cols = Mathf.CeilToInt((4.90f - -4.90f) / step) + 1;
                int rows = Mathf.CeilToInt((3.45f - 0.05f) / step) + 1;

                var solid = new bool[cols * rows];
                float minZ = float.MaxValue;

                for (int r = 0; r < rows; r++)
                {
                    float y = 0.05f + r * step;
                    for (int c = 0; c < cols; c++)
                    {
                        float x = -4.90f + c * step;
                        var origin = new Vector3(x, y, startZ);

                        bool hitWall = false;
                        var hits = Physics.RaycastAll(origin, Vector3.forward, rayLength,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

                        for (int h = 0; h < hits.Length; h++)
                        {
                            if (hits[h].collider != collider)
                                continue;

                            hitWall = true;
                            float z = startZ + hits[h].distance;
                            if (z < minZ) minZ = z;
                            break;
                        }

                        solid[c + r * cols] = hitWall;
                    }
                }

                if (minZ < float.MaxValue)
                    s_WallInnerZ = minZ;

                // 连通域：把"空"的格子连成块，取外接矩形
                var visited = new bool[cols * rows];
                var queue = new Queue<int>();

                void Enqueue(int nc, int nr)
                {
                    if (nc < 0 || nc >= cols || nr < 0 || nr >= rows)
                        return;

                    int nidx = nc + nr * cols;
                    if (visited[nidx] || solid[nidx])
                        return;

                    visited[nidx] = true;
                    queue.Enqueue(nidx);
                }

                for (int idx = 0; idx < solid.Length; idx++)
                {
                    if (solid[idx] || visited[idx])
                        continue;

                    visited[idx] = true;
                    queue.Clear();
                    queue.Enqueue(idx);

                    int minC = int.MaxValue, maxC = int.MinValue;
                    int minR = int.MaxValue, maxR = int.MinValue;

                    while (queue.Count > 0)
                    {
                        int cur = queue.Dequeue();
                        int c = cur % cols;
                        int r = cur / cols;

                        if (c < minC) minC = c;
                        if (c > maxC) maxC = c;
                        if (r < minR) minR = r;
                        if (r > maxR) maxR = r;

                        Enqueue(c - 1, r);
                        Enqueue(c + 1, r);
                        Enqueue(c, r - 1);
                        Enqueue(c, r + 1);
                    }

                    var opening = new Opening
                    {
                        MinX = -4.90f + minC * step,
                        MaxX = -4.90f + maxC * step,
                        MinY = 0.05f + minR * step,
                        MaxY = 0.05f + maxR * step
                    };

                    if (opening.Width >= 0.4f && opening.Height >= 0.4f)
                        s_Openings.Add(opening);
                }

                s_Openings.Sort((a, b) => a.MinX.CompareTo(b.MinX));
            }
            finally
            {
                Object.DestroyImmediate(collider);
                if (duskRoot != null)
                    duskRoot.SetActive(wasActive);
            }
        }

        static Renderer FindWallRenderer(Scene scene)
        {
            string[] names = { "wall", "Wall", "walls" };
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    for (int i = 0; i < names.Length; i++)
                        if (string.Equals(renderer.gameObject.name, names[i], StringComparison.OrdinalIgnoreCase))
                            return renderer;
                }
            }

            return null;
        }

        public static void LogOpenings(System.Text.StringBuilder log)
        {
            log.AppendLine(string.Format("openings wall_inner_z={0:0.###} count={1}", s_WallInnerZ, s_Openings.Count));
            for (int i = 0; i < s_Openings.Count; i++)
            {
                var o = s_Openings[i];
                log.AppendLine(string.Format("opening[{0}] x={1:0.##}..{2:0.##} y={3:0.##}..{4:0.##} (w={5:0.##} h={6:0.##})",
                    i, o.MinX, o.MaxX, o.MinY, o.MaxY, o.Width, o.Height));
            }
        }

        // ==================================================================
        // 场景内的氛围物体
        // ==================================================================
        static void BuildDuskRoot(Scene scene)
        {
            var existing = FindExistingRoot(scene);
            if (existing != null)
                Object.DestroyImmediate(existing);

            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = Vector3.zero;

            WarmUpCeilingLampMaterial();
            BuildBackdrop(root.transform);
            BuildWindows(root.transform);
            BuildLightShafts(root.transform);
            BuildExtras(root.transform);
            BuildVolume(root.transform);
            ConfigureCameraPostProcessing(scene);
        }

        static GameObject FindExistingRoot(Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go != null && go.name == RootName)
                    return go;

            return null;
        }

        static GameObject FindDuskRoot(Scene scene)
        {
            var existing = FindExistingRoot(scene);
            if (existing != null)
                return existing;

            var created = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(created, scene);
            return created;
        }

        // ------------------------------------------------------------------
        // 窗洞外的远景幕布
        // ------------------------------------------------------------------
        static void BuildBackdrop(Transform root)
        {
            var vistaMat = GetOrCreateMaterial("Dusk_Vista", "ClassroomVR/Dusk Vista", ApplySkyPalette);

            var go = CreateQuad(root, "Dusk_Backdrop", new Vector3(0f, 4f, 16f), Quaternion.identity,
                new Vector3(120f, 40f, 1f), vistaMat);
            go.name = "Dusk_Backdrop";
        }

        // ------------------------------------------------------------------
        // 窗框 / 中挺 / 窗台 / 窗帘
        // ------------------------------------------------------------------
        static void BuildWindows(Transform root)
        {
            if (s_Openings.Count == 0)
                return;

            var frameMat = GetOrCreateLitMaterial("Dusk_WindowFrame", FrameColor, 0.18f, 0f, 0.16f);
            var curtainMat = GetOrCreateLitMaterial("Dusk_Curtain", CurtainColor, 0.08f, 0f, 0.45f);

            var parent = new GameObject("Dusk_Windows").transform;
            parent.SetParent(root, false);

            const float rail = 0.075f;
            const float depth = 0.09f;

            for (int i = 0; i < s_Openings.Count; i++)
            {
                var o = s_Openings[i];
                float w = o.Width;
                float h = o.Height;

                var bay = new GameObject(string.Format("Window_{0}", i)).transform;
                bay.SetParent(parent, false);
                bay.localPosition = new Vector3(o.CenterX, o.CenterY, s_WallInnerZ - 0.05f);

                // 四周窗框
                CreateBox(bay, "Frame_Top", new Vector3(0f, h * 0.5f + rail * 0.5f, 0f),
                    new Vector3(w + rail * 2f, rail, depth), frameMat);
                CreateBox(bay, "Frame_Bottom", new Vector3(0f, -h * 0.5f - rail * 0.5f, 0f),
                    new Vector3(w + rail * 2f, rail, depth), frameMat);
                CreateBox(bay, "Frame_Left", new Vector3(-w * 0.5f - rail * 0.5f, 0f, 0f),
                    new Vector3(rail, h, depth), frameMat);
                CreateBox(bay, "Frame_Right", new Vector3(w * 0.5f + rail * 0.5f, 0f, 0f),
                    new Vector3(rail, h, depth), frameMat);

                // 竖向中挺：约每 1.15m 一根
                int divisions = Mathf.Max(1, Mathf.RoundToInt(w / 1.15f));
                for (int m = 1; m < divisions; m++)
                {
                    float x = -w * 0.5f + w * m / divisions;
                    CreateBox(bay, "Mullion_" + m, new Vector3(x, 0f, 0f),
                        new Vector3(0.05f, h, depth * 0.8f), frameMat);
                }

                // 上部横档（推拉窗的上扇）
                CreateBox(bay, "Transom", new Vector3(0f, h * 0.22f, 0f),
                    new Vector3(w, 0.035f, depth * 0.7f), frameMat);

                // 窗台
                CreateBox(bay, "Sill", new Vector3(0f, -h * 0.5f - rail - 0.03f, 0.07f),
                    new Vector3(w + 0.24f, 0.05f, 0.2f), frameMat);

                // 窗帘：每扇窗两端各一片
                CreateBox(bay, "Curtain_L", new Vector3(-w * 0.5f + 0.1f, 0.14f, 0.13f),
                    new Vector3(0.3f, h + 0.55f, 0.035f), curtainMat);
                CreateBox(bay, "Curtain_R", new Vector3(w * 0.5f - 0.1f, 0.14f, 0.13f),
                    new Vector3(0.3f, h + 0.55f, 0.035f), curtainMat);
            }

            // 窗帘杆
            float minX = s_Openings.Min(o => o.MinX);
            float maxX = s_Openings.Max(o => o.MaxX);
            float topY = s_Openings.Max(o => o.MaxY);
            CreateBox(parent, "Curtain_Rail",
                new Vector3((minX + maxX) * 0.5f, topY + 0.4f, s_WallInnerZ - 0.13f),
                new Vector3(maxX - minX + 0.6f, 0.05f, 0.05f), frameMat);
        }

        // ------------------------------------------------------------------
        // 从窗口射入的光柱
        // ------------------------------------------------------------------
        static void BuildLightShafts(Transform root)
        {
            if (s_Openings.Count == 0)
                return;

            var shaftMat = GetOrCreateMaterial("Dusk_LightShaft", "ClassroomVR/Dusk Shaft", m =>
            {
                m.SetColor("_Tint", ToLinear(new Color(1.00f, 0.74f, 0.44f)));
                m.SetFloat("_Intensity", 0.13f);
                m.SetFloat("_EdgeSoftness", 0.65f);
                m.SetFloat("_EndFade", 0.8f);
                m.SetFloat("_NoiseStrength", 0.5f);
                m.SetFloat("_NoiseScale", 3.0f);
            });

            var shaftSoftMat = GetOrCreateMaterial("Dusk_LightShaft_Soft", "ClassroomVR/Dusk Shaft", m =>
            {
                m.SetColor("_Tint", ToLinear(new Color(1.00f, 0.82f, 0.58f)));
                m.SetFloat("_Intensity", 0.06f);
                m.SetFloat("_EdgeSoftness", 0.9f);
                m.SetFloat("_EndFade", 0.95f);
                m.SetFloat("_NoiseStrength", 0.2f);
                m.SetFloat("_NoiseScale", 2.2f);
            });

            var parent = new GameObject("Dusk_LightShafts").transform;
            parent.SetParent(root, false);

            var travel = -SunToSun;

            for (int i = 0; i < s_Openings.Count; i++)
            {
                var o = s_Openings[i];
                int count = Mathf.Clamp(Mathf.RoundToInt(o.Width / 2.2f), 1, 3);

                for (int s = 0; s < count; s++)
                {
                    float t = count == 1 ? 0.5f : s / (float)(count - 1);
                    float x = Mathf.Lerp(o.MinX + 0.45f, o.MaxX - 0.45f, t);
                    var origin = new Vector3(x, o.CenterY + 0.1f, s_WallInnerZ - 0.02f);

                    CreateRibbon(parent, string.Format("Shaft_{0}_{1}", i, s), origin, travel,
                        1.25f, 5.4f, shaftMat);
                    CreateRibbon(parent, string.Format("Shaft_{0}_{1}_soft", i, s),
                        origin + new Vector3(0f, 0.3f, 0f), travel, 2.0f, 4.8f, shaftSoftMat);
                }
            }
        }

        // ------------------------------------------------------------------
        // 地面暖光斑、灯罩光晕、浮尘
        // ------------------------------------------------------------------
        static void BuildExtras(Transform root)
        {
            var parent = new GameObject("Dusk_Extras").transform;
            parent.SetParent(root, false);

            var patchMat = GetOrCreateMaterial("Dusk_FloorPatch", "ClassroomVR/Dusk Glow", m =>
            {
                m.SetColor("_Tint", ToLinear(new Color(1.00f, 0.62f, 0.30f)));
                m.SetFloat("_Intensity", 0.22f);
                m.SetFloat("_CoreSize", 0.10f);
                m.SetFloat("_Softness", 1.5f);
                m.SetFloat("_Aspect", 1f);
            });

            // 夕阳落在教室地面上的暖光斑
            CreateQuad(parent, "Sun_Patch_Floor", new Vector3(0f, 0.012f, 0.55f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(8.8f, 4.6f, 1f), patchMat);

            var lampGlowMat = GetOrCreateMaterial("Dusk_LampGlow", "ClassroomVR/Dusk Glow", m =>
            {
                m.SetColor("_Tint", ToLinear(new Color(1.00f, 0.82f, 0.55f)));
                m.SetFloat("_Intensity", 0.40f);
                m.SetFloat("_CoreSize", 0.16f);
                m.SetFloat("_Softness", 1.5f);
                m.SetFloat("_Aspect", 1f);
            });

            float[] lampX = { -2.4f, 0f, 2.4f };
            for (int i = 0; i < lampX.Length; i++)
            {
                CreateQuad(parent, "Lamp_Glow_" + i, new Vector3(lampX[i], 3.40f, 0.2f),
                    Quaternion.Euler(-90f, 0f, 0f), new Vector3(1.5f, 0.65f, 1f), lampGlowMat);
            }

            BuildDust(parent);
        }

        static void BuildDust(Transform parent)
        {
            var dustMat = GetOrCreateMaterial("Dusk_Dust", "ClassroomVR/Dusk Dust", m =>
            {
                m.SetColor("_Tint", ToLinear(new Color(1.00f, 0.84f, 0.60f)));
                m.SetFloat("_Intensity", 0.35f);
                m.SetFloat("_Softness", 2.4f);
            });

            var go = new GameObject("Dust_Motes");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, 1.6f, 0.6f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = 14f;
            main.startSpeed = 0.018f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.022f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.75f, 0.55f));
            main.maxParticles = 110;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.002f;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 7f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(8f, 2.4f, 6f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.02f, 0.03f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.005f, 0.02f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.015f, 0.015f);

            var psRenderer = go.GetComponent<ParticleSystemRenderer>();
            psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            psRenderer.sharedMaterial = dustMat;
            psRenderer.maxParticleSize = 0.04f;
            psRenderer.minParticleSize = 0.002f;
            psRenderer.shadowCastingMode = ShadowCastingMode.Off;
            psRenderer.receiveShadows = false;
        }

        // ==================================================================
        // 后处理
        // ==================================================================
        static void BuildVolume(Transform root)
        {
            var profile = EnsureVolumeProfile();

            var go = new GameObject("Dusk_PostProcess");
            go.transform.SetParent(root, false);

            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.weight = 1f;
            // 注意：Volume.profile 是运行时克隆的实例，不会被序列化；
            // 想写进场景必须设 sharedProfile。
            volume.sharedProfile = profile;
        }

        static VolumeProfile EnsureVolumeProfile()
        {
            AssetDatabase.DeleteAsset(VolumeProfilePath);

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            // 注意：VolumeProfile.Add<T>() 建出来的组件是 HideAndDontSave，
            // 不处理的话不会写进 asset（序列化出来全是 fileID: 0，后处理等于没开）。
            // 必须清掉 hideFlags 再用 AddObjectToAsset 挂成子资源。
            var tone = AttachComponent<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);

            var color = AttachComponent<ColorAdjustments>(profile);
            color.postExposure.Override(0.15f);
            color.contrast.Override(11f);
            color.saturation.Override(3f);
            color.colorFilter.Override(ToLinear(new Color(1.00f, 0.97f, 0.93f)));

            var whiteBalance = AttachComponent<WhiteBalance>(profile);
            whiteBalance.temperature.Override(8f);
            whiteBalance.tint.Override(-2f);

            var bloom = AttachComponent<Bloom>(profile);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(1.0f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(ToLinear(new Color(1.00f, 0.82f, 0.62f)));
            bloom.highQualityFiltering.Override(false);

            var vignette = AttachComponent<Vignette>(profile);
            vignette.color.Override(new Color(0.10f, 0.06f, 0.05f));
            vignette.intensity.Override(0.26f);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            // 自检：确认组件真的写进去了
            int valid = 0;
            foreach (var component in profile.components)
                if (component != null) valid++;
            Debug.Log("DUSK_VOLUME components=" + valid + "/" + profile.components.Count);

            return profile;
        }

        static T AttachComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var component = profile.Add<T>(true);
            component.hideFlags = HideFlags.HideInHierarchy;
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(component);
            return component;
        }

        static void ConfigureCameraPostProcessing(Scene scene)
        {
            foreach (var cam in AllComponents<Camera>(scene))
            {
                var data = cam.GetComponent<UniversalAdditionalCameraData>();
                if (data == null)
                    data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();

                data.renderPostProcessing = true;
                data.renderShadows = true;
                data.antialiasing = AntialiasingMode.None;
                EditorUtility.SetDirty(data);

                cam.clearFlags = CameraClearFlags.Skybox;
                EditorUtility.SetDirty(cam);
            }
        }

        // ==================================================================
        // 材质
        // ==================================================================
        static void ApplySkyPalette(Material m)
        {
            m.SetColor("_DuskZenith", ToLinear(SkyZenith));
            m.SetColor("_DuskMid", ToLinear(SkyMid));
            m.SetColor("_DuskHorizon", ToLinear(SkyHorizon));
            m.SetColor("_DuskSunColor", ToLinear(SkySunColor));
            m.SetColor("_DuskSilhouette", ToLinear(SkylineColor));
            m.SetVector("_DuskSunDir", new Vector4(SunToSun.x, SunToSun.y, SunToSun.z, 0f));
            m.SetFloat("_DuskSunSize", 0.0009f);
            m.SetFloat("_DuskSunGlow", 1.6f);
            m.SetFloat("_DuskHaze", 1.0f);
            m.SetFloat("_DuskClouds", 0.55f);
            m.SetFloat("_DuskSkyline", 0.70f);
            m.SetFloat("_DuskExposure", 1.0f);
        }

        static Material GetOrCreateMaterial(string assetName, string shaderName, Action<Material> configure)
        {
            EnsureFolder(MaterialDir);

            var path = MaterialDir + "/" + assetName + ".mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException("Shader not found: " + shaderName);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = assetName;
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            configure(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material GetOrCreateLitMaterial(string assetName, Color srgbColor, float smoothness, float metallic,
            float emissionStrength = 0f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader was not found.");

            EnsureFolder(MaterialDir);
            var path = MaterialDir + "/" + assetName + ".mat";

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = assetName;
                AssetDatabase.CreateAsset(mat, path);
            }

            var linear = ToLinear(srgbColor);
            mat.SetColor("_BaseColor", linear);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;

            if (emissionStrength > 0f)
            {
                // 窗框/窗帘被窗外夕阳透射的"假"补光，免得逆光时整体糊成黑块
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", linear * emissionStrength);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ==================================================================
        // 小工具
        // ==================================================================
        static Color ToLinear(Color srgb)
        {
            return srgb.linear;
        }

        static GameObject CreateBox(Transform parent, string name, Vector3 localPosition, Vector3 size,
            Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = size;

            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            return go;
        }

        static GameObject CreateQuad(Transform parent, string name, Vector3 localPosition, Quaternion localRotation,
            Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = size;

            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return go;
        }

        /// <summary>从 start 沿 dir 拉出一条宽 width、长 length 的四边形光柱。</summary>
        static GameObject CreateRibbon(Transform parent, string name, Vector3 start, Vector3 dir,
            float width, float length, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);

            var forward = dir.normalized;
            var normal = Vector3.Cross(forward, Vector3.up).normalized;
            if (normal.sqrMagnitude < 0.01f)
                normal = Vector3.forward;

            // 本地 +Y 拉到光束方向，本地 +Z 为面片法线 => uv.y 沿光束增长
            go.transform.rotation = Quaternion.LookRotation(normal, forward);
            go.transform.position = start + forward * (length * 0.5f);
            go.transform.localScale = new Vector3(width, length, 1f);

            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return go;
        }

        static T[] AllComponents<T>(Scene scene) where T : Component
        {
            var list = new List<T>();
            foreach (var root in scene.GetRootGameObjects())
                list.AddRange(root.GetComponentsInChildren<T>(true));
            return list.ToArray();
        }

        static void MarkSceneDirty(Scene scene)
        {
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>日志用：打印教室几个大件的世界包围盒，方便校准窗户所在的墙面位置。</summary>
        public static void DumpGeometry(Scene scene, System.Text.StringBuilder log)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var name = renderer.gameObject.name.ToLowerInvariant();
                    if (!name.Contains("wall") && !name.Contains("floor") &&
                        !name.Contains("ceiling") && !name.Contains("beams"))
                        continue;

                    var b = renderer.bounds;
                    log.AppendLine(string.Format(
                        "geo {0} min=({1:0.###},{2:0.###},{3:0.###}) max=({4:0.###},{5:0.###},{6:0.###})",
                        renderer.gameObject.name, b.min.x, b.min.y, b.min.z,
                        b.max.x, b.max.y, b.max.z));

                    if (renderer.gameObject.name.ToLowerInvariant() == "ceiling")
                    {
                        var meshFilter = renderer.GetComponent<MeshFilter>();
                        var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
                        var normals = mesh != null ? mesh.normals : null;
                        if (normals != null && normals.Length > 0)
                        {
                            Vector3 sum = Vector3.zero;
                            for (int i = 0; i < normals.Length; i++)
                                sum += normals[i];
                            sum /= normals.Length;
                            log.AppendLine(string.Format("ceiling_normals avg=({0:0.###},{1:0.###},{2:0.###}) count={3}",
                                sum.x, sum.y, sum.z, normals.Length));
                        }

                        if (renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null)
                            log.AppendLine("ceiling_shader=" + renderer.sharedMaterial.shader.name);
                    }
                }
            }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
