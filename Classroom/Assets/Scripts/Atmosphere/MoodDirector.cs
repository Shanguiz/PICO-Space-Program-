using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ClassroomVR
{
    /// <summary>
    /// 粉笔的颜色标识，对应四支粉笔（Chalk_0..3）。
    /// 顺序与场景里粉笔的 strokeColor 一一对应。
    /// </summary>
    public enum ChalkMood
    {
        White = 0,  // 白 —— 平静 · 空白 · 清晨
        Pink = 1,   // 粉 —— 温柔 · 怀念 · 心事
        Yellow = 2, // 黄 —— 温暖 · 当下（也是场景默认的黄昏状态）
        Blue = 3    // 蓝 —— 忧郁 · 回忆 · 雨夜
    }

    /// <summary>
    /// 一档"心情"对应的一整套环境参数（天空 / 太阳 / 吊灯 / 雾 / 环境光 / 后处理）。
    /// 所有 Color 字段一律存 linear 值（与 DuskAtmosphereBuilder 的 ToLinear 约定一致），
    /// 这样读写材质与灯光时无需再做色彩空间转换。
    /// </summary>
    [System.Serializable]
    public class MoodPalette
    {
        public string displayName = "Mood";

        [Header("Sky")]
        public Color skyZenith = Color.white;
        public Color skyMid = Color.white;
        public Color skyHorizon = Color.white;
        public Color skySun = Color.white;
        public Color skySilhouette = Color.black;

        [Header("Sun")]
        public Color sunColor = Color.white;
        public float sunIntensity = 2.7f;

        [Header("Lamps")]
        public Color lampColor = Color.white;

        [Header("Ambient / Fog")]
        public Color ambientColor = Color.white;
        public Color fogColor = Color.white;
        public float fogEnd = 42f;

        [Header("Post Process")]
        public Color colorFilter = Color.white;
        public float whiteBalanceTemp = 0f;
        public float whiteBalanceTint = 0f;
        public Color bloomTint = Color.white;
        public float bloomIntensity = 1f;
        public Color vignetteColor = Color.black;
        public float vignetteIntensity = 0.26f;

        [Header("Light Shafts")]
        public Color shaftTint = Color.white;
        public float shaftIntensity = 0.13f;

        [Header("Dust Particles")]
        public Color dustColor = Color.white;
        public float dustSpeed = 0.018f;       // 粒子基准速度
        public float dustGravity = -0.002f;    // 重力修正（负=缓升，正=下沉）
        public float dustTurbulence = 0.03f;   // 横向湍流幅度（决定轨迹的摆动）
        public float dustRise = 0.015f;        // 上升/下沉趋势（负=下坠）

        public static MoodPalette Lerp(MoodPalette a, MoodPalette b, float t)
        {
            var p = new MoodPalette();
            p.skyZenith = Color.Lerp(a.skyZenith, b.skyZenith, t);
            p.skyMid = Color.Lerp(a.skyMid, b.skyMid, t);
            p.skyHorizon = Color.Lerp(a.skyHorizon, b.skyHorizon, t);
            p.skySun = Color.Lerp(a.skySun, b.skySun, t);
            p.skySilhouette = Color.Lerp(a.skySilhouette, b.skySilhouette, t);
            p.sunColor = Color.Lerp(a.sunColor, b.sunColor, t);
            p.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            p.lampColor = Color.Lerp(a.lampColor, b.lampColor, t);
            p.ambientColor = Color.Lerp(a.ambientColor, b.ambientColor, t);
            p.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
            p.fogEnd = Mathf.Lerp(a.fogEnd, b.fogEnd, t);
            p.colorFilter = Color.Lerp(a.colorFilter, b.colorFilter, t);
            p.whiteBalanceTemp = Mathf.Lerp(a.whiteBalanceTemp, b.whiteBalanceTemp, t);
            p.whiteBalanceTint = Mathf.Lerp(a.whiteBalanceTint, b.whiteBalanceTint, t);
            p.bloomTint = Color.Lerp(a.bloomTint, b.bloomTint, t);
            p.bloomIntensity = Mathf.Lerp(a.bloomIntensity, b.bloomIntensity, t);
            p.vignetteColor = Color.Lerp(a.vignetteColor, b.vignetteColor, t);
            p.vignetteIntensity = Mathf.Lerp(a.vignetteIntensity, b.vignetteIntensity, t);
            p.shaftTint = Color.Lerp(a.shaftTint, b.shaftTint, t);
            p.shaftIntensity = Mathf.Lerp(a.shaftIntensity, b.shaftIntensity, t);
            p.dustColor = Color.Lerp(a.dustColor, b.dustColor, t);
            p.dustSpeed = Mathf.Lerp(a.dustSpeed, b.dustSpeed, t);
            p.dustGravity = Mathf.Lerp(a.dustGravity, b.dustGravity, t);
            p.dustTurbulence = Mathf.Lerp(a.dustTurbulence, b.dustTurbulence, t);
            p.dustRise = Mathf.Lerp(a.dustRise, b.dustRise, t);
            return p;
        }
    }

    /// <summary>
    /// 情绪导演：把"换粉笔"变成"换心情"。
    ///
    /// 拿起一支粉笔时，ChalkGrab 会调用 ApplyMood(mood)，整个教室的天空、
    /// 太阳、吊灯、雾、环境光与后处理会平滑过渡到该颜色对应的氛围。
    ///
    /// 场景加载后自动创建单例（零接线）；也可手动挂到任意 GameObject 上，
    /// 此时用 Inspector 里的 palettes 覆盖默认四档色板。
    /// </summary>
    public class MoodDirector : MonoBehaviour
    {
        public static MoodDirector Instance { get; private set; }

        [Tooltip("四档心情的完整参数（索引对应 ChalkMood 枚举）。留空则在启动时用内置默认值。")]
        [SerializeField] MoodPalette[] palettes;

        [Tooltip("切换氛围的过渡时长（秒）。")]
        [SerializeField] float transitionDuration = 3f;

        // ---- 运行时引用 ----
        Light m_Sun;
        Light[] m_Lamps;
        Material m_Sky;    // 天空材质（运行时实例，避免污染 asset）
        Material m_Vista;  // 窗洞外远景材质（运行时实例）
        Volume m_Volume;
        ColorAdjustments m_ColorAdj;
        WhiteBalance m_WhiteBalance;
        Bloom m_Bloom;
        Vignette m_Vignette;
        List<Material> m_ShaftMaterials;   // 光柱材质（运行时实例）
        ParticleSystem m_Dust;             // 浮尘粒子

        MoodPalette m_Current;
        Coroutine m_Transition;
        ChalkMood m_ActiveMood = ChalkMood.Yellow;

        // 天空 / 远景 shader 共用这组调色属性
        const string k_Zenith = "_DuskZenith";
        const string k_Mid = "_DuskMid";
        const string k_Horizon = "_DuskHorizon";
        const string k_Sun = "_DuskSunColor";
        const string k_Silhouette = "_DuskSilhouette";

        // ==================================================================
        // 生命周期
        // ==================================================================
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (Instance != null)
                return;

            var go = new GameObject("MoodDirector");
            DontDestroyOnLoad(go);
            go.AddComponent<MoodDirector>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureDefaultPalettes();
        }

        void Start()
        {
            CollectReferences();
            m_Current = CaptureCurrent();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ==================================================================
        // 公开接口
        // ==================================================================
        public void ApplyMood(ChalkMood mood)
        {
            ApplyMood(mood, transitionDuration);
        }

        public void ApplyMood(ChalkMood mood, float duration)
        {
            int index = (int)mood;
            if (palettes == null || index < 0 || index >= palettes.Length)
                return;

            var target = palettes[index];
            if (target == null)
                return;

            // 引用可能还没收集（例如 Awake 前被调用），补一次
            if (m_Sky == null && RenderSettings.skybox != null)
                CollectReferences();

            var from = CaptureCurrent();

            if (m_Transition != null)
                StopCoroutine(m_Transition);

            if (duration <= 0f)
            {
                ApplyValues(target);
                m_ActiveMood = mood;
                m_Current = CaptureCurrent();
                return;
            }

            m_Transition = StartCoroutine(Transition(from, target, duration, mood));
        }

        public ChalkMood ActiveMood => m_ActiveMood;

        // ==================================================================
        // 引用收集
        // ==================================================================
        void CollectReferences()
        {
            // 太阳：优先 RenderSettings.sun，找不到再找第一个启用的平行光
            m_Sun = RenderSettings.sun;
            if (m_Sun == null)
            {
                foreach (var l in FindObjectsOfType<Light>())
                {
                    if (l.type == LightType.Directional && l.enabled)
                    {
                        m_Sun = l;
                        break;
                    }
                }
            }

            // 吊灯：收集所有启用的点光，统一改色
            var lamps = new List<Light>();
            foreach (var l in FindObjectsOfType<Light>())
            {
                if (l.type == LightType.Point && l.enabled)
                    lamps.Add(l);
            }
            m_Lamps = lamps.ToArray();

            // 天空材质：实例化，避免运行时改到 asset
            if (RenderSettings.skybox != null)
            {
                m_Sky = new Material(RenderSettings.skybox) { name = "Mood_Sky_Runtime" };
                RenderSettings.skybox = m_Sky;
            }

            // 远景材质：renderer.material 首次访问会自动实例化，不会污染 sharedMaterial
            var backdrop = GameObject.Find("Dusk_Backdrop");
            if (backdrop != null)
            {
                var renderer = backdrop.GetComponent<Renderer>();
                if (renderer != null)
                    m_Vista = renderer.material;
            }

            // 后处理
            var volume = FindObjectOfType<Volume>();
            if (volume != null)
            {
                m_Volume = volume;
                var profile = volume.profile;
                if (profile != null)
                {
                    profile.TryGet(out m_ColorAdj);
                    profile.TryGet(out m_WhiteBalance);
                    profile.TryGet(out m_Bloom);
                    profile.TryGet(out m_Vignette);
                }
            }

            // 发光元素：收集光柱（Dusk Shaft）与光斑/光晕（Dusk Glow）的运行时材质实例。
            // 它们都有 _Tint，统一随心情变色；不依赖 GameObject.Find，避免找不到。
            m_ShaftMaterials = new List<Material>();
            foreach (var r in FindObjectsOfType<Renderer>())
            {
                if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null)
                    continue;
                var shaderName = r.sharedMaterial.shader.name;
                if (shaderName == "ClassroomVR/Dusk Shaft" || shaderName == "ClassroomVR/Dusk Glow")
                    m_ShaftMaterials.Add(r.material);
            }

            // 浮尘粒子
            var dust = GameObject.Find("Dust_Motes");
            if (dust != null)
                m_Dust = dust.GetComponent<ParticleSystem>();

            Debug.Log($"[MoodDirector] shafts={m_ShaftMaterials.Count} dust={(m_Dust != null)} " +
                      $"sun={(m_Sun != null)} lamps={(m_Lamps != null ? m_Lamps.Length : 0)} sky={(m_Sky != null)}");
        }

        // ==================================================================
        // 读写
        // ==================================================================
        MoodPalette CaptureCurrent()
        {
            var p = new MoodPalette();

            if (m_Sky != null)
            {
                p.skyZenith = m_Sky.GetColor(k_Zenith);
                p.skyMid = m_Sky.GetColor(k_Mid);
                p.skyHorizon = m_Sky.GetColor(k_Horizon);
                p.skySun = m_Sky.GetColor(k_Sun);
                p.skySilhouette = m_Sky.GetColor(k_Silhouette);
            }

            if (m_Sun != null)
            {
                p.sunColor = m_Sun.color;
                p.sunIntensity = m_Sun.intensity;
            }

            if (m_Lamps != null && m_Lamps.Length > 0)
                p.lampColor = m_Lamps[0].color;

            p.ambientColor = RenderSettings.ambientLight;
            p.fogColor = RenderSettings.fogColor;
            p.fogEnd = RenderSettings.fogEndDistance;

            if (m_ColorAdj != null) p.colorFilter = m_ColorAdj.colorFilter.value;
            if (m_WhiteBalance != null)
            {
                p.whiteBalanceTemp = m_WhiteBalance.temperature.value;
                p.whiteBalanceTint = m_WhiteBalance.tint.value;
            }
            if (m_Bloom != null)
            {
                p.bloomTint = m_Bloom.tint.value;
                p.bloomIntensity = m_Bloom.intensity.value;
            }
            if (m_Vignette != null)
            {
                p.vignetteColor = m_Vignette.color.value;
                p.vignetteIntensity = m_Vignette.intensity.value;
            }

            if (m_ShaftMaterials != null && m_ShaftMaterials.Count > 0 && m_ShaftMaterials[0] != null)
            {
                p.shaftTint = m_ShaftMaterials[0].GetColor("_Tint");
                p.shaftIntensity = m_ShaftMaterials[0].GetFloat("_Intensity");
            }

            if (m_Dust != null)
            {
                var main = m_Dust.main;
                var col = main.startColor.color;
                p.dustColor = col.linear;
                p.dustSpeed = main.startSpeed.constant;
                p.dustGravity = main.gravityModifier.constant;

                var vel = m_Dust.velocityOverLifetime;
                p.dustTurbulence = Mathf.Max(Mathf.Abs(vel.x.constantMin), Mathf.Abs(vel.x.constantMax));
                p.dustRise = vel.y.constantMax;
            }

            return p;
        }

        void ApplyValues(MoodPalette p)
        {
            if (m_Sky != null)
            {
                m_Sky.SetColor(k_Zenith, p.skyZenith);
                m_Sky.SetColor(k_Mid, p.skyMid);
                m_Sky.SetColor(k_Horizon, p.skyHorizon);
                m_Sky.SetColor(k_Sun, p.skySun);
                m_Sky.SetColor(k_Silhouette, p.skySilhouette);
            }

            if (m_Vista != null)
            {
                m_Vista.SetColor(k_Zenith, p.skyZenith);
                m_Vista.SetColor(k_Mid, p.skyMid);
                m_Vista.SetColor(k_Horizon, p.skyHorizon);
                m_Vista.SetColor(k_Sun, p.skySun);
                m_Vista.SetColor(k_Silhouette, p.skySilhouette);
            }

            if (m_Sun != null)
            {
                m_Sun.color = p.sunColor;
                m_Sun.intensity = p.sunIntensity;
            }

            if (m_Lamps != null)
            {
                for (int i = 0; i < m_Lamps.Length; i++)
                {
                    if (m_Lamps[i] != null)
                        m_Lamps[i].color = p.lampColor;
                }
            }

            RenderSettings.ambientLight = p.ambientColor;
            RenderSettings.fogColor = p.fogColor;
            RenderSettings.fogEndDistance = p.fogEnd;

            if (m_ColorAdj != null) m_ColorAdj.colorFilter.value = p.colorFilter;
            if (m_WhiteBalance != null)
            {
                m_WhiteBalance.temperature.value = p.whiteBalanceTemp;
                m_WhiteBalance.tint.value = p.whiteBalanceTint;
            }
            if (m_Bloom != null)
            {
                m_Bloom.tint.value = p.bloomTint;
                m_Bloom.intensity.value = p.bloomIntensity;
            }
            if (m_Vignette != null)
            {
                m_Vignette.color.value = p.vignetteColor;
                m_Vignette.intensity.value = p.vignetteIntensity;
            }

            // 发光元素（光柱 / 光斑 / 光晕）：统一改 _Tint 变色；光柱额外改强度
            if (m_ShaftMaterials != null)
            {
                for (int i = 0; i < m_ShaftMaterials.Count; i++)
                {
                    var mat = m_ShaftMaterials[i];
                    if (mat == null || mat.shader == null)
                        continue;

                    mat.SetColor("_Tint", p.shaftTint);

                    // 只有光柱（Dusk Shaft）改强度；光斑/光晕保持各自原强度，避免破坏层次
                    if (mat.shader.name == "ClassroomVR/Dusk Shaft")
                    {
                        bool isSoft = mat.name.IndexOf("Soft", System.StringComparison.OrdinalIgnoreCase) >= 0;
                        mat.SetFloat("_Intensity", p.shaftIntensity * (isSoft ? 0.45f : 1f));
                    }
                }
            }

            // 粒子：颜色 + 运动状态 + 轨迹（湍流/升降）
            if (m_Dust != null)
            {
                var main = m_Dust.main;
                var dustColor = p.dustColor.gamma; // linear -> sRGB 给粒子
                dustColor.a = 0.55f;
                main.startColor = new ParticleSystem.MinMaxGradient(dustColor);
                main.startSpeed = p.dustSpeed;
                main.gravityModifier = p.dustGravity;

                var vel = m_Dust.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-p.dustTurbulence, p.dustTurbulence);
                float yMin = Mathf.Min(p.dustRise * 0.3f, p.dustRise);
                float yMax = Mathf.Max(p.dustRise * 0.3f, p.dustRise);
                vel.y = new ParticleSystem.MinMaxCurve(yMin, yMax);
                vel.z = new ParticleSystem.MinMaxCurve(-p.dustTurbulence * 0.5f, p.dustTurbulence * 0.5f);
            }
        }

        IEnumerator Transition(MoodPalette from, MoodPalette to, float duration, ChalkMood mood)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                k = k * k * (3f - 2f * k); // smoothstep，起止更柔和
                ApplyValues(MoodPalette.Lerp(from, to, k));
                yield return null;
            }

            ApplyValues(to);
            m_ActiveMood = mood;
            m_Current = to;
            m_Transition = null;
        }

        // ==================================================================
        // 内置默认四档色板
        // ==================================================================
        static Color Lin(float r, float g, float b)
        {
            return new Color(r, g, b).linear;
        }

        void EnsureDefaultPalettes()
        {
            if (palettes != null && palettes.Length == 4)
                return;

            palettes = new MoodPalette[4];

            // 白 —— 平静 · 清晨 · 冷白
            palettes[0] = new MoodPalette
            {
                displayName = "白 · 平静",
                skyZenith = Lin(0.10f, 0.12f, 0.16f),
                skyMid = Lin(0.55f, 0.58f, 0.63f),
                skyHorizon = Lin(0.85f, 0.88f, 0.92f),
                skySun = Lin(1.00f, 0.99f, 0.98f),
                skySilhouette = Lin(0.12f, 0.14f, 0.17f),
                sunColor = Lin(0.93f, 0.95f, 1.00f),
                sunIntensity = 2.4f,
                lampColor = Lin(0.92f, 0.94f, 1.00f),
                ambientColor = Lin(0.30f, 0.32f, 0.36f),
                fogColor = Lin(0.62f, 0.65f, 0.70f),
                fogEnd = 46f,
                colorFilter = Lin(1.00f, 1.00f, 1.02f),
                whiteBalanceTemp = -6f,
                whiteBalanceTint = 1f,
                bloomTint = Lin(0.85f, 0.90f, 1.00f),
                bloomIntensity = 0.85f,
                vignetteColor = Lin(0.10f, 0.11f, 0.14f),
                vignetteIntensity = 0.20f,
                shaftTint = Lin(0.85f, 0.92f, 1.00f),
                shaftIntensity = 0.10f,
                dustColor = Lin(0.88f, 0.93f, 1.00f),
                dustSpeed = 0.008f,
                dustGravity = 0f,
                dustTurbulence = 0.005f,
                dustRise = 0.003f
            };

            // 粉 —— 温柔 · 怀念 · 暮色粉
            palettes[1] = new MoodPalette
            {
                displayName = "粉 · 怀念",
                skyZenith = Lin(0.12f, 0.07f, 0.15f),
                skyMid = Lin(0.38f, 0.18f, 0.30f),
                skyHorizon = Lin(0.98f, 0.50f, 0.58f),
                skySun = Lin(1.00f, 0.78f, 0.78f),
                skySilhouette = Lin(0.09f, 0.05f, 0.09f),
                sunColor = Lin(1.00f, 0.72f, 0.78f),
                sunIntensity = 2.4f,
                lampColor = Lin(1.00f, 0.78f, 0.82f),
                ambientColor = Lin(0.21f, 0.17f, 0.20f),
                fogColor = Lin(0.48f, 0.33f, 0.38f),
                fogEnd = 40f,
                colorFilter = Lin(1.00f, 0.96f, 0.98f),
                whiteBalanceTemp = 14f,
                whiteBalanceTint = 8f,
                bloomTint = Lin(1.00f, 0.82f, 0.86f),
                bloomIntensity = 1.10f,
                vignetteColor = Lin(0.14f, 0.08f, 0.11f),
                vignetteIntensity = 0.28f,
                shaftTint = Lin(1.00f, 0.80f, 0.85f),
                shaftIntensity = 0.12f,
                dustColor = Lin(1.00f, 0.85f, 0.90f),
                dustSpeed = 0.012f,
                dustGravity = -0.001f,
                dustTurbulence = 0.02f,
                dustRise = 0.008f
            };

            // 黄 —— 温暖 · 当下（与场景初始的黄昏状态一致）
            palettes[2] = new MoodPalette
            {
                displayName = "黄 · 温暖",
                skyZenith = Lin(0.055f, 0.070f, 0.150f),
                skyMid = Lin(0.300f, 0.180f, 0.320f),
                skyHorizon = Lin(1.000f, 0.420f, 0.160f),
                skySun = Lin(1.000f, 0.780f, 0.460f),
                skySilhouette = Lin(0.020f, 0.024f, 0.045f),
                sunColor = Lin(1.00f, 0.80f, 0.62f),
                sunIntensity = 2.7f,
                lampColor = Lin(1.00f, 0.72f, 0.45f),
                ambientColor = Lin(0.165f, 0.170f, 0.205f),
                fogColor = Lin(0.255f, 0.150f, 0.118f),
                fogEnd = 42f,
                colorFilter = Lin(1.00f, 0.97f, 0.93f),
                whiteBalanceTemp = 8f,
                whiteBalanceTint = -2f,
                bloomTint = Lin(1.00f, 0.82f, 0.62f),
                bloomIntensity = 1.00f,
                vignetteColor = Lin(0.10f, 0.06f, 0.05f),
                vignetteIntensity = 0.26f,
                shaftTint = Lin(1.00f, 0.74f, 0.44f),
                shaftIntensity = 0.13f,
                dustColor = Lin(1.00f, 0.90f, 0.75f),
                dustSpeed = 0.018f,
                dustGravity = -0.002f,
                dustTurbulence = 0.03f,
                dustRise = 0.015f
            };

            // 蓝 —— 忧郁 · 回忆 · 雨夜
            palettes[3] = new MoodPalette
            {
                displayName = "蓝 · 回忆",
                skyZenith = Lin(0.02f, 0.03f, 0.06f),
                skyMid = Lin(0.06f, 0.09f, 0.16f),
                skyHorizon = Lin(0.16f, 0.25f, 0.40f),
                skySun = Lin(0.55f, 0.70f, 1.00f),
                skySilhouette = Lin(0.01f, 0.015f, 0.03f),
                sunColor = Lin(0.55f, 0.68f, 0.95f),
                sunIntensity = 1.5f,
                lampColor = Lin(0.68f, 0.78f, 0.98f),
                ambientColor = Lin(0.08f, 0.10f, 0.15f),
                fogColor = Lin(0.10f, 0.14f, 0.20f),
                fogEnd = 32f,
                colorFilter = Lin(0.88f, 0.92f, 1.05f),
                whiteBalanceTemp = -18f,
                whiteBalanceTint = -2f,
                bloomTint = Lin(0.62f, 0.76f, 1.00f),
                bloomIntensity = 0.90f,
                vignetteColor = Lin(0.04f, 0.06f, 0.12f),
                vignetteIntensity = 0.34f,
                shaftTint = Lin(0.45f, 0.65f, 1.00f),
                shaftIntensity = 0.12f,
                dustColor = Lin(0.70f, 0.80f, 1.00f),
                dustSpeed = 0.035f,
                dustGravity = 0.004f,
                dustTurbulence = 0.05f,
                dustRise = -0.02f
            };
        }
    }
}
