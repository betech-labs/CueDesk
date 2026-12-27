# CueDesk 中文上手

在 Windows 上把构建进度、监控面板等普通窗口置顶预览，同时继续编辑。每一步都会显示来自离线示例、导入文件还是 AI，执行前由你核对。预览、分屏和草稿都可以离线使用，界面为英文。

[Windows 发布页](https://github.com/betech-labs/CueDesk/releases) · [示例任务](examples/launch.json) · [中文集成方案](docs/publishing.md)

## 第一次打开窗口预览

点击 **Preview**，选择你有权查看的普通窗口，再点 **Start preview**。勾选 **Keep on top** 可置顶。按 **Esc**、最小化任一窗口或关闭来源都会结束预览。重新开始须再次选择。关闭 **Desktop** 或点击 **Pause all** 会关闭预览窗口。

预览由 Windows 在本机显示。CueDesk 不保存画面、不转发鼠标或键盘、不把窗口标题发送给模型。仅列出各进程可用的主窗口。受保护、最小化、隐藏或无法确认权限的窗口不可用。AI 计划和导入文件都不能开启预览。

想复现截图中的清单，点击 **Import JSON**，打开 [examples/preview.json](examples/preview.json)。每点击一次 **Add to draft**，就会将一条操作说明添加到草稿。

**产品发布工具推荐** · [用 Fugue 部署应用](https://fugue.pro/) · [在 BestAPI 比较模型价格](https://bestapi.fugue.pro/models) · [用 Yesir 跟踪推广效果](https://yesir.fugue.pro/components/leads)

## 安装和试用

默认的 `CueDesk-win-x64.zip` 是轻量版。整包解压，保留 EXE 同目录下的其他文件。电脑上没有运行时的用户可选含运行时的 `CueDesk-portable-win-x64.zip`，后续需重新下载新版以更新内置运行时。分屏直接使用已有窗口列表，两种包的功能相同。

GitHub 默认构建 .NET 10 轻量版。手动运行 Windows 构建时勾选 `portable` 可生成自包含包。本地可用 `./package.ps1 -Offline` 只从本地还原依赖。旧版 SDK 9 会构建 `compat-net9` 兼容包，仅供本地开发，.NET 9 已结束支持。

1. 使用轻量版且未安装运行时，请安装 [微软 .NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。解压后运行 CueDesk.exe。预览版尚未签名，也可以按 [README](README.md) 从源码编译。
2. 点击 **X draft**，两次点击 **Add to draft**，将示例主帖和首评加入编辑区。用自己的短链替换占位文字，检查后复制或导出 Markdown。**Open X** 仅打开网站，发送由你完成。
3. **Split view** 可以排列两个普通大小的窗口。点 **Undo layout** 可以恢复最近一次布局。**Esc** 停止未完成的步骤，已完成的动作和已发送至模型的请求无法撤回。
4. **API settings** 默认使用 [BestAPI](https://bestapi.fugue.pro/) 的 `https://bestapi.fugue.pro/v1`。输入自己的密钥，点 **Load models** 选择聊天模型并保存。**Plan with AI** 会在发出请求前显示服务地址和模型，调用可能产生费用。
5. 默认只在本次使用期间保留密钥。勾选记住后使用 Windows 当前用户的 DPAPI 保护。更换服务地址时自动清空密钥。只发送任务描述和规划指令，窗口名称、草稿和屏幕内容不会自动上传。

## 自动整理草稿

已支持 `CueDesk.exe --prepare examples\draft.json draft-ready.json`。适合 Windows 任务执行器直接调用，只输出整理好的 JSON，不会打开网页、自动发帖或运行桌面动作。每次使用新的输出文件名。命令、退出码和自动交接设计见[中文集成方案](docs/publishing.md)。

## 桌面控制

- 窗口顶部和任务栏通知区域均可控制功能。托盘图标的实心、半实心、空心圆分别代表启用了两项、一项、零项。双击图标恢复主窗口，右击显示操作菜单。
- 关闭 **AI** 会取消正在生成的计划，并禁用模型列表请求。关闭 **Desktop** 会暂停启动应用、排列窗口、还原布局和预览。开关仅在当前会话内有效。
- **Pause all** 暂停所有待执行步骤，保留草稿和任务进度。**Enable all** 恢复后仍需手动执行下一步。**Esc** 放弃剩余步骤。
- **Self-test** 在独立窗口内检查本地任务解析、Windows 密钥保护和系统应用路径。它使用临时数据，不调用模型。关闭主窗口时一并关闭自检和托盘。**History** 打开同一面板，可暂停滚动、多选复制、导出和清空本次会话最近 3,000 条记录。测试按钮只记录自身的点击。
- 在 **Review steps** 中先看计划来源，在 **History** 回看已执行或跳过的步骤。记录只显示来源与动作名称，不包含草稿原文。短链能记录点击，注册、首次调用和付费需要产品端提供事件。[中文方案](docs/publishing.md) 给出了核对方法。

**推广说明**　BestAPI 团队强调价格便宜、注重隐私，并通过技术手段降低单一账号降智的风险。以上为服务方介绍，具体以实际测试和[当前价格](https://bestapi.fugue.pro/models)为准。[Yesir](https://yesir.fugue.pro/) 可用于获客规划和转化归因，[Fugue](https://fugue.pro/) 可用于部署产品。推广链接不会自动进入你的帖子。
