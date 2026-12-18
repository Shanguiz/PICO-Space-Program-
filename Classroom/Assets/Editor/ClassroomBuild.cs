using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ClassroomVR.EditorTools
{
    public static class ClassroomBuild
    {
        const string ApkPath = "Build/ClassroomVR.apk";

        [MenuItem("Tools/Classroom VR/Build PICO APK")]
        public static void BuildApkFromMenu()
        {
            BuildApk();
        }

        public static void BuildApkFromCommandLine()
        {
            BuildApk();
        }

        public static void BuildApk()
        {
            ClassroomDemoBuilder.BuildScene();

            var fullPath = Path.GetFullPath(ApkPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? "Build");
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ClassroomDemoBuilder.ScenePath },
                locationPathName = fullPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new Exception($"APK build failed: {summary.result}, errors={summary.totalErrors}");

            Debug.Log($"APK_BUILD_OK {fullPath} size={summary.totalSize}");
        }
    }
}
