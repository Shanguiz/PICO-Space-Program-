using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace ClassroomVR
{
    /// <summary>
    /// 桌面测试场景（Classroom_VR_Desktop）的移动修正：
    ///
    ///   1. 取消 Q/E 上下移动 —— 禁用 XR Device Simulator 的 Keyboard Y Translate，
    ///      只保留 WASD 水平移动。
    ///
    ///   2. 修复穿墙 —— XR Device Simulator 的"身体移动"直接改头显/手柄 transform，
    ///      绕过 CharacterController 碰撞，所以会穿墙。这里在 LateUpdate 里把头显
    ///      （相机）的世界坐标钳制在教室边界内。头显是移动的"源"，XROrigin 会跟随它，
    ///      因此钳制头显就能同时约束整个角色的活动范围。
    ///
    /// 只在检测到 XR Device Simulator（即桌面测试场景）时自动创建；VR 真机场景不生效。
    /// </summary>
    public class DesktopMovement : MonoBehaviour
    {
        [Tooltip("头显可活动的最小/最大边界（教室内部，已减去碰撞半径余量）。")]
        [SerializeField] Vector3 minBounds = new Vector3(-4.7f, 0.1f, -3.7f);
        [SerializeField] Vector3 maxBounds = new Vector3(4.7f, 3.4f, 3.7f);

        Transform m_Head;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (Object.FindObjectOfType<XRDeviceSimulator>() == null)
                return;

            var go = new GameObject("DesktopMovement");
            go.AddComponent<DesktopMovement>();
        }

        void Start()
        {
            // 取消 Q/E 上下移动：禁用 XR Device Simulator 的 Keyboard Y Translate
            var sim = FindObjectOfType<XRDeviceSimulator>();
            if (sim != null && sim.keyboardYTranslateAction != null &&
                sim.keyboardYTranslateAction.action != null)
            {
                sim.keyboardYTranslateAction.action.Disable();
            }

            var cam = Camera.main;
            if (cam != null)
                m_Head = cam.transform;

            Debug.Log("[DesktopMovement] enabled, head=" + (m_Head != null));
        }

        void LateUpdate()
        {
            if (m_Head == null)
                return;

            var pos = m_Head.position;
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.y = Mathf.Clamp(pos.y, minBounds.y, maxBounds.y);
            pos.z = Mathf.Clamp(pos.z, minBounds.z, maxBounds.z);
            m_Head.position = pos;
        }
    }
}
