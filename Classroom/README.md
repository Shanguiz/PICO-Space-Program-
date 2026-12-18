# Classroom VR — PICO 黑板涂鸦 Demo

基于 Unity VR Template 的最小可运行 VR 教室 Demo：抓取粉笔，在教室黑板上实时、连续地涂鸦，并可用实体按钮擦除。

## 当前状态

| 项目 | 状态 |
|---|---|
| Unity 工程 | 已完成，可直接打开 |
| 教室场景 | 已完成，`Assets/Scenes/Classroom_VR.unity` |
| **黄昏氛围** | **已完成**，夕阳 + 真实窗洞 + 窗外远景 + 光柱 + 后处理，见 `Docs/Dusk_Atmosphere.md` |
| 粉笔抓取 / 释放 | 已完成，XR Interaction Toolkit 3.1.2 |
| 黑板实时绘制 | 已完成，两块黑板均可绘制，LineRenderer 对象池 |
| 笔迹保留 / 连续绘制 | 已完成 |
| 粉笔供给 | 已完成，4 个粉笔槽 + 抓取后自动补粉 |
| 清除按钮 | 已完成，一键清空两块黑板 |
| PICO OpenXR 配置 | 已完成，PICO Support + PICO4 Controller Profile |
| Android APK | 已构建，`Build/ClassroomVR.apk` |
| PICO 真机测试 | **待执行**（本机未连接 PICO，`adb devices` 为空） |

> APK 已通过包结构、Manifest、ABI、PICO 运行库、签名与对齐检查。真机安装和手柄/绘制手感验证需要在连接 PICO 后执行，见“PICO 真机测试”。

## 开发环境

- Unity **2022.3.62f3c1**
- URP **14.0.12**
- XR Interaction Toolkit **3.1.2**
- OpenXR Plugin **1.14.3**
- Input System **1.14.0**
- Android：IL2CPP，ARM64，minSdk 29，targetSdk 32
- 目标设备：PICO 4（PICO4 Controller Profile）
- PICO 插件：`Packages/com.unity.xr.openxr.pico`（从 PICO 官方 OpenXR SDK 抽取的最小运行库 1.4.1）

## 场景与功能

### 教室

- 使用已有 `JP_School classroom_V2` 素材：教室、黑板、讲台、课桌、椅子、时钟等。
- 原有素材目录未移动、未重命名。
- 原素材材质为 Built-in Standard Shader；已自动生成 URP 材质副本到 `Assets/Materials/Classroom/`，原材质保持不变。
- 前墙黑板凹槽用深绿色底板填平，前方放置两块原有黑板模型；**两块黑板都可以绘制**。
- 墙壁、地板、天花板、桌椅、黑板均配置碰撞体。

### 黄昏氛围

- 教室后墙（`wall` 网格）**本来就有真实窗洞**：一条 y≈0.95~2.95 的窗带，中间 1 m 立柱分成两段，各 3.9 m 宽。原场景用深色清屏色掩盖了"窗外是空的"，所以之前看不出来。
- 构建时会用射线扫描墙面，自动测出这两个开口（`DuskApplyResult.txt` 里有记录），再在开口上做窗框、竖中挺、上横档、窗台、窗帘。
- 窗外 16 m 处放一块 120×40 m 的远景幕布，按逐像素射线采样程序化黄昏天空（天空盒与其共用同一份 `DuskSkyCommon.hlsl`），因此**头部移动时窗外的天空和太阳会正确视差移动**。
- 夕阳方向 `(0.68, 0.09, 0.72)`、仰角约 5°、软阴影，真的从窗洞射进来；配丁达尔光柱、地面暖光斑、浮尘。
- 3 盏暖色逐像素吊灯 + 暖白自发光灯管；暖棕线性雾；全局 Volume（ACES / 曝光 / 白平衡 / Bloom / 暗角）。
- 场景层级：`Dusk_Atmosphere`（`Dusk_Sun` / `Dusk_Backdrop` / `Dusk_Windows` / `Dusk_LightShafts` / `Dusk_Extras` / `Dusk_PostProcess`），可整体删除重建。
- 详细说明、参数、性能与**窗外远景需求名单**见 [`Docs/Dusk_Atmosphere.md`](Docs/Dusk_Atmosphere.md)。

### 玩家

- 使用 VR Template 的 `XR Origin (XR Rig)`。- 出生点 `(0, 0, 3.05)`，面向黑板。
- 左手摇杆连续移动，右摇杆转向；地面配置 `TeleportationArea`。
- CharacterController + 场景碰撞体，玩家不会穿墙或掉出教室。
- `VRPlayerController` 在头部低于 -0.5m 时自动回到出生点。

### 粉笔与绘制

- 四个粉笔槽：白色、粉色、黄色、蓝色，位于黑板右侧粉笔槽。
- 每次抓起一根粉笔，粉笔槽会立即补上一根同色粉笔；可以连续抓取，不限制只有一根。
- 粉笔具备 `Rigidbody`、`BoxCollider`、`XRGrabInteractable`，抓取时使用 Instantaneous 跟随，减少抖动。
- 粉笔尖端有 `ChalkTip` 子物体，用于检测黑板接触点。
- 只有「粉笔被抓住」且「粉笔尖端接触黑板」时才允许绘制。
- 按住 Trigger 开始绘制并连续采点，松开 Trigger 结束当前笔迹。
- 每条笔迹保存为独立 `LineRenderer`，结束一次绘制不会清除已有笔迹。
- 每块黑板使用独立对象池：每块最多 24 条笔迹，每条最多 1600 个点；绘制过程中不创建/销毁笔迹 GameObject。
- 绘制表面为独立 Collider（Layer 6 `Blackboard`），只用于接触检测，不参与物理阻挡。
- 笔迹朝向相机（`LineAlignment.View`），贴在黑板表面前方约 2–3 cm，避免穿透和闪烁。
- 笔迹被限制在黑板有效区域内。

### 清除

- 黑板右侧墙上有红色 `CLEAR` 按钮，带 `XRSimpleInteractable`。
- 靠近按钮按 Grip 会清除**两块黑板**上的全部笔迹。

## 按键映射

| 操作 | PICO 控制器 |
|---|---|
| 移动 | 左摇杆 |
| 视角 | 头部转动 |
| 转向 | 右摇杆（VR Template 默认） |
| 抓取粉笔 | Grip |
| 开始绘制 | Trigger |
| 停止绘制 | 松开 Trigger |
| 释放粉笔 | 松开 Grip |
| 清除黑板 | 靠近 CLEAR 按钮 + Grip |

输入动作复用 `XRI Default Input Actions.inputactions`：

- 抓取：`XRI Left/Right Interaction/Select`，绑定 `<XRController>{Hand}/{GripButton}`
- 绘制：`XRI Left/Right Interaction/Activate`，绑定 `<XRController>{Hand}/{TriggerButton}`
- PICO4 Controller Profile 将 PICO 手柄的 Grip/Trigger 映射到上述 usage。

## 关键脚本

```text
Assets/
├── Editor/
│   ├── ClassroomDemoBuilder.cs   # 生成教室场景、材质、碰撞、XR 设置（末尾调用黄昏构建）
│   ├── ClassroomBuild.cs         # 一键构建 Android APK
│   ├── DuskAtmosphereBuilder.cs  # 黄昏氛围：灯光/天空/窗/光柱/浮尘/后处理
│   └── DuskAutoApply.cs          # 一次性自动执行 + 离线预览渲染
├── Shaders/                      # 黄昏天空 / 窗外远景 / 光柱 / 柔光 / 浮尘（全程序化，无贴图）
├── Scripts/
│   ├── Interaction/
│   │   ├── ChalkGrab.cs          # 抓取状态 + Trigger 绘制输入
│   │   ├── ChalkDispenser.cs     # 粉笔槽自动补充
│   │   └── BlackboardDrawing.cs  # 多块黑板接触检测、笔迹池、清除
│   ├── Player/
│   │   └── VRPlayerController.cs # 出生点、跌落复位
│   └── UI/
│       └── BlackboardClear.cs    # 清除按钮
├── Scenes/
│   └── Classroom_VR.unity
├── Materials/Classroom/          # 自动生成的 URP 材质副本
└── Materials/Environment/        # 黄昏氛围材质 Dusk_*.mat
```

## 在 Unity 中运行

1. 用 Unity Hub 打开 `D:\unity\Classroom`（Unity 2022.3.62f3c1）。
2. 打开 `Assets/Scenes/Classroom_VR.unity`。
3. 没有头显时可直接 Play Mode 查看场景（会提示 XR 设备未连接，属正常现象）。
4. 连接 PC VR / PICO 串流后可测试头显、手柄、抓取和绘制。

### 重新生成场景

菜单：`Tools > Classroom VR > Build Demo Scene`

> 生成出来的场景默认就是黄昏氛围（构建末尾会自动调用 `DuskAtmosphereBuilder`）。

### 重新应用黄昏氛围

菜单：

```
Tools > Classroom VR > Apply Dusk Atmosphere (Open Scene)
Tools > Classroom VR > Apply Dusk Atmosphere (Both Scenes)
```

幂等，可反复执行。改动前的场景备份在 `_dusk_backup/`。

### 重新构建 APK

菜单：`Tools > Classroom VR > Build PICO APK`

或命令行：

```powershell
& 'D:\unity\2022.3.62f3c1\Editor\Unity.exe' -batchmode -nographics -quit `
  -projectPath 'D:\unity\Classroom' `
  -executeMethod ClassroomVR.EditorTools.ClassroomBuild.BuildApkFromCommandLine `
  -logFile 'D:\unity\android-setup\buildapk_clean.log'
```

输出：`Build/ClassroomVR.apk`

- 大小：**49,481,481 bytes（约 49.4 MB）**
- SHA-256：`24185D340C05F3AD995B5D26CAF8EB7A46347E8DA304F4EBD88D592C146A5FE7`
- 签名：Android Debug，APK Signature Scheme v2 验证通过
- 对齐：zipalign 4 字节验证通过

## PICO 真机安装与测试

### 前置

- PICO 已开启开发者模式与 USB 调试。
- PC 已安装 PICO 驱动 / adb。
- PICO 系统支持 OpenXR 运行环境。

### 安装

```powershell
adb devices
adb install -r "D:\unity\Classroom\Build\ClassroomVR.apk"
```

签名冲突时：

```powershell
adb uninstall com.deepseek.classroomvr
adb install "D:\unity\Classroom\Build\ClassroomVR.apk"
```

### 启动

在 PICO 的“未知来源 / 应用库”中启动 **Classroom VR**。

### 逐项验收

- [ ] 头显正常进入 VR，画面为教室。
- [ ] 头部转动视角正常，无黑屏/闪屏。
- [ ] 左手摇杆移动，右摇杆转向。
- [ ] 左手或右手 Grip 能抓取粉笔，粉笔跟随控制器。
- [ ] 松开 Grip 粉笔掉落，可再次抓取。
- [ ] 抓住粉笔，Trigger 接触任意一块黑板，出现连续笔迹。
- [ ] 松开 Trigger 后笔迹保留。
- [ ] 连续绘制多条笔迹不消失。
- [ ] 笔迹贴在黑板上，不明显穿透/漂浮。
- [ ] 靠近 CLEAR 按钮按 Grip 可同时清除两块黑板的笔迹。
- [ ] 抓起一根粉笔后，粉笔槽立即出现一根同色粉笔，可以继续抓取。
- [ ] 无严重卡顿、崩溃。

## 已验证结果（本机）

- Unity 编译：通过，无 C# 编译错误。
- 场景生成：通过。
- OpenXR Android：PICO Support 与 PICO4 Controller Profile 已启用，其他交互 Profile 已关闭。
- 绘制逻辑测试：`BeginStroke=True`、`ContinueStroke=True`、`StrokeCount=1`、`ClearBoard` 后为 0。
- 场景检查：2 块可绘制黑板、4 个粉笔槽、4 根初始粉笔；65 个 Renderer、32 个 Collider、4 个 Rigidbody；无缺失材质、无缺失脚本。
- 多人/多板测试：两块黑板各自绘制、`ClearAll` 同时清空通过；粉笔槽补粉后从 4 根增加到 5 根。
- 自动测试入口：`ClassroomFeatureSelfTest.Run`，本机结果：
  `SELFTEST_OK boards=2 slots=4 initialChalks=4 afterRespawn=5 renderers=113 colliders=32 rigidbodies=4`
  （`renderers=113` 包含测试时临时创建的 48 个 LineRenderer；场景本身为 65 个 Renderer。）
- 玩家：XR Origin `(0,0,3.05)`，相机 `(0,1.36,3.05)`，CharacterController 存在。
- APK 构建：通过。
- APK 检查：
  - 包名 `com.deepseek.classroomvr`
  - minSdk 29 / targetSdk 32
  - ABI `arm64-v8a`
  - 包含 `libopenxr_loader.so`、`libopenxr_pico.so`、`libunity.so`、`libil2cpp.so`
  - Manifest 包含 `pvr.app.type`、`pvr.sdk.version`、`pxr.sdk.version_code`（清理构建后无重复）
- **未执行**：PICO 真机安装、手柄实际按键、真机绘制手感、长时间稳定性测试。原因是本机 `adb devices` 未检测到设备。

## 没有 PICO 时如何验证

已导入官方 **XR Device Simulator** 样例，并提供一个菜单：

`Tools > Classroom VR > Create Desktop Test Scene`

执行后会生成：

`Assets/Scenes/Classroom_VR_Desktop.unity`

这个场景是 `Classroom_VR` 的副本，额外加入 XR Device Simulator；**不会修改主场景，也不会加入 Build Settings**，所以不会影响 PICO APK。

### 测试步骤

1. 打开 `Classroom_VR_Desktop.unity`。
2. 点击 Play。
3. 点击 Game 视图，让键盘/鼠标输入进入 Game 视图。
4. 按 `Y` 切换为“操纵右手控制器”。
5. 用鼠标移动右手控制器，靠近粉笔槽中的粉笔。
6. 按住 `G` 抓取粉笔，然后移动到任意一块黑板；抓起后粉笔槽会自动补充。
7. 按住鼠标左键（Trigger）并移动鼠标绘制，松开左键停止。
8. 移动到 CLEAR 按钮，按住 `G` 清除笔迹。

常用模拟器按键：

| 按键 | 作用 |
|---|---|
| `Y` | 切换操纵右手控制器 |
| `T` | 切换操纵左手控制器 |
| `Space` | 按住临时操纵右手 |
| `Left Shift` | 按住临时操纵左手 |
| `G` | Grip |
| 鼠标左键 | Trigger |
| `R` | 鼠标平移/旋转模式切换 |
| `WASD` / `Q E` | 移动当前操纵的设备 |
| `U` 或鼠标右键 | 操纵头部 |
| `Tab` | 循环切换设备 |
| `Esc` | 停止操纵 |

### 能验证什么

- 场景是否正常渲染
- XR Origin/相机/移动逻辑
- `XRGrabInteractable` 的抓取、跟随、释放
- `ChalkGrab` 的 Trigger 绘制状态
- 黑板接触检测、连续笔迹、笔迹保留
- CLEAR 按钮清除

### 抓取后粉笔不动的排查

先区分两种情况：

1. **控制器模型本身没有移动**
   - `G` 只负责抓取/松开，不会自动移动粉笔。
   - 按 `Y` 后，用鼠标移动控制器；按 `R` 在 Translate/Rotate 之间切换。
   - 按 `3` 打开键盘位置输入，再用 `WASD/QE` 平移控制器。
   - 确认 Game 视图获得焦点，且模拟器 UI 显示当前操纵的是 Right Controller。

2. **控制器模型在动，但粉笔不动**
   - 确认是“抓住粉笔的那只手”在移动，不是另一只手。
   - 尽量靠近粉笔再按 `G`，不要用远距离射线抓取。
   - 如果仍然不动，录一段 5 秒左右的视频，并保留 Console 截图，便于继续定位。

### 不能替代 PICO 真机验证什么

- PICO 手柄的 Grip/Trigger 实际映射
- PICO OpenXR Runtime 启动
- 头显 6DoF 追踪、双眼渲染、畸变
- PICO 上的实际帧率、发热和长时间稳定性

这些仍需要在 PICO 上按“PICO 真机安装与测试”执行。

## 常见启动警告

- `No GetDeviceLayoutName() override detected in PICO...`：PICO 官方 Controller Profile 缺少 Editor 端的布局名校验覆盖。只影响 Input System 的绑定路径校验提示，不影响 PICO 运行；已给 PICO3 / PICO4 / PICO4 Ultra / G3 四个 profile 补上 `GetDeviceLayoutName()`。
- `The referenced script (Unknown) on this Behaviour is missing!`：OpenXR Package Settings 中两个已禁用的 feature（DPad Interaction、Palm Pose）脚本引用为空，属于编辑器资源问题，不影响场景和 APK；已修复它们的脚本 GUID。
- `XR_ERROR_RUNTIME_UNAVAILABLE` / `failed to find active runtime file in registry`：当前 Windows 没有启用 OpenXR 运行时，Unity Editor 尝试初始化 XR 时会出现；PICO 设备上会使用 PICO 自带的 OpenXR 运行时，不影响 APK。若要在 Editor 里连 PC VR/PICO 串流调试，需要安装并激活一个 PC OpenXR Runtime（PICO Streaming Assistant / SteamVR OpenXR）。
- `Shader 'Universal Render Pipeline/...' fallback shader not found`：首次导入/切换 Android 平台时 URP Shader 尚未编译完，属于导入期提示，通常重新导入或重启后消失。

修改过 PICO profile 和 OpenXR 设置后，切回 Unity 触发脚本重编译（或重启 Unity）即可让前两类警告消失。

## 预览

![教室预览](Docs/Classroom_Preview.png)

![绘制预览](Docs/Drawing_Preview.png)

**黄昏氛围**（`Docs/Dusk_Preview_*.png`）：

![黄昏 · 窗景](Docs/Dusk_Preview_Window.png)

![黄昏 · 全景](Docs/Dusk_Preview_Wide.png)

> 预览图由 Unity 离线相机渲染，用于检查场景布局、笔迹显示与黄昏色调；不代表 PICO 头显内最终亮度/畸变效果。
> 黄昏预览图**不含后处理**（编辑模式下离线渲染不跑 Volume 的 pass），Play / 真机里会叠加 ACES + Bloom + 暗角。

## 已知限制与后续建议

1. **真机测试未完成**：连接 PICO 后按本文逐项验证；控制器无响应时优先检查 PICO4 Controller Profile 是否启用。
2. 两块黑板都可绘制；每块黑板最多保留 24 条笔迹，超过后最早笔迹会被复用覆盖。
3. 粉笔槽会即时补充粉笔，但为了避免无限生成，场景中最多保留 12 根活动粉笔。
4. 笔迹采用 `LineRenderer` + 相机朝向，极端侧看时宽度可能轻微变化，但不会穿透黑板。
5. 场景灯光：主方向光（夕阳，开软阴影）+ 3 盏暖色逐像素吊灯 + 氛围雾/后处理。为了让吊灯真正生效，URP 性能配置已把 Additional Lights 改为 **Per Pixel、Per Object Limit = 3**（全局改动）；真机帧率吃紧时可改回，降级顺序见 `Docs/Dusk_Atmosphere.md` 第 5 节。
6. 教室原本是封闭盒子，但 `wall` 网格后墙自带真实窗洞；黄昏版本利用的是这两个真实开口，窗洞外目前是程序化远景幕布，还不是 3D 远景模型（需求清单见 `Docs/Dusk_Atmosphere.md` 第 7 节）。
7. APK 使用 Unity 默认调试签名，适合侧载测试；上架 PICO Store 前需要正式签名和商店素材。
8. PICO 插件为最小 OpenXR 运行库，不包含账号、支付、成就等平台服务，符合本 Demo 范围。

## 第三方/素材说明

- 教室模型、贴图来自项目已有 `Assets/JP_School classroom_V2`，未重做或替换。
- VR Template / XR Interaction Toolkit Starter Assets 来自 Unity 官方模板。
- PICO OpenXR 运行库与 PICO4 Controller Profile 来自 PICO 官方 `PICO-Unity-OpenXR-SDK` 仓库，仅保留本 Demo 所需的运行时代码、控制器 Profile、Editor Manifest Hook 和 arm64 运行库。
- `Packages/com.unity.xr.openxr.pico` 为嵌入包，随项目一起交付。
