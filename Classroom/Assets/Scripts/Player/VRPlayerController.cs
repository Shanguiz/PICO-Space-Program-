using UnityEngine;

namespace ClassroomVR
{
    /// <summary>
    /// Keeps the XR rig at a safe classroom spawn point and restores it if the
    /// headset ever ends up below the floor.
    /// </summary>
    public class VRPlayerController : MonoBehaviour
    {
        [SerializeField] Transform head;
        [SerializeField] Vector3 spawnPosition = new Vector3(0f, 0f, 2.7f);
        [SerializeField] Vector3 spawnEulerAngles = new Vector3(0f, 180f, 0f);
        [SerializeField] bool resetWhenBelowFloor = true;
        [SerializeField] float minimumHeadHeight = -0.5f;

        CharacterController m_CharacterController;

        void Awake()
        {
            m_CharacterController = GetComponent<CharacterController>();
            if (head == null)
            {
                var camera = GetComponentInChildren<Camera>(true);
                if (camera != null)
                    head = camera.transform;
            }
            ApplySpawn();
        }

        void Update()
        {
            if (!resetWhenBelowFloor || head == null)
                return;
            if (head.position.y < minimumHeadHeight)
                ApplySpawn();
        }

        public void ApplySpawn()
        {
            bool controllerWasEnabled = m_CharacterController != null && m_CharacterController.enabled;
            if (controllerWasEnabled)
                m_CharacterController.enabled = false;
            transform.SetPositionAndRotation(spawnPosition, Quaternion.Euler(spawnEulerAngles));
            if (controllerWasEnabled)
                m_CharacterController.enabled = true;
        }
    }
}
