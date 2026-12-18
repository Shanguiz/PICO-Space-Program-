using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClassroomVR
{
    /// <summary>
    /// Receives the chalk tip position and records persistent chalk strokes on
    /// a flat blackboard surface. Strokes are pooled LineRenderers so no
    /// GameObjects are created while the user is drawing.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class BlackboardDrawing : MonoBehaviour
    {
        [Header("Surface")]
        [SerializeField] Transform surface;
        [SerializeField] LayerMask surfaceMask = 1 << 6;
        [SerializeField] float contactRadius = 0.025f;
        [SerializeField] float surfaceOffset = 0.008f;
        [SerializeField] float edgePadding = 0.06f;

        [Header("Brush")]
        [SerializeField] float brushWidth = 0.014f;
        [SerializeField] float minPointDistance = 0.003f;
        [SerializeField] int maxStrokes = 24;
        [SerializeField] int maxPointsPerStroke = 1600;

        [Header("Rendering")]
        [SerializeField] Material lineMaterial;
        [SerializeField] Color defaultColor = Color.white;

        static readonly List<BlackboardDrawing> s_Boards = new List<BlackboardDrawing>();

        public static IReadOnlyList<BlackboardDrawing> Boards => s_Boards;

        BoxCollider m_SurfaceCollider;
        readonly Collider[] m_Overlaps = new Collider[8];
        readonly Dictionary<Color32, Material> m_LineMaterials = new Dictionary<Color32, Material>();
        Stroke[] m_Strokes;
        Stroke m_ActiveStroke;
        int m_NextStroke;
        Vector3 m_LastPoint;

        sealed class Stroke
        {
            public LineRenderer line;
            public int pointCount;
        }

        public int StrokeCount
        {
            get
            {
                if (m_Strokes == null) return 0;
                int count = 0;
                for (int i = 0; i < m_Strokes.Length; i++)
                {
                    if (m_Strokes[i].line != null && m_Strokes[i].pointCount > 0)
                        count++;
                }
                return count;
            }
        }

        void OnEnable()
        {
            if (!s_Boards.Contains(this))
                s_Boards.Add(this);
        }

        void OnDisable()
        {
            s_Boards.Remove(this);
        }

        void Awake()
        {
            if (surface == null)
                surface = transform;
            m_SurfaceCollider = GetComponent<BoxCollider>();
            if (surfaceMask.value == 0)
                surfaceMask = 1 << gameObject.layer;

            // The thin drawing surface is a raycast target, not a physical wall.
            Physics.IgnoreLayerCollision(gameObject.layer, 0, true);
            Physics.IgnoreLayerCollision(gameObject.layer, 2, true);

            BuildStrokePool();
        }

        void BuildStrokePool()
        {
            m_Strokes = new Stroke[Mathf.Max(1, maxStrokes)];
            for (int i = 0; i < m_Strokes.Length; i++)
            {
                var strokeObject = new GameObject($"ChalkStroke_{i:00}");
                strokeObject.layer = gameObject.layer;
                strokeObject.transform.SetParent(surface, false);
                strokeObject.transform.localPosition = Vector3.zero;
                strokeObject.transform.localRotation = Quaternion.identity;
                strokeObject.transform.localScale = Vector3.one;

                var line = strokeObject.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.numCapVertices = 4;
                line.numCornerVertices = 4;
                line.widthMultiplier = brushWidth;
                line.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
                line.generateLightingData = false;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off;
                line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.sharedMaterial = GetLineMaterial(defaultColor);
                line.positionCount = 0;
                line.enabled = false;

                m_Strokes[i] = new Stroke { line = line, pointCount = 0 };
            }
        }

        public bool BeginStroke(Vector3 tipWorldPosition, Color color)
        {
            if (!TryGetSurfacePoint(tipWorldPosition, out var localPoint))
                return false;

            EndStroke();

            var stroke = m_Strokes[m_NextStroke];
            m_NextStroke = (m_NextStroke + 1) % m_Strokes.Length;

            stroke.pointCount = 0;
            stroke.line.positionCount = 0;
            stroke.line.sharedMaterial = GetLineMaterial(color);
            stroke.line.startColor = color;
            stroke.line.endColor = color;
            stroke.line.enabled = true;
            AppendPoint(stroke, localPoint);
            m_ActiveStroke = stroke;
            return true;
        }

        public bool ContinueStroke(Vector3 tipWorldPosition)
        {
            if (m_ActiveStroke == null)
                return false;

            if (!TryGetSurfacePoint(tipWorldPosition, out var localPoint))
            {
                EndStroke();
                return false;
            }

            if (m_ActiveStroke.pointCount >= maxPointsPerStroke)
                return true;

            if ((localPoint - m_LastPoint).sqrMagnitude < minPointDistance * minPointDistance)
                return true;

            AppendPoint(m_ActiveStroke, localPoint);
            return true;
        }

        public void EndStroke()
        {
            m_ActiveStroke = null;
        }

        public static bool TryFindBoard(Vector3 tipWorldPosition, out BlackboardDrawing board, out Vector3 localPoint)
        {
            for (int i = 0; i < s_Boards.Count; i++)
            {
                var candidate = s_Boards[i];
                if (candidate == null)
                    continue;
                if (candidate.TryGetSurfacePoint(tipWorldPosition, out localPoint))
                {
                    board = candidate;
                    return true;
                }
            }

            board = null;
            localPoint = default;
            return false;
        }

        public static void ClearAll()
        {
            for (int i = 0; i < s_Boards.Count; i++)
            {
                if (s_Boards[i] != null)
                    s_Boards[i].ClearBoard();
            }
        }

        public void ClearBoard()
        {
            if (m_Strokes == null)
                return;

            EndStroke();
            for (int i = 0; i < m_Strokes.Length; i++)
            {
                var stroke = m_Strokes[i];
                stroke.pointCount = 0;
                if (stroke.line != null)
                {
                    stroke.line.positionCount = 0;
                    stroke.line.enabled = false;
                }
            }
        }

        void AppendPoint(Stroke stroke, Vector3 localPoint)
        {
            stroke.line.positionCount = stroke.pointCount + 1;
            stroke.line.SetPosition(stroke.pointCount, localPoint);
            stroke.pointCount++;
            m_LastPoint = localPoint;
        }

        public bool TryGetSurfacePoint(Vector3 tipWorldPosition, out Vector3 localPoint)
        {
            localPoint = default;
            if (m_SurfaceCollider == null)
                return false;

            int hitCount = Physics.OverlapSphereNonAlloc(
                tipWorldPosition, contactRadius, m_Overlaps, surfaceMask, QueryTriggerInteraction.Ignore);

            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                var hit = m_Overlaps[i];
                if (hit == null)
                    continue;
                if (hit != m_SurfaceCollider && !hit.transform.IsChildOf(surface))
                    continue;
                found = true;
                break;
            }

            if (!found)
                return false;

            var rawLocal = surface.InverseTransformPoint(tipWorldPosition);
            var size = m_SurfaceCollider.size;
            float halfX = Mathf.Max(0.01f, size.x * 0.5f - edgePadding);
            float halfY = Mathf.Max(0.01f, size.y * 0.5f - edgePadding);

            if (Mathf.Abs(rawLocal.x) > halfX || Mathf.Abs(rawLocal.y) > halfY)
                return false;
            if (Mathf.Abs(rawLocal.z) > contactRadius * 2f)
                return false;

            localPoint = new Vector3(
                Mathf.Clamp(rawLocal.x, -halfX, halfX),
                Mathf.Clamp(rawLocal.y, -halfY, halfY),
                surfaceOffset);
            return true;
        }

        Material GetLineMaterial(Color color)
        {
            var key = (Color32)color;
            if (m_LineMaterials.TryGetValue(key, out var cached))
                return cached;

            Material material;
            if (lineMaterial != null)
            {
                material = new Material(lineMaterial) { name = $"ChalkLine_{key.r}_{key.g}_{key.b}" };
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    shader = Shader.Find("Unlit/Color");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                material = new Material(shader) { name = $"ChalkLine_{key.r}_{key.g}_{key.b}" };
            }

            ApplyColor(material, color);
            m_LineMaterials[key] = material;
            return material;
        }

        void OnDestroy()
        {
            s_Boards.Remove(this);
            foreach (var material in m_LineMaterials.Values)
            {
                if (material != null)
                    Destroy(material);
            }
            m_LineMaterials.Clear();
        }

        static void ApplyColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            material.renderQueue = 3000;
        }

        void OnValidate()
        {
            contactRadius = Mathf.Max(0.005f, contactRadius);
            surfaceOffset = Mathf.Max(0.002f, surfaceOffset);
            edgePadding = Mathf.Max(0f, edgePadding);
            brushWidth = Mathf.Max(0.001f, brushWidth);
            minPointDistance = Mathf.Max(0.0005f, minPointDistance);
            maxStrokes = Mathf.Clamp(maxStrokes, 1, 64);
            maxPointsPerStroke = Mathf.Clamp(maxPointsPerStroke, 2, 4096);
        }
    }
}
