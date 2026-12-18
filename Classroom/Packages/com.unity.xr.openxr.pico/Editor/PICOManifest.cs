using System;
using System.IO;
using System.Xml;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features;

namespace Unity.XR.OpenXR.Features.PICOSupport
{
    /// <summary>
    /// Adds the small set of PICO metadata required for an OpenXR application
    /// to be launched as a VR app by the PICO runtime.
    /// </summary>
    internal class PICOManifest : OpenXRFeatureBuildHooks
    {
        public override int callbackOrder => 1;
        public override Type featureType => typeof(PICOFeature);

        protected override void OnPreprocessBuildExt(BuildReport report) { }
        protected override void OnPostprocessBuildExt(BuildReport report) { }

        protected override void OnPostGenerateGradleAndroidProjectExt(string path)
        {
            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
                manifestPath = Path.Combine(path, "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
                return;

            var document = new XmlDocument();
            document.Load(manifestPath);

            var application = document.SelectSingleNode("/manifest/application") as XmlElement;
            if (application == null)
                return;

            SetMetaData(document, application, "pvr.app.type", "vr");
            SetMetaData(document, application, "pvr.sdk.version", "Unity OpenXR " + PICOFeature.SDKVersion);
            SetMetaData(document, application, "pxr.sdk.version_code", "5110");

            document.Save(manifestPath);
        }

        static void SetMetaData(XmlDocument document, XmlElement application, string name, string value)
        {
            const string androidNamespace = "http://schemas.android.com/apk/res/android";
            var nodes = application.SelectNodes("meta-data");
            if (nodes != null)
            {
                foreach (XmlNode node in nodes)
                {
                    var attribute = node.Attributes?["name"];
                    if (attribute != null && attribute.NamespaceURI == androidNamespace && attribute.Value == name)
                    {
                        attribute.Value = name;
                        var valueAttribute = node.Attributes?["value"];
                        if (valueAttribute != null)
                            valueAttribute.Value = value;
                        return;
                    }
                }
            }

            var metadata = document.CreateElement("meta-data");
            var nameAttribute = document.CreateAttribute("android", "name", androidNamespace);
            nameAttribute.Value = name;
            metadata.Attributes.Append(nameAttribute);
            var valueAttributeNew = document.CreateAttribute("android", "value", androidNamespace);
            valueAttributeNew.Value = value;
            metadata.Attributes.Append(valueAttributeNew);
            application.AppendChild(metadata);
        }
    }
}
