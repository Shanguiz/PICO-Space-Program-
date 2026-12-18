using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClassroomVR.EditorTools
{
    public static class DesktopTestSceneBuilder
    {
        const string SimulatorPrefab =
            "Assets/Samples/XR Interaction Toolkit/3.1.2/XR Device Simulator/XRDeviceSimulator/XR Device Simulator.prefab";
        const string DesktopScenePath = "Assets/Scenes/Classroom_VR_Desktop.unity";

        [MenuItem("Tools/Classroom VR/Create Desktop Test Scene")]
        public static void CreateDesktopTestScene()
        {
            var simulatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPrefab);
            if (simulatorPrefab == null)
            {
                EditorUtility.DisplayDialog("XR Device Simulator missing",
                    "Import the XR Device Simulator sample from Package Manager first.", "OK");
                return;
            }

            var scene = EditorSceneManager.OpenScene(
                ClassroomDemoBuilder.ScenePath, OpenSceneMode.Single);

            var simulator = (GameObject)PrefabUtility.InstantiatePrefab(simulatorPrefab);
            simulator.name = "XR Device Simulator (Desktop Test)";
            simulator.transform.position = Vector3.zero;

            // Start the desktop test close to the blackboard so the simulated
            // controller can reach the chalk and the drawing surface quickly.
            var xrOrigin = Object.FindObjectOfType<XROrigin>();
            if (xrOrigin != null)
            {
                var testSpawn = new Vector3(0f, 0f, -1.8f);
                xrOrigin.transform.SetPositionAndRotation(testSpawn, Quaternion.Euler(0f, 180f, 0f));
                var player = xrOrigin.GetComponent<ClassroomVR.VRPlayerController>();
                if (player != null)
                {
                    var playerSettings = new SerializedObject(player);
                    playerSettings.FindProperty("spawnPosition").vector3Value = testSpawn;
                    playerSettings.FindProperty("spawnEulerAngles").vector3Value = new Vector3(0f, 180f, 0f);
                    playerSettings.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var camera = Camera.main;
            if (camera != null)
            {
                var so = new SerializedObject(simulator);
                var cameraTransform = so.FindProperty("m_CameraTransform");
                if (cameraTransform != null)
                    cameraTransform.objectReferenceValue = camera.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.SaveScene(scene, DesktopScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"DESKTOP_TEST_SCENE_OK {DesktopScenePath}");
        }
    }
}
