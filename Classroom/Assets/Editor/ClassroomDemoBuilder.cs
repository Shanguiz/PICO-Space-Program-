using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClassroomVR;
using TMPro;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace ClassroomVR.EditorTools
{
    public static class ClassroomDemoBuilder
    {
        public const string ScenePath = "Assets/Scenes/Classroom_VR.unity";
        const string InputActionsPath =
            "Assets/Samples/XR Interaction Toolkit/3.1.2/Starter Assets/XRI Default Input Actions.inputactions";
        const string RoomPrefab = "Assets/JP_School classroom_V2/Prefabs/classroom01_8x10x3.5m.prefab";
        const string BoardPrefab = "Assets/JP_School classroom_V2/Prefabs/blackboard01_1.prefab";
        const string PlatformPrefab = "Assets/JP_School classroom_V2/Prefabs/platform01_1.prefab";
        const string DeskPrefab = "Assets/JP_School classroom_V2/Prefabs/desk02_1.prefab";
        const string ChairPrefab = "Assets/JP_School classroom_V2/Prefabs/chair01_1.prefab";
        const string TeacherDeskPrefab = "Assets/JP_School classroom_V2/Prefabs/desk01_1.prefab";
        const string ClockPrefab = "Assets/JP_School classroom_V2/Prefabs/clock01.prefab";
        const string WhiteChalkPrefab = "Assets/JP_School classroom_V2/Prefabs/chalk01_white.prefab";
        const string YellowChalkPrefab = "Assets/JP_School classroom_V2/Prefabs/chalk01_yellow.prefab";
        const string XrOriginPrefab =
            "Assets/Samples/XR Interaction Toolkit/3.1.2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

        const int BlackboardLayer = 6;

        static Material s_DarkMaterial;
        static Material s_RedMaterial;
        static Material s_BlueMaterial;
        static Material s_BoardGreenMaterial;
        static Material s_EmissiveMaterial;
        static Material s_ChalkLineMaterial;

        [MenuItem("Tools/Classroom VR/Build Demo Scene")]
        public static void BuildFromMenu()
        {
            BuildScene();
        }

        public static void BuildFromCommandLine()
        {
            BuildScene();
        }

        public static void BuildScene()
        {
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Materials/Classroom");
            LoadSimpleMaterials();
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Could not switch the project to the Android build target.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureRenderSettings();

            var environment = new GameObject("Classroom");
            var room = InstantiatePrefab(RoomPrefab, environment.transform, "Classroom_Room",
                Vector3.zero, Quaternion.identity);
            ConvertMaterials(room);
            AddRoomCollision(room);
            MarkStatic(room);

            // The room wall has a wide recess for a blackboard. Fill it with a
            // dark board panel, then put two provided blackboard prefabs in
            // front. The left board is the drawable surface; the right one
            // holds the chalk tray and clear control.
            var boardBackdrop = CreateBox(environment.transform, "Blackboard_Backdrop",
                new Vector3(0f, 1.62f, -3.55f), new Vector3(9.4f, 2.85f, 0.05f), s_BoardGreenMaterial, true);
            MarkStatic(boardBackdrop);

            var leftBoard = InstantiatePrefab(BoardPrefab, environment.transform, "Blackboard_Left",
                new Vector3(-2.27f, 1.05f, -3.50f), Quaternion.identity);
            ConvertMaterials(leftBoard);
            CreateBlackboardSurface(leftBoard);
            MarkStatic(leftBoard);

            var rightBoard = InstantiatePrefab(BoardPrefab, environment.transform, "Blackboard_Right",
                new Vector3(2.27f, 1.05f, -3.50f), Quaternion.identity);
            ConvertMaterials(rightBoard);
            var rightDrawing = CreateBlackboardSurface(rightBoard);
            MarkStatic(rightBoard);

            var platform = InstantiatePrefab(PlatformPrefab, environment.transform, "Teacher_Platform",
                new Vector3(0f, 0f, -3.25f), Quaternion.identity);
            ConvertMaterials(platform);
            AddBoxColliderFromRenderers(platform);
            MarkStatic(platform);

            var teacherDesk = InstantiatePrefab(TeacherDeskPrefab, environment.transform, "Teacher_Desk",
                new Vector3(-3.55f, 0f, -2.55f), Quaternion.Euler(0f, 90f, 0f));
            ConvertMaterials(teacherDesk);
            AddBoxColliderFromRenderers(teacherDesk);
            MarkStatic(teacherDesk);

            BuildStudentFurniture(environment.transform);
            BuildLights(environment.transform);
            BuildCeilingLamps(environment.transform);
            BuildChalkStation(environment.transform);
            BuildClearButton(environment.transform, rightDrawing);
            BuildInstructionSign(environment.transform);
            BuildSpawnPad(environment.transform);
            BuildClock(environment.transform);

            var xrManager = new GameObject("XR Interaction Manager");
            xrManager.AddComponent<XRInteractionManager>();

            var xrOrigin = InstantiatePrefab(XrOriginPrefab, null, "XR Origin (XR Rig)",
                new Vector3(0f, 0f, 3.05f), Quaternion.Euler(0f, 180f, 0f));
            SetupXrOrigin(xrOrigin);

            // 黄昏氛围：灯光、天空、雾、窗户、光柱、浮尘、后处理。
            // 放在 XR Origin 之后，因为相机后处理也在这里开启。
            DuskAtmosphereBuilder.Apply(scene);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            SetupAndroidPlayerSettings();
            SetupOpenXrFeatures();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"CLASSROOM_SCENE_OK {ScenePath}");
        }

        static void ConfigureRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.50f, 0.51f, 0.52f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 0.4f;
        }

        static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != scenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void BuildStudentFurniture(Transform parent)
        {
            float[] columns = { -2.55f, 0f, 2.55f };
            float[] rows = { -0.55f, 0.9f };
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < columns.Length; col++)
                {
                    var desk = InstantiatePrefab(DeskPrefab, parent, $"Desk_{row}_{col}",
                        new Vector3(columns[col], 0f, rows[row]), Quaternion.identity);
                    ConvertMaterials(desk);
                    AddBoxColliderFromRenderers(desk);
                    MarkStatic(desk);

                    var chair = InstantiatePrefab(ChairPrefab, parent, $"Chair_{row}_{col}",
                        new Vector3(columns[col], 0f, rows[row] + 0.62f), Quaternion.Euler(0f, 180f, 0f));
                    ConvertMaterials(chair);
                    AddBoxColliderFromRenderers(chair);
                    MarkStatic(chair);
                }
            }
        }

        static void BuildLights(Transform parent)
        {
            var directional = new GameObject("Directional Light");
            directional.transform.SetParent(parent, false);
            directional.transform.rotation = Quaternion.Euler(35f, 200f, 0f);
            var light = directional.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.95f, 0.86f);
            light.intensity = 0.8f;
            light.shadows = LightShadows.None;

            CreatePointLight(parent, "Ceiling Light A", new Vector3(-2.4f, 3.25f, 0.2f));
            CreatePointLight(parent, "Ceiling Light B", new Vector3(2.4f, 3.25f, 0.2f));
        }

        static void CreatePointLight(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 6.5f;
            light.intensity = 3.2f;
            light.color = new Color(1f, 0.93f, 0.8f);
            light.shadows = LightShadows.None;
        }

        static void BuildCeilingLamps(Transform parent)
        {
            float[] x = { -2.4f, 0f, 2.4f };
            for (int i = 0; i < x.Length; i++)
            {
                var lamp = CreateBox(parent, $"Ceiling_Lamp_{i}", new Vector3(x[i], 3.44f, 0.2f),
                    new Vector3(0.85f, 0.035f, 0.28f), s_EmissiveMaterial, false);
                lamp.transform.localRotation = Quaternion.identity;
            }
        }

        static void BuildClock(Transform parent)
        {
            var clock = InstantiatePrefab(ClockPrefab, parent, "Clock",
                new Vector3(0f, 2.55f, 3.76f), Quaternion.Euler(0f, 180f, 0f));
            ConvertMaterials(clock);
            MarkStatic(clock);
        }

        static void BuildSpawnPad(Transform parent)
        {
            var pad = CreateBox(parent, "Spawn_Pad", new Vector3(0f, 0.012f, 3.05f),
                new Vector3(0.9f, 0.015f, 0.9f), s_BlueMaterial, false);
            pad.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
        }

        static BlackboardDrawing CreateBlackboardSurface(GameObject board)
        {
            var bounds = GetCombinedWorldBounds(board);
            var localCenter = board.transform.InverseTransformPoint(bounds.center);
            var localSize = board.transform.InverseTransformVector(bounds.size);
            localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));

            AddBoxCollider(board, localCenter, localSize);
            MarkStatic(board);

            var surface = new GameObject("DrawingSurface");
            surface.layer = BlackboardLayer;
            surface.transform.SetParent(board.transform, false);
            surface.transform.localPosition = new Vector3(
                localCenter.x,
                localCenter.y,
                localCenter.z + localSize.z * 0.5f + 0.004f);
            surface.transform.localRotation = Quaternion.identity;
            surface.transform.localScale = Vector3.one;

            var surfaceCollider = surface.AddComponent<BoxCollider>();
            surfaceCollider.size = new Vector3(
                Mathf.Max(0.2f, localSize.x - 0.22f),
                Mathf.Max(0.2f, localSize.y - 0.18f),
                0.008f);
            surfaceCollider.center = Vector3.zero;

            var drawing = surface.AddComponent<BlackboardDrawing>();
            var so = new SerializedObject(drawing);
            so.FindProperty("surface").objectReferenceValue = surface.transform;
            so.FindProperty("surfaceMask").intValue = 1 << BlackboardLayer;
            so.FindProperty("brushWidth").floatValue = 0.014f;
            so.FindProperty("lineMaterial").objectReferenceValue = GetChalkLineMaterial();
            so.ApplyModifiedPropertiesWithoutUndo();

            return drawing;
        }

        static void BuildChalkStation(Transform parent)
        {
            var tray = CreateBox(parent, "Chalk_Tray", new Vector3(2.82f, 1.12f, -3.35f),
                new Vector3(0.55f, 0.04f, 0.16f), s_DarkMaterial, true);
            MarkStatic(tray);

            var dispenserRoot = new GameObject("Chalk_Dispenser");
            dispenserRoot.transform.SetParent(parent, false);
            dispenserRoot.transform.localPosition = new Vector3(2.82f, 1.12f, -3.35f);
            dispenserRoot.AddComponent<ChalkDispenser>();

            var leftAction = FindActionReference("XRI Left Interaction", "Activate");
            var rightAction = FindActionReference("XRI Right Interaction", "Activate");

            string[] chalkPrefabs =
            {
                WhiteChalkPrefab,
                "Assets/JP_School classroom_V2/Prefabs/chalk01_pink.prefab",
                YellowChalkPrefab,
                "Assets/JP_School classroom_V2/Prefabs/chalk01_blue.prefab"
            };
            Color[] colors =
            {
                Color.white,
                new Color(1f, 0.55f, 0.70f),
                new Color(1f, 0.86f, 0.35f),
                new Color(0.55f, 0.75f, 1f)
            };
            float[] slotX = { -0.21f, -0.07f, 0.07f, 0.21f };

            for (int i = 0; i < slotX.Length; i++)
            {
                var anchor = new GameObject($"Chalk_Slot_{i}");
                anchor.transform.SetParent(dispenserRoot.transform, false);
                anchor.transform.localPosition = new Vector3(slotX[i], 0.07f, 0f);
                CreateChalk(anchor.transform, chalkPrefabs[i], $"Chalk_{i}",
                    Vector3.zero, colors[i], leftAction, rightAction);
            }
        }

        static void CreateChalk(Transform parent, string prefabPath, string name, Vector3 localPosition,
            Color strokeColor, InputActionReference leftAction, InputActionReference rightAction)
        {
            var worldPosition = parent.TransformPoint(localPosition);
            var chalk = InstantiatePrefab(prefabPath, parent, name, worldPosition, Quaternion.identity);
            chalk.transform.localPosition = localPosition;
            chalk.transform.localRotation = Quaternion.identity;
            ConvertMaterials(chalk);

            var collider = chalk.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.018f, 0.092f, 0.018f);
            collider.center = Vector3.zero;

            var body = chalk.AddComponent<Rigidbody>();
            body.mass = 0.04f;
            body.drag = 0.15f;
            body.angularDrag = 0.2f;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var tip = new GameObject("ChalkTip");
            tip.transform.SetParent(chalk.transform, false);
            tip.transform.localPosition = new Vector3(0f, -0.045f, 0f);

            var attach = new GameObject("ChalkAttach");
            attach.transform.SetParent(chalk.transform, false);
            attach.transform.localPosition = new Vector3(0f, 0.032f, 0f);

            var grab = chalk.AddComponent<XRGrabInteractable>();
            grab.attachTransform = attach.transform;
            grab.useDynamicAttach = false;
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;

            var chalkGrab = chalk.AddComponent<ChalkGrab>();
            chalkGrab.Configure(tip.transform, strokeColor, leftAction, rightAction);
        }

        static void BuildClearButton(Transform parent, BlackboardDrawing drawing)
        {
            var button = CreateBox(parent, "Clear_Blackboard_Button", new Vector3(4.6f, 1.3f, -3.48f),
                new Vector3(0.24f, 0.12f, 0.07f), s_RedMaterial, true);
            MarkStatic(button);
            button.AddComponent<XRSimpleInteractable>();
            var clear = button.AddComponent<BlackboardClear>();
            var so = new SerializedObject(clear);
            so.FindProperty("drawing").objectReferenceValue = drawing;
            so.ApplyModifiedPropertiesWithoutUndo();

            CreateWorldText(parent, "Clear_Label", "CLEAR", new Vector3(4.6f, 1.44f, -3.41f),
                Quaternion.identity, 0.075f, new Color(1f, 0.9f, 0.9f));
        }

        static void BuildInstructionSign(Transform parent)
        {
            var panel = CreateBox(parent, "Instructions_Panel", new Vector3(-4.72f, 1.75f, -1.25f),
                new Vector3(0.04f, 0.8f, 1.7f), s_DarkMaterial, false);
            panel.transform.localRotation = Quaternion.identity;

            CreateWorldText(parent, "Instructions", "GRIP\npick up chalk\n\nTRIGGER\ndraw\n\nCLEAR\nwipe board",
                new Vector3(-4.69f, 1.75f, -1.25f), Quaternion.Euler(0f, 90f, 0f), 0.055f, Color.white);
        }

        static TextMeshPro CreateWorldText(Transform parent, string name, string content, Vector3 position,
            Quaternion rotation, float fontSize, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one * 0.11f;

            var text = go.AddComponent<TextMeshPro>();
            text.text = content;
            text.fontSize = fontSize / 0.11f;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.rectTransform.sizeDelta = new Vector2(8f, 3f);
            if (TMP_Settings.defaultFontAsset != null)
                text.font = TMP_Settings.defaultFontAsset;
            return text;
        }

        static void SetupXrOrigin(GameObject xrOrigin)
        {
            var camera = xrOrigin.GetComponentInChildren<Camera>(true);
            if (camera != null)
            {
                camera.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.035f, 0.04f, 0.055f);
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 60f;
                camera.stereoTargetEye = StereoTargetEyeMask.Both;
            }

            if (xrOrigin.GetComponent<AudioListener>() == null && camera != null)
                camera.gameObject.AddComponent<AudioListener>();

            var player = xrOrigin.AddComponent<VRPlayerController>();
            var so = new SerializedObject(player);
            so.FindProperty("head").objectReferenceValue = camera != null ? camera.transform : null;
            so.FindProperty("spawnPosition").vector3Value = new Vector3(0f, 0f, 3.05f);
            so.FindProperty("spawnEulerAngles").vector3Value = new Vector3(0f, 180f, 0f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetupAndroidPlayerSettings()
        {
            PlayerSettings.companyName = "DeepSeek Classroom Demo";
            PlayerSettings.productName = "Classroom VR";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.deepseek.classroomvr");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Android, ApiCompatibilityLevel.NET_Standard_2_0);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, true);
            QualitySettings.vSyncCount = 0;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        }

        static void SetupOpenXrFeatures()
        {
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null)
                throw new InvalidOperationException("Android OpenXR settings were not found.");

            var pico = FeatureHelpers.GetFeatureWithIdForBuildTarget(
                BuildTargetGroup.Android, PICOFeature.featureId);
            if (pico == null)
                throw new InvalidOperationException(
                    "PICO OpenXR feature was not discovered. Check Packages/com.unity.xr.openxr.pico.");

            var picoProfile = FeatureHelpers.GetFeatureWithIdForBuildTarget(
                BuildTargetGroup.Android, PICO4ControllerProfile.featureId);
            if (picoProfile == null)
                throw new InvalidOperationException("PICO4 controller profile was not discovered.");

            pico.enabled = true;
            picoProfile.enabled = true;

            // The OpenXR settings array is serialized privately. Use SerializedObject
            // so non-PICO interaction profiles and Meta/Oculus features stay off.
            var settingsObject = new SerializedObject(settings);
            var featuresProperty = settingsObject.FindProperty("features");
            if (featuresProperty != null && featuresProperty.isArray)
            {
                for (int i = 0; i < featuresProperty.arraySize; i++)
                {
                    var feature = featuresProperty.GetArrayElementAtIndex(i).objectReferenceValue as OpenXRFeature;
                    if (feature == null || feature == pico || feature == picoProfile)
                        continue;

                    var typeName = feature.GetType().Name;
                    if (feature is OpenXRInteractionFeature ||
                        typeName.IndexOf("MetaQuest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        typeName.IndexOf("Oculus", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        feature.enabled = false;
                        EditorUtility.SetDirty(feature);
                    }
                }
            }

            settingsObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(pico);
            EditorUtility.SetDirty(picoProfile);
            AssetDatabase.SaveAssets();
            Debug.Log($"OPENXR_PICO_OK feature={PICOFeature.featureId} profile={PICO4ControllerProfile.featureId}");
        }

        static InputActionReference FindActionReference(string mapName, string actionName)
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (asset == null)
                throw new FileNotFoundException("XRI input actions not found", InputActionsPath);

            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(InputActionsPath))
            {
                if (obj is InputActionReference reference && reference.action != null &&
                    reference.action.actionMap.name == mapName &&
                    reference.action.name == actionName)
                    return reference;
            }

            var map = asset.FindActionMap(mapName, false);
            var action = map?.FindAction(actionName, false);
            if (action == null)
                throw new InvalidOperationException($"Action {mapName}/{actionName} was not found.");

            var created = InputActionReference.Create(action);
            var path = $"Assets/Settings/{mapName.Replace(" ", "")}_{actionName}.asset";
            EnsureFolder("Assets/Settings");
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        static void AddRoomCollision(GameObject room)
        {
            var floor = room.transform.Find("floor");
            if (floor != null)
            {
                var collider = floor.gameObject.GetComponent<BoxCollider>();
                if (collider == null) collider = floor.gameObject.AddComponent<BoxCollider>();
                collider.center = new Vector3(0f, -0.05f, 0f);
                collider.size = new Vector3(10f, 0.1f, 8f);

                if (floor.GetComponent<TeleportationArea>() == null)
                    floor.gameObject.AddComponent<TeleportationArea>();
            }

            CreateInvisibleBox(room.transform, "Wall_Left", new Vector3(-4.9f, 1.75f, 0f),
                new Vector3(0.2f, 3.5f, 8f));
            CreateInvisibleBox(room.transform, "Wall_Right", new Vector3(4.9f, 1.75f, 0f),
                new Vector3(0.2f, 3.5f, 8f));
            CreateInvisibleBox(room.transform, "Wall_Front", new Vector3(0f, 1.75f, -3.9f),
                new Vector3(10f, 3.5f, 0.2f));
            CreateInvisibleBox(room.transform, "Wall_Back", new Vector3(0f, 1.75f, 3.9f),
                new Vector3(10f, 3.5f, 0.2f));
            CreateInvisibleBox(room.transform, "Ceiling_Collision", new Vector3(0f, 3.55f, 0f),
                new Vector3(10f, 0.1f, 8f));
        }

        static void CreateInvisibleBox(Transform parent, string name, Vector3 localPosition, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var collider = go.AddComponent<BoxCollider>();
            collider.size = size;
            go.layer = 2;
        }

        static void MarkStatic(GameObject root)
        {
            var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                        StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                try
                {
                    GameObjectUtility.SetStaticEditorFlags(transform.gameObject, flags);
                }
                catch (Exception)
                {
                    // Prefab instance children can reject static-flag overrides in some Unity versions.
                }
            }
        }

        static void ConvertMaterials(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null || material.shader == null)
                        continue;
                    if (material.shader.name != "Standard")
                        continue;
                    materials[i] = ConvertStandardMaterial(material);
                    changed = true;
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }
        }

        static Material ConvertStandardMaterial(Material original)
        {
            var originalPath = AssetDatabase.GetAssetPath(original);
            var safeName = Path.GetFileNameWithoutExtension(originalPath);
            if (string.IsNullOrEmpty(safeName))
                safeName = original.name;
            var guidPart = AssetDatabase.AssetPathToGUID(originalPath);
            if (string.IsNullOrEmpty(guidPart))
                guidPart = "default";
            var assetPath = $"Assets/Materials/Classroom/{safeName}_{guidPart.Substring(0, 6)}_URP.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null)
                return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader was not found.");

            var material = new Material(shader) { name = safeName + "_URP" };
            CopyTexture(original, material, "_MainTex", "_BaseMap");
            CopyTexture(original, material, "_BumpMap", "_BumpMap");
            CopyTexture(original, material, "_MetallicGlossMap", "_MetallicGlossMap");
            CopyTexture(original, material, "_OcclusionMap", "_OcclusionMap");
            CopyTexture(original, material, "_EmissionMap", "_EmissionMap");

            if (original.HasProperty("_Color"))
                material.SetColor("_BaseColor", original.GetColor("_Color"));
            if (original.HasProperty("_Glossiness"))
                material.SetFloat("_Smoothness", original.GetFloat("_Glossiness"));
            if (original.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", original.GetFloat("_Metallic"));
            if (original.HasProperty("_BumpScale"))
                material.SetFloat("_BumpScale", original.GetFloat("_BumpScale"));
            if (original.HasProperty("_OcclusionStrength"))
                material.SetFloat("_OcclusionStrength", original.GetFloat("_OcclusionStrength"));
            if (original.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", original.GetColor("_EmissionColor"));
            }
            if (original.HasProperty("_Cutoff"))
                material.SetFloat("_Cutoff", original.GetFloat("_Cutoff"));

            if (original.IsKeywordEnabled("_NORMALMAP"))
                material.EnableKeyword("_NORMALMAP");
            if (original.IsKeywordEnabled("_METALLICGLOSSMAP"))
                material.EnableKeyword("_METALLICGLOSSMAP");

            float mode = original.HasProperty("_Mode") ? original.GetFloat("_Mode") : 0f;
            if (mode >= 1f)
            {
                material.SetFloat("_AlphaClip", mode < 2f ? 1f : 0f);
                material.EnableKeyword("_ALPHATEST_ON");
            }
            if (mode >= 2f)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
                material.SetOverrideTag("RenderType", "Transparent");
            }
            else if (mode >= 1f)
            {
                material.renderQueue = 2450;
                material.SetOverrideTag("RenderType", "TransparentCutout");
            }

            material.enableInstancing = true;
            AssetDatabase.CreateAsset(material, assetPath);
            return material;
        }

        static void CopyTexture(Material original, Material target, string sourceProperty, string targetProperty)
        {
            if (!original.HasProperty(sourceProperty) || !target.HasProperty(targetProperty))
                return;
            var texture = original.GetTexture(sourceProperty);
            if (texture == null)
                return;
            target.SetTexture(targetProperty, texture);
            target.SetTextureScale(targetProperty, original.GetTextureScale(sourceProperty));
            target.SetTextureOffset(targetProperty, original.GetTextureOffset(sourceProperty));
        }

        static void AddBoxColliderFromRenderers(GameObject root)
        {
            if (root.GetComponent<Collider>() != null)
                return;
            var bounds = GetCombinedWorldBounds(root);
            var localCenter = root.transform.InverseTransformPoint(bounds.center);
            var localSize = root.transform.InverseTransformVector(bounds.size);
            localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));
            if (localSize.x < 0.02f) localSize.x = 0.02f;
            if (localSize.y < 0.02f) localSize.y = 0.02f;
            if (localSize.z < 0.02f) localSize.z = 0.02f;
            AddBoxCollider(root, localCenter, localSize);
        }

        static void AddBoxCollider(GameObject root, Vector3 center, Vector3 size)
        {
            var collider = root.GetComponent<BoxCollider>();
            if (collider == null)
                collider = root.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
        }

        static Bounds GetCombinedWorldBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(root.transform.position, Vector3.one * 0.1f);

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        static GameObject InstantiatePrefab(string path, Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new FileNotFoundException("Prefab not found", path);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.SetPositionAndRotation(position, rotation);

            if (parent != null)
                instance.transform.localPosition = parent.InverseTransformPoint(position);
            return instance;
        }

        static GameObject CreateBox(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            if (!keepCollider)
            {
                var collider = go.GetComponent<Collider>();
                if (collider != null)
                    UnityEngine.Object.DestroyImmediate(collider);
            }
            return go;
        }

        static Material GetChalkLineMaterial()
        {
            if (s_ChalkLineMaterial != null)
                return s_ChalkLineMaterial;
            const string path = "Assets/Materials/Classroom/ChalkLine.mat";
            s_ChalkLineMaterial = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (s_ChalkLineMaterial != null)
                return s_ChalkLineMaterial;

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            s_ChalkLineMaterial = new Material(shader) { name = "ChalkLine" };
            s_ChalkLineMaterial.SetColor("_BaseColor", Color.white);
            s_ChalkLineMaterial.SetColor("_Color", Color.white);
            s_ChalkLineMaterial.renderQueue = 3000;
            AssetDatabase.CreateAsset(s_ChalkLineMaterial, path);
            return s_ChalkLineMaterial;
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

        static Material GetSimpleMaterial(string name, Color color, bool emission)
        {
            var path = $"Assets/Materials/Classroom/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.2f);
            if (emission)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 2.2f);
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void LoadSimpleMaterials()
        {
            s_DarkMaterial = GetSimpleMaterial("Demo_Dark", new Color(0.08f, 0.09f, 0.1f), false);
            s_RedMaterial = GetSimpleMaterial("Demo_Red", new Color(0.65f, 0.05f, 0.05f), false);
            s_BlueMaterial = GetSimpleMaterial("Demo_Blue", new Color(0.08f, 0.2f, 0.55f), false);
            s_BoardGreenMaterial = GetSimpleMaterial("Demo_BoardGreen", new Color(0.075f, 0.2f, 0.12f), false);
            s_BoardGreenMaterial.SetFloat("_Smoothness", 0.1f);
            s_EmissiveMaterial = GetSimpleMaterial("Demo_CeilingLight", new Color(1f, 0.96f, 0.86f), true);
        }

    }
}


