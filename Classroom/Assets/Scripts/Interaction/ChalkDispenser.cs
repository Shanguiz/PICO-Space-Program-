using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ClassroomVR
{
    /// <summary>
    /// Keeps the chalk tray stocked. Every time a chalk is selected, a fresh
    /// copy of it is placed back on the tray, so the user can always pick up
    /// another chalk. A cap prevents runaway object creation.
    /// </summary>
    public class ChalkDispenser : MonoBehaviour
    {
        [SerializeField] int maxChalks = 12;

        sealed class Slot
        {
            public Transform anchor;
            public GameObject current;
            public GameObject template;
        }

        readonly List<Slot> m_Slots = new List<Slot>();
        readonly List<GameObject> m_AllChalks = new List<GameObject>();
        bool m_Initialized;

        void Start()
        {
            Initialize();
        }

        void Initialize()
        {
            if (m_Initialized)
                return;
            m_Initialized = true;

            foreach (Transform anchor in transform)
            {
                var chalk = anchor.GetComponentInChildren<ChalkGrab>(true);
                if (chalk == null)
                    continue;

                var slot = new Slot
                {
                    anchor = anchor,
                    current = chalk.gameObject,
                    template = chalk.gameObject
                };
                m_Slots.Add(slot);
                RegisterChalk(chalk.gameObject, slot);
            }
        }

        void RegisterChalk(GameObject chalk, Slot slot)
        {
            var grab = chalk.GetComponent<XRGrabInteractable>();
            if (grab != null)
                grab.selectEntered.AddListener(_ => OnChalkTaken(slot, chalk));

            if (!m_AllChalks.Contains(chalk))
                m_AllChalks.Add(chalk);
        }

        void OnChalkTaken(Slot slot, GameObject chalk)
        {
            if (slot.current != chalk)
                return;

            slot.template = chalk;
            slot.current = null;
            SpawnReplacement(slot);
        }

        void SpawnReplacement(Slot slot)
        {
            if (slot.template == null || slot.anchor == null)
                return;

            var clone = Instantiate(slot.template, slot.anchor);
            clone.name = slot.template.name + "_Respawn";
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;

            var body = clone.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.isKinematic = false;
                body.useGravity = true;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.interpolation = RigidbodyInterpolation.None;
            }

            clone.SetActive(true);
            slot.current = clone;
            RegisterChalk(clone, slot);
            TrimOldChalks();
        }

        void TrimOldChalks()
        {
            while (m_AllChalks.Count > Mathf.Max(4, maxChalks))
            {
                GameObject victim = null;
                for (int i = 0; i < m_AllChalks.Count; i++)
                {
                    var candidate = m_AllChalks[i];
                    if (candidate == null)
                    {
                        victim = null;
                        m_AllChalks.RemoveAt(i);
                        i--;
                        continue;
                    }

                    var grab = candidate.GetComponent<XRGrabInteractable>();
                    if (grab != null && grab.isSelected)
                        continue;

                    bool isInSlot = false;
                    for (int s = 0; s < m_Slots.Count; s++)
                    {
                        if (m_Slots[s].current == candidate)
                        {
                            isInSlot = true;
                            break;
                        }
                    }
                    if (isInSlot)
                        continue;

                    victim = candidate;
                    break;
                }

                if (victim == null)
                    break;

                m_AllChalks.Remove(victim);
                Destroy(victim);
            }
        }

#if UNITY_EDITOR
        public int DebugSlotCount => m_Slots.Count;
        public int DebugActiveChalkCount => m_AllChalks.Count;

        public void DebugInitialize()
        {
            Initialize();
        }

        public void DebugRespawn(int slotIndex)
        {
            Initialize();
            if (slotIndex < 0 || slotIndex >= m_Slots.Count)
                return;

            var slot = m_Slots[slotIndex];
            if (slot.current != null)
                slot.template = slot.current;
            SpawnReplacement(slot);
        }
#endif
    }
}
