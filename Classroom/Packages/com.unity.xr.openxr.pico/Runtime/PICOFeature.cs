using UnityEngine.XR.OpenXR.Features;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace Unity.XR.OpenXR.Features.PICOSupport
{
    /// <summary>
    /// Minimal PICO OpenXR runtime feature used by the classroom demo.
    /// The PICO-provided OpenXR loader and the PICO4 controller interaction
    /// profile do the actual work; no platform service APIs are required.
    /// </summary>
#if UNITY_EDITOR
    [OpenXRFeature(
        UiName = "PICO Support",
        Desc = "Necessary to deploy a PICO compatible OpenXR application.",
        Company = "PICO",
        Version = SDKVersion,
        BuildTargetGroups = new[] { BuildTargetGroup.Android },
        CustomRuntimeLoaderBuildTargets = new[] { BuildTarget.Android },
        OpenxrExtensionStrings = "",
        FeatureId = featureId)]
#endif
    public class PICOFeature : OpenXRFeature
    {
        public const string featureId = "com.unity.openxr.feature.pico";
        public const string SDKVersion = "1.4.1";
    }
}

