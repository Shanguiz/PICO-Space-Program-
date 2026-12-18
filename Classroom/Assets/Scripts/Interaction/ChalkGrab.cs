using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Feedback;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ClassroomVR
{
    /// <summary>
    /// Tracks whether the chalk is held and turns the controller trigger into
    /// drawing input. Drawing is only possible while this chalk is selected.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class ChalkGrab : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] XRGrabInteractable grabInteractable;
        [SerializeField] Transform tip;

        [Header("Drawing Input")]
        [SerializeField] InputActionReference leftDrawAction;
        [SerializeField] InputActionReference rightDrawAction;
        [SerializeField] bool allowKeyboardFallback = true;

        [Header("Appearance")]
        [SerializeField] Color strokeColor = Color.white;

        [Header("Mood")]
        [Tooltip("拿起这支粉笔时切换到的氛围。默认从 strokeColor 自动推导。")]
        [SerializeField] ChalkMood mood = ChalkMood.Yellow;
        [SerializeField] bool moodOverride = false;

        public ChalkMood Mood => mood;
        public bool IsHeld { get; private set; }
        public bool IsDrawing { get; private set; }
        public bool IsRightHand { get; private set; }
        public Transform Tip => tip;
        public XRGrabInteractable GrabInteractable => grabInteractable;

        IXRSelectInteractor m_CurrentInteractor;
        BlackboardDrawing m_ActiveBoard;

        void Awake()
        {
            if (grabInteractable == null)
                grabInteractable = GetComponent<XRGrabInteractable>();
            if (tip == null)
            {
                var tipObject = new GameObject("ChalkTip");
                tipObject.transform.SetParent(transform, false);
                tipObject.transform.localPosition = new Vector3(0f, -0.045f, 0f);
                tip = tipObject.transform;
            }
            // A small held prop is much more stable when it follows the
            // controller transform directly instead of going through
            // FixedUpdate/MovePosition (which can look steppy at 72 Hz).
            grabInteractable.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grabInteractable.throwOnDetach = false;

            var body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            var box = GetComponent<BoxCollider>();
            if (box != null)
                box.size = new Vector3(0.018f, 0.092f, 0.018f);

            IgnoreBlackboardCollisions();

            grabInteractable.selectEntered.AddListener(OnSelectEntered);
            grabInteractable.selectExited.AddListener(OnSelectExited);

            if (!moodOverride)
                mood = MoodFromColor(strokeColor);
        }

        void IgnoreBlackboardCollisions()
        {
            var chalkCollider = GetComponent<Collider>();
            if (chalkCollider == null)
                return;

            // The thin drawing surface and the board frame must not push a
            // kinematic chalk around while the tip is touching the board.
            var boards = BlackboardDrawing.Boards;
            if (boards.Count == 0)
            {
                var found = FindObjectsOfType<BlackboardDrawing>(true);
                for (int i = 0; i < found.Length; i++)
                    IgnoreBoardCollisions(chalkCollider, found[i]);
                return;
            }

            for (int i = 0; i < boards.Count; i++)
                IgnoreBoardCollisions(chalkCollider, boards[i]);
        }

        void IgnoreBoardCollisions(Collider chalkCollider, BlackboardDrawing board)
        {
            if (board == null || board.transform.parent == null)
                return;

            foreach (var boardCollider in board.transform.parent.GetComponentsInChildren<Collider>(true))
            {
                if (boardCollider != null && boardCollider != chalkCollider)
                    Physics.IgnoreCollision(chalkCollider, boardCollider, true);
            }
        }

        void OnEnable()
        {
            leftDrawAction?.action?.Enable();
            rightDrawAction?.action?.Enable();
        }

#if UNITY_EDITOR
        void Start()
        {
            // The XR Device Simulator controllers do not expose haptic
            // capabilities. Disable Editor-only haptics so XRI does not log
            // the harmless "Failed to get haptic capabilities" warning.
            foreach (var haptic in FindObjectsOfType<SimpleHapticFeedback>(true))
                haptic.enabled = false;
        }
#endif

        void OnDestroy()
        {
            if (grabInteractable != null)
            {
                grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
                grabInteractable.selectExited.RemoveListener(OnSelectExited);
            }
            EndStroke();
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            m_CurrentInteractor = args.interactorObject;
            IsHeld = true;
            IsRightHand = IsRightSide(m_CurrentInteractor);

            if (MoodDirector.Instance != null)
                MoodDirector.Instance.ApplyMood(mood);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            EndStroke();
            IsHeld = false;
            m_CurrentInteractor = null;
        }

        void Update()
        {
            if (!IsHeld || !ReadDrawPressed())
            {
                EndStroke();
                return;
            }

            if (!BlackboardDrawing.TryFindBoard(tip.position, out var board, out _))
            {
                EndStroke();
                return;
            }

            if (!IsDrawing || m_ActiveBoard != board)
            {
                EndStroke();
                if (board.BeginStroke(tip.position, strokeColor))
                {
                    m_ActiveBoard = board;
                    IsDrawing = true;
                }
                return;
            }

            if (!board.ContinueStroke(tip.position))
                EndStroke();
        }

        void EndStroke()
        {
            if (m_ActiveBoard != null)
                m_ActiveBoard.EndStroke();
            m_ActiveBoard = null;
            IsDrawing = false;
        }

        bool ReadDrawPressed()
        {
            bool pressed;
            if (IsRightHand)
                pressed = ReadAction(rightDrawAction) || ReadDevice(XRNode.RightHand);
            else
                pressed = ReadAction(leftDrawAction) || ReadDevice(XRNode.LeftHand);

            if (!pressed && allowKeyboardFallback && Keyboard.current != null)
                pressed = Keyboard.current.spaceKey.isPressed;

            return pressed;
        }

        static bool ReadAction(InputActionReference reference)
        {
            var action = reference != null ? reference.action : null;
            if (action == null)
                return false;
            if (!action.enabled)
                action.Enable();
            return action.IsPressed();
        }

        static bool ReadDevice(XRNode node)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid &&
                   device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool pressed) &&
                   pressed;
        }

        static bool IsRightSide(IXRSelectInteractor interactor)
        {
            if (interactor == null)
                return true;

            var current = interactor.transform;
            while (current != null)
            {
                var name = current.name;
                if (name.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                if (name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
                current = current.parent;
            }
            return true;
        }

        static ChalkMood MoodFromColor(Color c)
        {
            var moods = new[] { ChalkMood.White, ChalkMood.Pink, ChalkMood.Yellow, ChalkMood.Blue };
            var colors = new[]
            {
                new Color(1f, 1f, 1f),
                new Color(1f, 0.55f, 0.7f),
                new Color(1f, 0.86f, 0.35f),
                new Color(0.55f, 0.75f, 1f)
            };

            ChalkMood best = ChalkMood.Yellow;
            float bestDist = float.MaxValue;
            for (int i = 0; i < colors.Length; i++)
            {
                float dr = c.r - colors[i].r;
                float dg = c.g - colors[i].g;
                float db = c.b - colors[i].b;
                float dist = dr * dr + dg * dg + db * db;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = moods[i];
                }
            }
            return best;
        }

        public void Configure(Transform tipTransform, Color color,
            InputActionReference leftAction, InputActionReference rightAction)
        {
            tip = tipTransform;
            strokeColor = color;
            leftDrawAction = leftAction;
            rightDrawAction = rightAction;
        }
    }
}
