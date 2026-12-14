# InscryptionLanguageToggle

在《邪恶冥刻》中按 **Z**，立即在英文和简体中文之间切换。Mod 使用游戏自带的翻译和字体，并刷新已经显示的规则手册、卡牌、对话及常见菜单文本。切换时会在右上角短暂显示当前语言。默认只对当次运行生效。

Press **Z** to switch between English and Simplified Chinese in-game. The mod uses the game's translations and fonts and updates open rulebook pages, cards, dialogue, and common UI. The key, languages, notification, and persistence are configurable.

## 游戏内改键 · Change the shortcut

打开 **设置 → 手柄图标（第一页）**，点击语言选择器下方的 **语言切换键**，按下新键即可自动保存。设置组合键时，先按住 Ctrl、Shift 或 Alt，再按主键。按 Esc 取消，或重新绑定 Z 恢复默认。离开当前选项卡也会取消录入。

如果刚用箭头选了其他语言，这个位置会优先显示原版语言确认按钮。用箭头选回当前语言即可重新看到改键按钮。也可以在设置页外按 F7 快速改键。

Open **Options → Gameplay** (the gamepad tab), click **Language Key** below the language selector, then press the new key or combination. Changes apply immediately and persist across restarts. Press Esc to cancel. If the native language confirmation is visible, select the current language again to reveal the shortcut. F7 remains available as an alternative.

## 安装 · Installation

1. 安装 [BepInExPack for Inscryption 5.4.2306](https://thunderstore.io/c/inscryption/p/BepInEx/BepInExPack_Inscryption/)。
2. 从 [GitHub Releases](https://github.com/pengstem/InscryptionLanguageToggle/releases/latest) 下载 ZIP 或 DLL。使用 Thunderstore 或 r2modman 时，将 `dist/InscryptionLanguageToggle-1.2.0.zip` 导入 Inscryption 配置档。手动安装时，将 `dist/InscryptionLanguageToggle.dll` 放入游戏目录的 `BepInEx/plugins/`。
3. 通过 BepInEx 启动游戏，再按 **Z**。首次启动后会生成配置文件。

   On Windows with manual installation, use the loader entry point provided by the game-specific pack. On Linux with Proton and a manual Steam install, set the Steam launch option to `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

原生 Linux Steam 版使用包内的 `run_bepinex.sh`。如果启动器报告找不到 `libdoorstop.so`，在游戏副本或安装目录中运行以下命令，然后将 Steam 启动选项设为 `./run_bepinex.sh %command%`。macOS 独立运行的安装路径按 BepInEx 文档配置，当前没有 macOS 实机验证。 [BepInEx 原生 Steam 启动文档](https://docs.bepinex.dev/articles/advanced/steam_interop.html)

```sh
chmod u+x run_bepinex.sh
ln -s doorstop_libs/libdoorstop_x64.so libdoorstop.so
```

## 配置 · Configuration

如需更改改键入口或语言，编辑 `BepInEx/config/dev.nastem.inscryptionlanguagetoggle.cfg`，再启动游戏。

```ini
[General]
Enabled = true
ToggleKey = Z
RebindKey = F7
PrimaryLanguage = English
SecondaryLanguage = ChineseSimplified
ShowNotification = true
PersistLanguage = false
```

- `RebindKey` 控制额外的改键快捷键。设为 `None` 仅保留设置页入口。若它和 `ToggleKey` 主键相同，优先切换语言。关闭语言提示仍会显示改键提示。
- 手柄和鼠标照常工作。原版用 `Z` 作选择和备用选择。启用 Mod 且使用 `Z` 时，Mod 会在本次运行中停用 Rewired 里绑定到该键的动作。改成 `ToggleKey = F8` 可恢复原版 `Z` 操作。
- 支持 `F8` 等 Unity 键名和 `Z + LeftShift` 等 BepInEx 组合键。组合键也会保留其主键给 Mod。输入框、终端和卡牌命名期间，文字输入优先。
- 语言名使用原生枚举。可选 `English`、`French`、`Italian`、`German`、`Spanish`、`BrazilianPortuguese`、`Turkish`、`Russian`、`Japanese`、`Korean`、`ChineseSimplified`、`ChineseTraditional`。当前语言在所选语言对以外时，首次按键会切到 `PrimaryLanguage`。
- 将 `PersistLanguage` 设为 `true` 会写入游戏的语言设置，供下次启动使用。移除 Mod 时删除其 DLL 即可。

The vanilla game binds **Z** to Select and Alt Select. The mod reserves its configured main key in Rewired while enabled. Use **F8** to keep the vanilla **Z** actions. Save progress is managed by the game separately from the language option.

## 构建 · Build

安装 .NET SDK 8 或更新版本。构建使用你本机的游戏和 BepInEx 程序集。运行脚本另需 Bash 和 Python 3。

```sh
./build.sh "/path/to/Inscryption" "/path/to/BepInEx/core"
```

如果 BepInEx 已安装在该游戏目录中，可以省略第二个参数。也可以用环境变量 `GameManagedDir` 指定直接包含 `Assembly-CSharp.dll` 的目录。

```powershell
dotnet build InscryptionLanguageToggle.csproj -c Release -p:GameDir="C:\Games\Inscryption"
```

脚本生成 `dist/InscryptionLanguageToggle.dll` 和 Thunderstore ZIP。直接运行 `dotnet build` 时，DLL 位于 `bin/Release/netstandard2.1/`。打包文件只含 Mod 和发布元数据。 [Thunderstore 打包格式](https://wiki.thunderstore.io/mods/creating-a-package)

## 已知限制 · Limitations

已显示的静态文本和有专门刷新路径的界面覆盖最好。带实时变量的部分消息、烘焙在图片或材质中的文字，以及缺少原生翻译的自定义 Mod 文本，可能保留原文或在界面正常重绘后更新。语音、视频和当前对话计时沿用游戏行为。

开发者可参阅 [技术实现与验证记录](docs/TECHNICAL.md)。

## 许可证 · License

本项目使用 [MIT 许可证](LICENSE)。
