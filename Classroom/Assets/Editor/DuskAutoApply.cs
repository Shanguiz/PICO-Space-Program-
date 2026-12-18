using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
    /// 一次性自动执行器：当工程根目录存在 .dusk_apply.pending 时，
    /// 在编辑器脚本域重载后自动把黄昏氛围应用到两个教室场景，渲染离线预览，
    /// 并把结果写到 DuskApplyResult.txt，最后删除标记文件。
    ///
    /// 存在的意义：Unity 工程同一时间只能被一个 Unity 实例打开，编辑器正被人使用，
    /// 无法再用 batchmode 跑第二个实例，所以用"标记文件 + 域重载"来驱动一次自动化。
    /// </summary>
    [InitializeOnLoad]
    public static class DuskAutoApply
    {
        public const string MarkerFile = ".dusk_apply.pending";
        public const string ResultFile = "DuskApplyResult.txt";
        const string BackupDir = "_dusk_backup";

        const string MainScenePath = "Assets/Scenes/Classroom_VR.unity";
        const string DesktopScenePath = "Assets/Scenes/Classroom_VR_Desktop.unity";

        static bool s_Running;
        static double s_NextAttempt;
        static int s_Attempts;

        static DuskAutoApply()
        {
            EditorApplication.delayCall += Tick;
        }

        static string ProjectRoot
        {
            get { return Directory.GetParent(Application.dataPath).FullName; }
        }

        static void Tick()
        {
            if (s_Running)
                return;

            if (!File.Exists(Path.Combine(ProjectRoot, MarkerFile)))
                return;

            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += Tick;
                return;
            }

            if (EditorApplication.timeSinceStartup < s_NextAttempt)
            {
                EditorApplication.delayCall += Tick;
                return;
            }

            if (s_Attempts >= 4)
            {
                var giveUp = new StringBuilder();
                giveUp.AppendLine("DUSK_APPLY");
                giveUp.AppendLine("status=GAVE_UP attempts=" + s_Attempts);
                WriteResult(giveUp);
                TryDeleteMarker();
                return;
            }

            s_Attempts++;
            s_Running = true;
            try
            {
                Run();
            }
            finally
            {
                s_Running = false;
            }
        }

        static void Run()
        {
            var log = new StringBuilder();
            log.AppendLine("DUSK_APPLY");
            log.AppendLine("started=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            try
            {
                BackupScenes(log);

                var loadedPaths = LoadedScenePaths();
                log.AppendLine("loaded=" + string.Join(",", loadedPaths.ToArray()));

                // 1) 主场景：若已作为附加场景打开就直接改，否则附加打开 -> 改 -> 存 -> 关
                var main = SceneManager.GetSceneByPath(MainScenePath);
                bool mainWasOpen = main.IsValid() && main.isLoaded;
                if (!mainWasOpen)
                {
                    main = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Additive);
                }

                DuskAtmosphereBuilder.Apply(main);
                EditorSceneManager.MarkSceneDirty(main);
                DuskAtmosphereBuilder.DumpGeometry(main, log);
                DuskAtmosphereBuilder.LogOpenings(log);
                bool mainSaved = EditorSceneManager.SaveScene(main);
                log.AppendLine("main_applied=true main_saved=" + mainSaved +
                                " main_was_open=" + mainWasOpen);
                if (!mainWasOpen)
                    EditorSceneManager.CloseScene(main, true);

                // 2) 桌面测试场景
                var desktop = SceneManager.GetSceneByPath(DesktopScenePath);
                if (desktop.IsValid() && desktop.isLoaded)
                {
                    DuskAtmosphereBuilder.Apply(desktop);
                    EditorSceneManager.MarkSceneDirty(desktop);
                    bool desktopSaved = EditorSceneManager.SaveScene(desktop);
                    log.AppendLine("desktop_applied=true desktop_saved=" + desktopSaved);
                }
                else
                {
                    log.AppendLine("desktop_applied=false (not loaded)");
                }

                AssetDatabase.SaveAssets();

                // 3) 离线预览：需要在单场景模式下渲染，避免两个场景几何重叠
                RenderPreviewsIfSafe(log);

                log.AppendLine("status=OK");
            }
            catch (Exception e)
            {
                log.AppendLine("status=FAILED");
                log.AppendLine("exception=" + e.GetType().Name + ": " + e.Message);
                log.AppendLine(e.StackTrace);
                Debug.LogError("[DuskAutoApply] " + e);
                s_NextAttempt = EditorApplication.timeSinceStartup + 4.0;
                WriteResult(log);
                EditorApplication.delayCall += Tick;
                return;
            }

            WriteResult(log);
            TryDeleteMarker();

            Debug.Log("[DuskAutoApply] done, see " + ResultFile);
        }

        static List<string> LoadedScenePaths()
        {
            var paths = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                paths.Add(SceneManager.GetSceneAt(i).path);
            return paths;
        }

        static void BackupScenes(StringBuilder log)
        {
            var dir = Path.Combine(ProjectRoot, BackupDir);
            Directory.CreateDirectory(dir);

            foreach (var path in new[] { MainScenePath, DesktopScenePath })
            {
                var source = Path.Combine(ProjectRoot, path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(source))
                    continue;

                var target = Path.Combine(dir, Path.GetFileName(path) + ".bak");
                if (!File.Exists(target))
                {
                    File.Copy(source, target);
                    log.AppendLine("backup=" + target);
                }
            }
        }

        static bool IsTargetScene(Scene scene)
        {
            return scene.path == MainScenePath || scene.path == DesktopScenePath;
        }

        static void RenderPreviewsIfSafe(StringBuilder log)
        {
            // 只有当编辑器里所有已打开场景都是本工程的两个目标场景时才敢切换场景
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (!IsTargetScene(SceneManager.GetSceneAt(i)))
                {
                    log.AppendLine("preview=skipped (foreign scene open)");
                    return;
                }
            }

            var active = SceneManager.GetActiveScene();
            bool activeIsDesktop = active.path == DesktopScenePath;
            bool activeIsMain = active.path == MainScenePath;

            if (activeIsMain)
            {
                RenderPreviewSet(log);
                return;
            }

            if (!activeIsDesktop)
            {
                log.AppendLine("preview=skipped (unknown active scene)");
                return;
            }

            try
            {
                var main = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                if (!main.IsValid())
                {
                    log.AppendLine("preview=skipped (could not open main scene)");
                    return;
                }

                RenderPreviewSet(log);
            }
            finally
            {
                // 渲染用的临时相机会把场景标记为已修改，先静默保存，避免切场景时弹出保存对话框
                var renderScene = SceneManager.GetActiveScene();
                if (renderScene.IsValid() && renderScene.isDirty && !string.IsNullOrEmpty(renderScene.path))
                    EditorSceneManager.SaveScene(renderScene);

                EditorSceneManager.OpenScene(DesktopScenePath, OpenSceneMode.Single);
            }
        }

        static void RenderPreviewSet(StringBuilder log)
        {
            Directory.CreateDirectory(Path.Combine(ProjectRoot, "Docs"));

            var shots = new[]
            {
                new PreviewShot("Docs/Dusk_Preview_Spawn.png", new Vector3(0f, 1.52f, 3.05f),
                    new Vector3(0f, 1.62f, -3.55f), 62f),
                new PreviewShot("Docs/Dusk_Preview_Window.png", new Vector3(-1.20f, 1.55f, -1.40f),
                    new Vector3(0.40f, 1.95f, 3.90f), 62f),
                new PreviewShot("Docs/Dusk_Preview_Wide.png", new Vector3(4.10f, 2.05f, -2.60f),
                    new Vector3(-2.40f, 1.45f, 2.60f), 60f)
            };

            foreach (var shot in shots)
            {
                try
                {
                    var ok = RenderOne(shot);
                    log.AppendLine("preview=" + shot.Path + " ok=" + ok);
                }
                catch (Exception e)
                {
                    log.AppendLine("preview=" + shot.Path + " FAILED " + e.GetType().Name + ": " + e.Message);
                }
            }

            // 诊断用：关掉光柱再拍一张，用来确认画面里的亮条是不是光柱造成的
            var shafts = FindInActiveScene("Dusk_LightShafts");
            if (shafts != null)
            {
                try
                {
                    shafts.SetActive(false);
                    var shot = new PreviewShot("Docs/Dusk_Preview_NoShafts.png",
                        new Vector3(0f, 1.52f, 3.05f), new Vector3(0f, 1.62f, -3.55f), 62f);
                    log.AppendLine("preview=" + shot.Path + " ok=" + RenderOne(shot));
                }
                catch (Exception e)
                {
                    log.AppendLine("preview=NoShafts FAILED " + e.Message);
                }
                finally
                {
                    shafts.SetActive(true);
                }
            }
        }

        static GameObject FindInActiveScene(string name)
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
                return null;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                    return root;

                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == name)
                        return t.gameObject;
                }
            }

            return null;
        }

        struct PreviewShot
        {
            public string Path;
            public Vector3 Position;
            public Vector3 Target;
            public float Fov;

            public PreviewShot(string path, Vector3 position, Vector3 target, float fov)
            {
                Path = path;
                Position = position;
                Target = target;
                Fov = fov;
            }
        }

        static bool RenderOne(PreviewShot shot)
        {
            const int width = 1280;
            const int height = 720;

            var go = new GameObject("__DuskPreviewCamera");
            RenderTexture rt = null;
            Texture2D tex = null;

            try
            {
                var cam = go.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = Color.black;
                cam.fieldOfView = shot.Fov;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 80f;
                cam.allowHDR = true;
                cam.allowMSAA = true;
                cam.transform.position = shot.Position;
                cam.transform.rotation = Quaternion.LookRotation(
                    (shot.Target - shot.Position).normalized, Vector3.up);

                var data = go.GetComponent<UniversalAdditionalCameraData>();
                if (data == null)
                    data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                data.renderShadows = true;
                data.antialiasing = AntialiasingMode.None;

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.antiAliasing = 1;
                rt.Create();

                // 编辑模式下手动渲染时，VolumeManager 不一定已经更新过，
                // 不主动刷一次的话后处理（ACES/Bloom/曝光）不会生效。
                var volumeMask = new LayerMask { value = -1 };
                VolumeManager.instance.Update(cam.transform, volumeMask);

                cam.targetTexture = rt;
                cam.Render();

                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;
                cam.targetTexture = null;

                var full = Path.Combine(ProjectRoot, shot.Path.Replace('/', Path.DirectorySeparatorChar));
                File.WriteAllBytes(full, tex.EncodeToPNG());
                return true;
            }
            finally
            {
                if (rt != null)
                {
                    rt.Release();
                    Object.DestroyImmediate(rt);
                }

                if (tex != null)
                    Object.DestroyImmediate(tex);

                Object.DestroyImmediate(go);
            }
        }

        static void WriteResult(StringBuilder log)
        {
            try
            {
                File.WriteAllText(Path.Combine(ProjectRoot, ResultFile), log.ToString());
            }
            catch (Exception)
            {
                // 结果文件只用于调试，写失败就算了
            }
        }

        static void TryDeleteMarker()
        {
            try
            {
                var marker = Path.Combine(ProjectRoot, MarkerFile);
                if (File.Exists(marker))
                    File.Delete(marker);
            }
            catch (Exception)
            {
                // 删除失败不影响场景
            }
        }
    }
}
