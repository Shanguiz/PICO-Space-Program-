using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ClassroomVR
{
    /// <summary>
    /// Physical clear button placed next to the blackboard.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class BlackboardClear : MonoBehaviour
    {
        [SerializeField] BlackboardDrawing drawing;
        [SerializeField] UnityEvent onCleared;

        XRSimpleInteractable m_Interactable;

        void Awake()
        {
            m_Interactable = GetComponent<XRSimpleInteractable>();
            m_Interactable.selectEntered.AddListener(OnSelected);
            if (drawing == null)
                drawing = FindObjectOfType<BlackboardDrawing>();
        }

        void OnDestroy()
        {
            if (m_Interactable != null)
                m_Interactable.selectEntered.RemoveListener(OnSelected);
        }

        void OnSelected(SelectEnterEventArgs args)
        {
            Clear();
        }

        public void Clear()
        {
            if (drawing != null)
                drawing.ClearBoard();
            BlackboardDrawing.ClearAll();
            onCleared?.Invoke();
        }
    }
}
