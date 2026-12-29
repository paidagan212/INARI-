# 第三方组件说明

本源码包不分发任何 DLL 或其他编译后的程序。

Harmony、MonoMod 和 Unity Doorstop 都是独立项目，不属于本项目。请从各项目或官方发行包获取，并遵守其许可证；再次分发这些组件时，请保留相应的版权声明和许可证文本。

| 组件 | 本项目使用的版本 | 来源 |
| --- | --- | --- |
| Harmony / HarmonyX（0Harmony.dll） | 2.10.2 | [BepInEx/HarmonyX](https://github.com/BepInEx/HarmonyX)、[Harmony](https://github.com/pardeike/Harmony) |
| MonoMod（MonoMod.RuntimeDetour.dll、MonoMod.Utils.dll） | 22.7.31.1 | [MonoMod/MonoMod](https://github.com/MonoMod/MonoMod) |
| Mono.Cecil | 0.10.4 | [jbevain/cecil](https://github.com/jbevain/cecil) |
| Unity Doorstop（winhttp.dll） | 4.6.0 | [Unity Doorstop](https://github.com/NeighTools/UnityDoorstop/releases)；也可查看 [BepInEx 的 Doorstop 仓库](https://github.com/BepInEx/UnityDoorstop) |
| Newtonsoft.Json | 13.0.2 | 从自己的游戏安装目录 Inari_Data\Managed\ 复制，或从 [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) 获取 |
| .NET 8 和 Windows Forms | .NET 8 | [Microsoft .NET](https://github.com/dotnet/runtime)、[Windows Forms](https://github.com/dotnet/winforms) |

## 使用 BepInEx 获取兼容文件

本项目使用的 Harmony、MonoMod、Mono.Cecil 和 Doorstop 文件来自 BepInEx 6 的 **BepInEx-Unity.Mono-win-x64** 开发版压缩包（6.0.0-pre.2 之后、包含 Doorstop 4.6.0 的版本）。不同版本附带的文件可能不同。

- 下载：[BepInEx 开发版](https://builds.bepinex.dev/projects/bepinex_be)或 [BepInEx 发布页](https://github.com/BepInEx/BepInEx/releases)
- 将压缩包中 BepInEx/core/ 下的 0Harmony.dll、MonoMod.RuntimeDetour.dll、MonoMod.Utils.dll、Mono.Cecil.dll 复制到 plugin/libs/。
- 将压缩包根目录中的 winhttp.dll 复制到游戏根目录。

**不需要安装 BepInEx 本体**：本插件由 Doorstop 直接加载。请使用本仓库提供的 doorstop_config.ini，不要使用 BepInEx 自带的 doorstop_config.ini。Doorstop 官方发布包可能使用不同的文件名（例如 unity-doorstop 下的 x64/winhttp.dll）；放到游戏目录时应命名为 winhttp.dll。

## 游戏与 Unity 文件

Unity（UnityEngine*.dll、Unity.*.dll）和 Inari.Runtime.dll 来自用户自己的游戏安装目录。请勿将这些文件提交到仓库或再次分发。编译者需按 README.md 的说明自行复制到 plugin/libs/。
