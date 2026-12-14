# 技术实现与验证

## 原生接口

从 Steam build 8988081 的 Linux 和 Windows depot 核对了游戏程序集。原生 Linux 版使用 Unity 2021.3.2f1，Windows 版使用 Unity 2019.4.24f1。工程使用游戏安装中的 Mono 基础类库和托管程序集构建，同一插件在两套程序集上均可编译。项目不打包游戏程序集、字体或翻译资源。

| 路径 | 已确认的原生行为 | 切换时使用的接口 |
| --- | --- | --- |
| 语言和设置 | `Localization.CurrentLanguage` 的 getter 读取 `GameOptions.Options.language`。setter 更新该字段并调用 `TryLoadLanguage`。非英文 CSV 值缓存于 `Localization.Translations`。游戏设置由 `GameOptions.SaveOptions` 经 `PlayerPrefs` 保存。 | 默认用 Harmony 为 getter 提供进程内覆盖，仍通过原生 `TryLoadLanguage` 加载。开启持久化后使用原生 setter 和选项保存方法。原生菜单改语言时会清除覆盖。 |
| 原生菜单流程 | `GBC.OptionsUI.OnSetLanguageButtonPressed` 设置语言后调用 `MenuController.ReturnToStartScreen`。游戏没有用于通知所有活动文本的语言变更事件。 | 热键切换时统一发起一次刷新。设置界面同步语言项和确认按钮。 |
| 菜单和文字组件 | UI 有 uGUI `Text`、TextMeshPro、旧式 `TextMesh` 和 GBC `PixelText`。`LocalizeUI`、`LocalizeRegularTextMesh`、`LocalizeTMPro` 和 `LocalizeFont` 主要在初始化阶段运行。 | 保留原始字符串与字体，复用组件的本地化逻辑。对常见动态 UI，只有当前显示值可以唯一匹配原生翻译表时才替换。主菜单卡片标题复用原生显示方法。 |
| 卡牌和规则手册 | Act 1 的卡面可以烘焙到纹理，Act 2 走像素渲染，Act 3 含独立卡面和规则手册字体。`PageContentLoader` 保存当前页实例。 | 用原有 `CardRenderInfo` 请求重绘。规则手册就地更新当前加载页和页眉。物品页直接写入本地化文字，以保留道具模型实例。 |
| 对话与字幕 | Act 1、Act 3 的 `TextDisplayer` 维护当前行与指示箭头。Act 2 的 `SequentialText` 逐字写入带透明字形的真实缓冲区。`FootageController` 缓存视频当前字幕行。 | 3D 对话保留英文原文，原地替换当前渲染文本并保留原始定时清理比较。说话卡牌嵌入的莱西台词从父级翻译行提取。Act 2 保留原协程与缓冲区，用文字揭示比例渲染目标语言。字幕刷新使用视频当前位置。 |
| 键盘 | `InputButtons` 使用 Rewired。实际键盘映射中 `Z` 同时对应 `Select` 和 `AltSelect`。开始画面的“任意键”使用独立的 `Input.anyKey`。 | 只保留配置键对应的 Rewired 键盘条目供热键使用。其他映射保留。标题提示为已消费的热键抑制这一次推进。原生 `KeyboardInputHandler`、Unity 输入框和 TMP 输入框优先接收输入。 |

快捷键和组件状态在 Unity 主线程处理。全局对象查询集中在实际切换时，以及按键发生时的输入焦点检查。组件缓存会清理场景卸载或运行中销毁的 Unity 对象。私有游戏成员在插件加载时完成绑定，绑定错误会写入 BepInEx 日志。

InscryptionAPI 的 `LocalizationManager` 给原生 CSV 加载加了自定义翻译处理，规则手册扩展也使用原生页数据。该项目沿用原生入口，依赖仅为 BepInEx 与其中的 HarmonyX。第三方 Mod 的自定义页面、语言和补丁组合需要单独验证。 [InscryptionAPI 源码](https://github.com/InscryptionModding/InscryptionAPI/tree/d007dbd)

## 验证记录

在独立游戏目录、隔离显示和独立的 Proton Experimental 11.0 前缀中测试。通过 X11 键盘事件发送热键，使用测试探针进入场景并记录实际渲染组件文字、字体和状态。发布包使用正式插件 DLL。

| 场景 | 观测结果 |
| --- | --- |
| Linux 原生及 Proton 标题与主菜单 | 标题的“按任意键开始”中英文原地切换，`Z` 按下后仍停留在标题提示。进入主菜单后继续切换。 |
| Linux 原生设置界面 | 设置页保持打开，语言选择、屏闪、屏幕抖动和对话速度等文字原地切换。 |
| Linux 原生 Act 1 | 战斗布置过程中，狼和白鼬的在场卡面双向可切。规则手册保持打开，空袭、守护者、物品女妖的鸟腿骨扇和页眉翻译重绘。莱西等待输入的当前行和嵌入台词可原地切换，限时对话仍会自动清除。 |
| Linux 原生 Act 2 | 起始岛与自然神殿切换后继续工作。在实际像素对话框中，观察到英文打字过程投影为未完成的中文行，随后继续显示完整中文。测试探针使用游戏对话框触发该行。 |
| Linux 原生 Act 3 | `Part3_Cabin` 的孤独的巫师机器人卡面、空袭规则手册页和卡面字体原地切换。 |
| Linux 原生 Kaycee’s Mod | `Ascension_Configure` 中的标题、新冒险、继续和退出等已显示菜单文字随切换更新。 |
| 键盘与默认持久化 | 一次长按只记一次切换，六次快速点按记六次。在启用原生键盘输入组件时，`z` 进入输入缓冲区而语言保持原值。默认模式下调用原生选项保存后，持久化语言仍为英文。Steam 安装目录的两份存档通过原始 SHA-256 校验。 |
| Proton 的 Act 1、备用键和持久化 | 打开的规则手册和莱西当前台词切换成功。配置 `F8` 后，`Z` 恢复原版操作。开启持久化并选择简体中文后，重启仍加载简体中文。 |

端到端的 Windows 原生和 macOS 验证需要对应系统。Proton 验证使用实际 Windows depot，经隔离前缀直接启动，Steam API 初始化在该模式下失败。视频字幕、部分动态复合文本、第三方翻译和完整通关流程仍需验证。

## 覆盖边界

某些物体自带图片文字、视频内嵌字幕、终端打字动画、逐帧更新的读数和第三方文本会沿用各自的渲染路径。遇到解析不唯一的旧字符串时，游戏会在下一次正常生成该文本时使用当前语言。不同语言文字长度可能改变局部换行。Act 2 当前行按揭示比例更新，等待、语音和游戏事件的位置沿用该行开始时的时序。规则手册只刷新已实例化的页面内容，随后翻到的页面按当前语言生成。

## 1.1.0 游戏内改键

按下 `RebindKey` 后，插件临时停用玩家 0 已启用的 Rewired 键盘绑定，捕获按键后恢复原绑定并保留新主键。仅在等待输入且收到按键时查询候选键。BepInEx 的 `KeyboardShortcut` 负责组合键匹配和配置序列化。改键不会改变语言持久化选项。失焦或等待 10 秒后取消。直接读取 Unity 输入的其他 Mod 仍可能响应同一次按键。

Linux 原生隔离副本实测从 Z 改到 F8，重启读取 F8，随后录入左 Shift + J。单按 J 没有触发，组合键连续两次完成双向切换。隔离环境未连接 Steam API。本节仅记录新版改键测试，上表为 1.0.0 的覆盖记录。

## 1.2.0 原版设置页

在 `GBC.OptionsUI.Start` 后复制已隐藏的 `setLanguageButton`，清除副本的委托并绑定改键入口。沿用原生碰撞区域、像素字体、缩放与悬停边框。仅在游戏设置选项卡处于活动状态时检查原版确认按钮是否可见，原版确认优先。切换选项卡时取消本页发起的录入。配置仍写入 BepInEx 的 ToggleKey。

Linux 原生隔离副本实测通过主菜单打开设置，点击按钮录入左 Shift + J，立即切换到中文，再点击按钮改回 Z。另测试了 Esc 取消、换页取消及原版语言确认按钮的显示与恢复。未在 Windows、Proton 或 macOS 上复测新版入口。
