
# INARI-
这是INARI游戏试玩版的汉化包以及修改器，可以在language中调出第三种语言（中文）。
按下Home键（没有Home按键的兄弟可以按ALT+F3或ALT+Fn+3）注：NVDIA控制台会使用快捷键ALT+F3，如需使用INARI控制面板须关闭NVIDA快捷键。
INARI修改器除了内置设置，还能修改我方的移速、生命值、攻击伤害、苦无冷却、爆炸苦无冷却。
敌对生物的攻击距离。最大生命，是否攻击。
第一次开源，内容较少，我对此表示非常抱歉。如果有什么错误请提出来，我会改正。(⁄ ⁄•⁄ω⁄•⁄ ⁄)

---

这是面向 Windows 版 **INARI The Seven Daughters Playtest** 的非官方汉化插件和控制面板。

<img width="2557" height="1597" alt="屏幕截图 2026-12-29 211931" src="https://github.com/user-attachments/assets/7cdaabd1-f25e-4c07-813d-0eca4ced0918" />

- **中文汉化**：在游戏原有的英语（English）和韩语（한국어）之外，新增第三种语言 **中文**（zh-Hans）。英语和韩语仍然保留，译文存放在 plugin/translations.json。
- **控制面板**：设置左键近战自动吸附、亮度、音量等游戏设置，以及玩家和敌人的属性。

**本仓库不包含游戏本体。使用前必须自行拥有并安装 INARI Playtest。** 本项目与游戏开发商无关联。游戏更新后，插件可能需要重新适配。

## 目录

| 路径 | 内容 |
| --- | --- |
| plugin/ | 游戏插件源码、项目文件和中文译文 |
| overlay/ | 控制面板源码、默认路径配置和手动启动脚本 |
| doorstop_config.ini | Unity Doorstop 加载插件所用的配置 |
| THIRD_PARTY_NOTICES.md | 第三方组件及其来源 |

<img width="2557" height="1597" alt="屏幕截图 2026-12-29 211939" src="https://github.com/user-attachments/assets/ee2e03dc-6ee7-473c-bd43-b68b34674bcb" />

## 使用控制面板

1. 安装后通过 Steam 启动游戏，插件会自动在后台启动控制面板。
2. 按 **Home** 或 **Alt+F3** 打开或收起控制面板。面板从主显示器左侧滑出，宽度约为屏幕宽度的 **三分之一**（最小 420 像素）。打开时所有选项直接显示在最终位置。
3. 修改选项后，点击对应的保存按钮。左键近战吸附的修改会在游戏运行中重新读取。
4. **游戏退出后，控制面板会自动关闭**（约 1 秒内）。控制面板启动后如果 8 秒内没有检测到游戏进程，也会自行关闭。

游戏运行时，也可以用 overlay/启动控制菜单.bat 手动启动控制面板；如果已经有一个控制面板在运行，不会再启动第二个。

控制面板使用全局快捷键，并以低级键盘钩子作为备用。它只用于识别 Home 和 Alt+F3 等相关按键，日志只记录快捷键相关事件。

## 构建

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。控制面板仅在 Windows 上运行。

### 1. 准备编译引用

在 plugin/ 下创建 libs/ 文件夹。该文件夹已被 .gitignore 忽略，请勿把其中的 DLL 提交到仓库。

从自己的游戏安装目录复制引用文件。默认游戏目录是：

    C:\Program Files (x86)\Steam\steamapps\common\INARI Playtest

将其中 Inari_Data\Managed\ 下的以下文件复制到 plugin/libs/：

- Inari.Runtime.dll
- UnityEngine.CoreModule.dll
- UnityEngine.dll
- Unity.Localization.dll
- Unity.ResourceManager.dll
- Newtonsoft.Json.dll
- Unity.TextMeshPro.dll
- UnityEngine.UI.dll

建议同时复制同一目录中的 UnityEngine.Physics2DModule.dll，作为间接依赖。

另外从第三方项目获取以下文件，同样放入 plugin/libs/（来源见 THIRD_PARTY_NOTICES.md）：

- 0Harmony.dll
- MonoMod.RuntimeDetour.dll
- MonoMod.Utils.dll
- Mono.Cecil.dll

Windows PowerShell 示例（在仓库根目录运行；如果游戏装在其他位置，请修改路径）：

    $Game = "C:\Program Files (x86)\Steam\steamapps\common\INARI Playtest"
    New-Item -ItemType Directory -Force .\plugin\libs | Out-Null
    $Files = "Inari.Runtime.dll","UnityEngine.CoreModule.dll","UnityEngine.dll","Unity.Localization.dll","Unity.ResourceManager.dll","Newtonsoft.Json.dll","Unity.TextMeshPro.dll","UnityEngine.UI.dll","UnityEngine.Physics2DModule.dll"
    foreach ($File in $Files) { Copy-Item (Join-Path "$Game\Inari_Data\Managed" $File) .\plugin\libs\ }

### 2. 编译

如果游戏不在默认目录，请先修改 overlay/paths.ini 中的全部四个路径。控制面板只读取与 InariHomeMenu.exe 位于同一目录的 paths.ini；编译时会把 overlay/paths.ini 复制到输出目录。之后修改已安装的路径配置时，请修改已安装目录中的那一份。

在仓库根目录运行：

~~~powershell
dotnet build plugin/InariChinese.csproj -c Release
dotnet build overlay/InariHomeMenu.csproj -c Release -r win-x64 --self-contained false -o overlay/bin/Release/net8.0-windows
~~~

- 插件输出：plugin/bin/InariChinese.Doorstop.dll
- 控制面板输出：overlay/bin/Release/net8.0-windows/

上述控制面板需要目标电脑安装 **.NET 8 Windows Desktop Runtime（x64）**。如果不想另外安装运行时，可以改为发布包含运行时的版本：

~~~powershell
dotnet publish overlay/InariHomeMenu.csproj -c Release -r win-x64 --self-contained true -o overlay/bin/Release/net8.0-windows
~~~

如果希望插件使用其他引用目录，可以在编译插件时添加 -p:ReferenceLibsDir="D:\path\to\libs"。在 Linux 上也可以用同样的命令交叉编译。

## 安装

安装前请完全退出游戏，并备份游戏目录中可能被覆盖的文件。写入 C:\Program Files (x86) 可能需要管理员权限。

1. 获取 Unity Doorstop 4.6.0（Windows x64）。将其中的 winhttp.dll 放到游戏根目录，即 Inari.exe 所在目录。也可以从 BepInEx 6 的 Windows x64 Unity Mono 包中只取出兼容的文件，见第三方说明。
2. 将本仓库的 doorstop_config.ini 复制到游戏根目录。
3. 在游戏根目录创建 InariChinese/，复制以下文件：
   - plugin/bin/InariChinese.Doorstop.dll
   - plugin/translations.json
   - plugin/libs/ 中的 0Harmony.dll、MonoMod.RuntimeDetour.dll、MonoMod.Utils.dll、Mono.Cecil.dll 和 Newtonsoft.Json.dll
4. 将控制面板的**整个输出目录**复制到游戏的 InariHomeMenu\overlay\bin\Release\net8.0-windows\，并确认该目录中有 paths.ini。

安装后的目录结构：

~~~text
INARI Playtest/
├── Inari.exe
├── winhttp.dll                    # 来自 Unity Doorstop
├── doorstop_config.ini
├── InariChinese/
│   ├── InariChinese.Doorstop.dll
│   ├── translations.json
│   ├── 0Harmony.dll
│   ├── MonoMod.RuntimeDetour.dll
│   ├── MonoMod.Utils.dll
│   ├── Mono.Cecil.dll
│   └── Newtonsoft.Json.dll
└── InariHomeMenu/
    └── overlay/
        └── bin/
            └── Release/
                └── net8.0-windows/
                    ├── InariHomeMenu.exe
                    ├── paths.ini
                    └── 其余编译输出文件
~~~

### 切换到中文

插件新增“中文”语言，但不会在启动时强制切换。进入游戏主菜单时，插件会检查 InariChinese/select_zh.once：如果存在这个空文件，就切换到中文并删除该文件。可以在启动游戏前创建它：

    New-Item -ItemType File "$Game\InariChinese\select_zh.once"

英文和韩文保持不变，可继续通过游戏原有的语言切换功能选择。

## 卸载与排查

退出游戏后，删除上表中自行安装的 Doorstop 文件、配置、InariChinese/ 和 InariHomeMenu/。如果安装前备份过同名文件，请恢复备份。也可以把 doorstop_config.ini 中的 enabled 改为 false，暂时停用插件。

- 插件日志：游戏目录下的 InariChinese\inari_chinese_boot.log
- 控制面板快捷键日志：控制面板程序目录下的 hotkey.log
- 如果无法保存设置到 Program Files，控制面板会在自身目录写入 *.last_saved.cfg 副本。这些副本不会自动同步到游戏目录。

日志可能包含本机路径，请勿上传个人日志、配置副本或存档。

## 版权

游戏本体、原作文本及其他游戏素材的权利归原权利人所有。本仓库中的译文是根据游戏文本制作的非官方翻译。第三方组件遵循各自的许可证。

本仓库源码采用 MIT 许可证，详见 [LICENSE](LICENSE)。
