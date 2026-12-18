# PICO-Space-Program- · 教室 VR 粉笔交互 Demo

一个基于 **Unity + PICO 4** 的 VR 教室交互演示项目：在黄昏教室里拿起粉笔，在黑板上写字；**每支粉笔不仅是一种颜色，更是一档「心情 / 氛围」**——拿起不同颜色的粉笔，整间教室的天空、阳光、吊灯、雾、环境光、后处理与浮尘会平滑过渡到对应的情绪色调。

---

## ✨ 功能特性

### 粉笔写字
- **抓取粉笔**（Grip）→ **按住扳机（Trigger）在黑板表面书写**，笔迹实时落在黑板上。
- 笔画使用 `LineRenderer` 对象池，书写过程中不创建新 GameObject，性能稳定。
- 两块黑板（左板书写区 + 右板书写/清空区），笔迹按颜色独立着色。

### 颜色 ↔ 氛围联动（核心机制）
- 粉笔槽提供 **4 支粉笔**：白 / 粉 / 黄 / 蓝，对应 4 档「心情」。
- **拿起某支粉笔的瞬间**，`MoodDirector` 会用 smoothstep 平滑过渡（默认 3 秒）切换整套教室环境。
- 粉笔颜色自动推导对应心情（也可在 Inspector 中手动指定 `moodOverride`）。

| 粉笔颜色 | 心情主题 | 氛围意象 |
|:---:|:---:|:---|
| ⚪ 白 | 平静 | 清晨 · 空白 · 冷白 |
| 🌸 粉 | 怀念 | 温柔 · 心事 · 暮色粉 |
| 🟡 黄 | 温暖 | 当下 · 黄昏（场景默认状态） |
| 🔵 蓝 | 回忆 | 忧郁 · 雨夜 · 深蓝 |

### 其他机制
- **自动补货**：`ChalkDispenser` 在粉笔被拿走后于原位自动生成替代品，并有数量上限（默认 12 支）防止对象无限增长。
- **清空黑板**：黑板旁的红色 `CLEAR` 按钮，一键擦除所有笔迹。
- **防穿墙 / 复位**：头显低于地板时自动复位到安全出生点（VR）；桌面测试场景钳制移动边界。
- **黄昏氛围**：程序化天空 + 城市剪影远景、真实窗洞透光、光柱、地面光斑、浮尘粒子，全部无需贴图资源。

---

## 🎮 操作说明

### VR 真机（PICO 4）
| 动作 | 按键 |
|:---|:---|
| 抓取 / 放下粉笔 | Grip（侧键） |
| 书写 | 握住粉笔时按住 Trigger（扳机） |
| 清空黑板 | 用射线/手柄点击红色 CLEAR 按钮 |

### 桌面测试（XR Device Simulator）
- 使用 `Classroom_VR_Desktop` 场景，鼠标 + 键盘模拟手柄。
- `WASD` 水平移动；`Q/E` 上下移动已被禁用（防穿墙修正）。
- 书写可用键盘 **空格键** 作为扳机回退。

---

## 📁 项目结构

```
Assets/
├── Scripts/
│   ├── Player/
│   │   ├── VRPlayerController.cs      # 出生点 / 地板复位
│   │   └── DesktopMovement.cs         # 桌面测试移动修正（边界钳制）
│   ├── Interaction/
│   │   ├── ChalkGrab.cs               # 粉笔抓取 + 扳机书写 + 触发氛围切换
│   │   ├── ChalkDispenser.cs          # 粉笔槽自动补货（含数量上限）
│   │   └── BlackboardDrawing.cs       # 黑板笔迹记录（LineRenderer 对象池）
│   ├── Atmosphere/
│   │   └── MoodDirector.cs            # 心情导演：四档环境参数的平滑过渡
│   └── UI/
│       └── BlackboardClear.cs         # 清空黑板按钮
├── Editor/
│   ├── ClassroomDemoBuilder.cs        # 程序化生成主场景（含 PICO OpenXR 配置）
│   ├── ClassroomBuild.cs              # 一键构建 PICO APK
│   ├── DesktopTestSceneBuilder.cs     # 生成桌面测试场景
│   ├── ClassroomFeatureSelfTest.cs    # 功能自测（黑板/粉笔/清空）
│   ├── DuskAtmosphereBuilder.cs       # 程序化黄昏氛围搭建
│   └── DuskAutoApply.cs               # 氛围自动应用
├── Scenes/
│   ├── Classroom_VR.unity             # 主场景（程序化生成）
│   └── Classroom_VR_Desktop.unity     # 桌面测试场景（含 XR Device Simulator）
└── JP_School classroom_V2/            # 教室美术资产（含粉笔/黑板预制体）
```

---

## 🛠️ 编辑器工具

菜单 **`Tools/Classroom VR/`** 提供：

| 菜单项 | 作用 |
|:---|:---|
| `Build Demo Scene` | 程序化重建 `Classroom_VR.unity`（含灯光/氛围/PICO OpenXR 配置） |
| `Create Desktop Test Scene` | 基于主场景生成 `Classroom_VR_Desktop.unity`（含设备模拟器） |
| `Build PICO APK` | 构建 `Build/ClassroomVR.apk` |

> 构建主场景会自动：切换 Android 构建目标、配置 IL2CPP/ARM64/minSdk29/targetSdk32、启用 PICO OpenXR 特性并关闭 Meta/Oculus 交互配置。

---

## 🚀 构建与运行

1. 打开 Unity 2022.3.62f3c1，导入项目。
2. 首次生成场景：菜单 `Tools/Classroom VR > Build Demo Scene`。
3. 桌面预览：`Tools/Classroom VR > Create Desktop Test Scene`，然后打开 `Classroom_VR_Desktop` 运行。
4. VR 真机：菜单 `Tools/Classroom VR > Build PICO APK`，安装 `Build/ClassroomVR.apk` 到 PICO 4。

---

## 🧪 功能自测

`Assets/Editor/ClassroomFeatureSelfTest.cs` 提供了一套编辑期自测，会校验：
- 黑板数量（应为 2）、粉笔槽位（应为 4）、粉笔初始数量（≥ 4）。
- 书写（BeginStroke/ContinueStroke）与清空（ClearAll）是否正常。
- 粉笔补货逻辑是否正确生成替代品。

---

## 开发环境

- Unity **2022.3.62f3c1**
- URP **14.0.12**
- XR Interaction Toolkit **3.1.2**
- OpenXR Plugin **1.14.3**
- Input System **1.14.0**
- Android：IL2CPP，ARM64，minSdk 29，targetSdk 32
- 目标设备：PICO 4（PICO4 Controller Profile）
- PICO 插件：`Packages/com.unity.xr.openxr.pico`（从 PICO 官方 OpenXR SDK 抽取的最小运行库 1.4.1）
