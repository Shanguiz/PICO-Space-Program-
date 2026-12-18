# 教室黄昏氛围（Dusk Atmosphere）

给 `Classroom_VR` / `Classroom_VR_Desktop` 两个场景加的一套"黄昏 / 黄金时刻"氛围：
低角度夕阳从后墙的真实窗洞射进来，暖色吊灯亮起，窗外是黄昏天空与城市剪影。

![黄昏 · 窗景](Dusk_Preview_Window.png)

| 视角 | 图片 |
|---|---|
| 出生点：面向黑板 | `Docs/Dusk_Preview_Spawn.png` |
| 面向窗带 | `Docs/Dusk_Preview_Window.png` |
| 侧后方全景 | `Docs/Dusk_Preview_Wide.png` |

> 预览图由编辑器离线相机以 1280×720、URP 渲染，**不含后处理**（编辑模式下 `Camera.Render()` 不跑 Volume 的那几个 pass）；
> 实际 Play / 真机里会额外叠 ACES + Bloom + 暗角，画面更收敛一点、窗玻璃更亮。不代表 PICO 头显内的最终亮度/畸变。

---

## 1. 关键发现：后墙本来就有真实窗洞

这块教室资产（`classroom01_8x10x3.5m.fbx` 的 `wall`，126 顶点 / 78 三角面）后墙并不是实心的：

- 窗带高度 **y = 0.95 ~ 2.95**（约 2.0 m）
- 左右两段开口，各 **x = -4.45 ~ -0.55** 与 **x = 0.55 ~ 4.45**（各 3.9 m）
- 中间一根 **1.0 m 宽的墙垛/立柱**（就是挂时钟的那块）

原场景因为把相机清屏色设成了深色 `(0.035, 0.04, 0.055)`，窗洞外是空的，所以从画面里看不出来。

因此这次**没有做假窗户**，而是直接在真实开口上做窗框、透过开口看到程序化的黄昏天空。

`DuskAtmosphereBuilder` 会在构建时用射线扫描 `wall` 网格，自动重新测出这两个开口的位置（换素材/改模型后依然适用），结果写在 `DuskApplyResult.txt` 里：

```
openings wall_inner_z=3.8 count=2
opening[0] x=-4.45..-0.55 y=0.95..2.95 (w=3.9 h=2)
opening[1] x=0.55..4.45 y=0.95..2.95 (w=3.9 h=2)
```

---

## 2. 做了什么

| 项 | 内容 |
|---|---|
| 天空 | 程序化黄昏天空盒（渐变 + 太阳圆盘 + 光晕 + 云带 + 剪影），无贴图 |
| 窗外远景 | 墙外 16 m 处 120×40 m 的"远景幕布"，按逐像素射线采样天空，**有正确视差** |
| 夕阳 | 方向光，仰角约 5°，方向 `(0.68, 0.09, 0.72)`，软阴影，真正从窗洞射入 |
| 窗 | 两段开口各一套：窗框、竖中挺（按 1.15 m 分格）、上横档、窗台、窗帘 + 窗帘杆 |
| 光柱 | 每个开口若干条加法混合面片，带噪声扰动，营造丁达尔效应 |
| 地面光斑 | 地板上 8.8×4.6 m 的暖色柔光贴片 |
| 浮尘 | 110 粒子的粒子系统，缓慢漂浮，落在光柱里会闪 |
| 吊灯 | 3 盏暖色逐像素点光（原来 2 盏），灯管材质改成暖白自发光 + Bloom |
| 大气 | 暖棕色线性雾（5 m → 42 m） |
| 后处理 | 全局 Volume：ACES 色调映射、曝光 / 对比 / 白平衡、Bloom、暗角 |
| 相机 | XR 相机开启后处理与阴影，清屏色改为天空盒 |

场景里的层级：

```
Classroom
├── Classroom_Room / Blackboard_* / Desk_* / ...
├── Directional Light        ← 被改造成夕阳（不新增灯，避免双太阳）
├── Ceiling Light A / B      ← 改成暖色吊灯（另外新增 1 盏，共 3 盏）
└── Dusk_Atmosphere          ← 新增，可整体删除/重建
    ├── Dusk_Sun             夕阳（仅在场景原本没有方向光时创建）
    ├── Dusk_Backdrop        窗外远景幕布
    ├── Dusk_Windows         窗框 / 窗台 / 窗帘（每个开口一套）
    ├── Dusk_LightShafts     丁达尔光柱
    ├── Dusk_Extras          地面光斑 / 灯罩光晕 / 浮尘
    └── Dusk_PostProcess     全局 Volume
```

---

## 3. 改了哪些工程设置

| 位置 | 改动 | 原因 |
|---|---|---|
| URP 管线资源（`Performance URP Config.asset`） | Additional Lights：**Per Vertex → Per Pixel**；**Per Object Limit：1 → 3** | 教室的墙/天花都是大面片，逐顶点采样几乎采不到灯；而且每物体只允许 1 盏附加灯，3 盏吊灯实际只亮 1 盏，天花板基本是黑的。改完三盏灯才真正起作用 |
| `Assets/Materials/Classroom/Demo_CeilingLight.mat` | 颜色改暖白，自发光 ×3.2 | 灯管要"亮起来" |

> ⚠️ 这条 URP 改动是**全局**的（影响整个工程，包括 APK）。场景只有 3 盏点光、都不投影，PICO 4 上一般没问题；如果真机帧率吃紧，可以把 Per Object Limit 调回 1，或者把 Additional Lights 改回 Per Vertex，那就是"只有夕阳、吊灯只发光不照明"的版本（见第 5 节降级顺序）。

新增资源：

```
Assets/
├── Shaders/
│   ├── DuskSkyCommon.hlsl      天空模型（天空盒与窗户共用）
│   ├── DuskSkybox.shader       天空盒
│   ├── DuskVista.shader        窗外远景幕布
│   ├── DuskShaft.shader        光柱
│   ├── DuskGlow.shader         柔光贴片（地面光斑 / 灯罩光晕）
│   └── DuskDust.shader         浮尘
├── Materials/Environment/      Dusk_*.mat（9 个）
├── Settings/Project Configuration/
│   └── Dusk Volume Profile.asset
└── Editor/
    ├── DuskAtmosphereBuilder.cs  构建逻辑
    └── DuskAutoApply.cs          一次性自动执行 + 离线预览
```

---

## 4. 怎么用

### 4.1 已经应用过了

`Classroom_VR.unity` 与 `Classroom_VR_Desktop.unity` 都已写入。打开场景直接 Play 就能看到。

### 4.2 重新应用

菜单：

```
Tools > Classroom VR > Apply Dusk Atmosphere (Open Scene)
Tools > Classroom VR > Apply Dusk Atmosphere (Both Scenes)
```

幂等：先删掉旧的 `Dusk_Atmosphere` 再重建，可以反复执行。

### 4.3 重新生成整个场景

`Tools > Classroom VR > Build Demo Scene` 末尾会自动调用一次黄昏构建，生成出来的场景默认就是黄昏。

### 4.4 调整参数

所有可调项都在 `Assets/Editor/DuskAtmosphereBuilder.cs` 顶部：

```csharp
static readonly Color SkyHorizon = ...;   // 地平线橙
static readonly Color SunLightColor = ...;
const float SunLightIntensity = 2.7f;
static readonly Vector3 SunToSun = new Vector3(0.68f, 0.09f, 0.72f);  // 太阳方位
const float LampIntensity = 2.6f;
static readonly Color AmbientColor = ...;
// 雾、Bloom、曝光等在 ConfigureRenderSettings() / EnsureVolumeProfile()
```

天空与远景的细节在材质上：`Dusk_Sky.mat` / `Dusk_Vista.mat`
（`_DuskZenith` / `_DuskMid` / `_DuskHorizon` 三段颜色、`_DuskSunSize`、`_DuskClouds`、`_DuskSkyline` 剪影强度）。

### 4.5 回滚

改动前的两个场景备份在 `_dusk_backup/`：

```
_dusk_backup/Classroom_VR.unity.bak
_dusk_backup/Classroom_VR_Desktop.unity.bak
```

---

## 5. 性能（PICO 4）

当前每帧成本：

| 项 | 量 |
|---|---|
| 主方向光 | 1（软阴影，shadow distance 10 m） |
| 附加逐像素光 | 3 点光（无阴影），每物体最多吃 3 盏 |
| 透明面片 | 光柱 12 张 + 地面光斑 1 张 + 灯罩光晕 3 张 |
| 粒子 | 110 |
| 后处理 | ACES + Bloom + 暗角 |

掉帧时的降级顺序（从影响小到大）：

1. 删掉 `Dusk_LightShafts`（光柱）。
2. 把浮尘的 `maxParticles` 降到 40 或直接删 `Dust_Motes`。
3. 后处理里把 Bloom、Vignette 的 `weight` 关掉。
4. 把 URP 的 Additional Lights 改回 Per Vertex（吊灯变成只发光不照明）。

---

## 6. 已知问题

1. **天花板必须在灯下方**：天花板是单面片、法线朝下（实测 avg = (0,-1,0)），只能被吊灯和逐像素附加灯照到；一旦把 Per Object Limit 调回 1，天花板会立刻变黑。
2. **窗洞没有"窗套"**：贴到窗边侧看，能看到墙的厚度和开口边缘的硬切口。
3. **远景幕布是平的**：走到窗边贴着看，视差会显得不足（换成真实远景模型即可解决，见第 7 节）。
4. **天花板上的细黑线**：是房间横梁的投影边缘，不是渲染错误。

---

## 7. 远景（窗外）需求名单

现在窗外只有一块程序化幕布（天空 + 屋顶剪影 + 太阳）。要做成可信的"黄昏校园"，还缺下面这些远景。

### 7.1 分层原则

远景按距离分 5 层，越远越简单，用剪影和雾解决问题：

| 层 | 距离（相对窗墙 z=4 m） | 高度范围 | 作用 |
|---|---|---|---|
| L0 天空 | 无限远 | - | 时间与情绪 |
| L1 天际线 | +80 ~ +150 m | 10 ~ 40 m | 城市/远山剪影，只做轮廓 |
| L2 校园建筑 | +35 ~ +60 m | 8 ~ 20 m | 对面教学楼、树冠 |
| L3 围墙/街道 | +15 ~ +25 m | 2 ~ 8 m | 围墙、路灯、电线杆 |
| L4 操场设施 | +8 ~ +18 m | 1 ~ 5 m | 篮球架、旗杆、车棚 |

### 7.2 名单

优先级：**P0 = 不做就出戏；P1 = 明显加分；P2 = 锦上添花**

| # | 元素 | 为什么需要 | 建议做法 | 数量 | 优先级 |
|---|---|---|---|---|---|
| 1 | 黄昏天空 | 现在已有程序化版本；若要真实云层 | 8K HDR 全景（equirect）或 cubemap，替换 `Dusk_Sky.mat` | 1 | P0（已有占位） |
| 2 | 太阳 + 光晕 | 已有（shader 圆盘 + Bloom） | 保持程序化即可 | - | P0（已有） |
| 3 | 校园地面 / 操场 | 现在地平线以下是"一刀切"的剪影，没有地面 | 一张大平面 + 低模跑道/水泥地，或一张带透视的 billboard | 1 | **P0** |
| 4 | 对面教学楼 | 校园空间感的骨架 | 低模盒体 2~3 栋，窗格用自发光小方块（黄昏亮灯） | 2~3 栋 | **P0** |
| 5 | 行道树 / 树冠 | 打破建筑的直线，剪影层次 | 交叉 billboard（2~3 张 2K 透明贴图） | 4~6 棵 | **P0** |
| 6 | 校园围墙 / 铁栏杆 | 划分校园与街道，压住地面 | 低模长条 + 透明栏杆贴图 | 1 段 | **P0** |
| 7 | 路灯 | 黄昏的时间提示，暖光点 | 低模灯杆 + 自发光灯头 + 一点点 Bloom | 2~4 盏 | **P0** |
| 8 | 电线杆 + 电线 | 天空里最出效果的剪影线 | 单个低模杆 + 细长条电线 | 2~3 根 | P1 |
| 9 | 篮球架 / 单杠 | 明确"这是操场" | 低模剪影 | 1~2 组 | P1 |
| 10 | 旗杆 + 国旗 | 校园符号 | 低模杆 + 飘动面片 | 1 | P1 |
| 11 | 车棚 + 自行车剪影 | 校园细节 | 低模 + 剪影 | 1 组 | P1 |
| 12 | 远山 / 丘陵轮廓 | 补天际线的自然层次 | 一张 2D 渐变剪影面片 | 1~2 层 | P1 |
| 13 | 更远的城市高楼 | 视差层次（L1） | billboard 剪影 | 1 组 | P1 |
| 14 | 多层云 | 天空的层次 | 3~5 张 billboard（或继续用 shader 云带） | 3~5 | P1 |
| 15 | 教学楼窗户的暖光 | "里面也有人在上晚自习" | 自发光小方块 / 一张遮罩贴图 | 1 张图 | P1 |
| 16 | 归巢鸟群 | 黄昏的生气 | 10~20 个小黑点 billboard，走抛物线 | 1 组 | P2 |
| 17 | 跑道 / 球场线 | 地面细节 | 贴图即可 | 1 | P2 |
| 18 | 长椅 / 垃圾桶 | 近景地面细节 | 低模 | 2~3 | P2 |
| 19 | 公告栏 / 广告牌 | 街道感 | 低模 + 贴图 | 1~2 | P2 |
| 20 | 地平线雾霭层 | 把远景压进暮色里 | 一张半透明渐变面片 | 1 | P2 |
| 21 | 窗外树影轻摆 / 窗帘微动 | 让画面"活"起来 | 顶点动画或 shader 位移 | - | P2 |

### 7.3 预算建议

| 项 | 建议 |
|---|---|
| 三角面总量 | 远景全部 **< 8 000 tris** |
| 材质数量 | **< 6 个**（尽量并成 1~2 张 2K 图集） |
| 自发光 | 路灯、教学楼窗户单独给一个 Emission 材质，方便 Bloom 控制 |
| 透明贴图 | 树、栏杆、鸟用 Alpha Clip（`_AlphaClip=1`）而不是 Alpha Blend，避免 VR 排序问题 |
| 光照 | 远景**不要吃主光阴影**（`ShadowCastingMode.Off`、`ReceiveShadows=false`），保持剪影感 |

### 7.4 怎么接进去

1. **挡住窗洞可视范围**：从教室任何位置透过窗洞看出去，视锥必须被远景完全覆盖（两个开口 x∈[-4.45, 4.45]、y∈[0.95, 2.95]，墙内侧 z=3.8）。只要远景模型/幕布能盖住这个视锥，就不会漏出天空盒空洞。
2. **替换现有的 `Dusk_Backdrop`**：
   - 方案 A（省事）：把远景全部塞进 `Dusk_Backdrop` 那张贴图里 —— 现在它已经是程序化 shader，换成一个"天空 + 剪影"的贴图材质即可。
   - 方案 B（真实 3D 远景）：删掉 `Dusk_Backdrop`，把模型放在 z=+8 ~ +60，天空交给 `RenderSettings.skybox`（已经是黄昏天空盒）。
3. **太阳位置对齐**：夕阳方向由 `DuskAtmosphereBuilder.SunToSun` 决定，远景里的太阳/逆光方向要和它一致，否则会"两个太阳"。
4. **雾把远景压暗**：远景材质建议手动混合一点雾色（或直接用 URP Lit 让它吃 `RenderSettings.fog`），近实远虚。

---

## 8. 验证记录

- 自动应用结果：`DuskApplyResult.txt`（工程根目录）
- 场景检查：两个场景均写入 `Dusk_Atmosphere`，窗洞检测 2 个、尺寸 3.9×2.0，墙面内侧 z=3.8
- Volume 检查：`Dusk Volume Profile.asset` 里 5 个组件已正确序列化（`components=5/5`），场景里 `sharedProfile` 指向该 asset
- 离线预览：`Docs/Dusk_Preview_{Spawn,Window,Wide,NoShafts}.png`（不含后处理）
- 未验证：PICO 真机帧率、双眼一致性、光柱/浮尘在 VR 里的排序观感、后处理在头显里的实际观感
