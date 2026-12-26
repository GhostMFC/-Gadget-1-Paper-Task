# 纸上任务

一张可以直接书写的 Windows 桌面便签。点击任务右侧留白即可完成，今日完成的内容会在换日后自动归档。

[下载 Windows 版 v1.0.0（ZIP）](https://github.com/GhostMFC/-Gadget-1-Paper-Task/releases/download/v1.0.0/PaperTaskWidget-v1.0.0.zip) · [全部版本](https://github.com/GhostMFC/-Gadget-1-Paper-Task/releases)

## 特性

- 拖动窗口四边或四角自由缩放，自动记住位置和大小。
- 不在任务栏占位置，不置顶压住其它软件。
- 支持系统托盘：双击托盘图标显示或隐藏便签。
- 直接编辑任务，长文本自动换行。底部输入框支持一次粘贴多行任务。
- 点击每行右侧留白即可完成任务，无需显示边框。
- 可选纸张颜色、自定义颜色、背景透明度、字体、字号、序号、山景和交互动效。
- 长列表支持平滑滚动，滚动条在滚动或指针靠近右侧时显示。
- 自动保存当前任务、今日已完成任务和每日历史归档。
- 离线运行，无第三方依赖。

## 运行

将 ZIP 解压到可写的文件夹，双击 `PaperTaskWidget.exe` 即可使用。程序需要 Windows 和 .NET Framework 4.8，插画与图标已内置。

旧版用户请先从托盘退出旧版，再将新版 EXE 放在原来的 `paper_task_data` 旁边。再次双击会唤出已运行的便签。

也可以双击 `run_task_widget.bat`。如果当前目录没有 `PaperTaskWidget.exe`，启动脚本会尝试先编译再运行。

## 使用

- 在底部写任务，按 `Enter` 或点击加号添加。`Ctrl+N` 跳到输入框，`Ctrl+S` 立即保存。
- 点击任务文字直接编辑。清空一行后移开焦点即可移除该行。
- 点击任务右侧留白或在编辑时按 `Ctrl+Enter` 完成任务。在「已完成」栏点击回转箭头可以恢复。
- 拖动顶部或序号移动便签，也可以按住 `Ctrl` 拖动。窗口较矮时会自动收起插画。
- 点击右上角的调节图标或按 `Ctrl+,` 打开「外观与设置」。背景透明度设为 100% 时仅保留文字和操作控件。
- 右键纸面或点击「···」可以设置宽度、打开记录、隐藏到托盘或退出。
- 托盘图标右键也有显示、隐藏、打开记录和退出。

## 数据位置

程序会在同目录下创建 `paper_task_data/`：

- `current_tasks.txt`：当前未完成任务。
- `completed_today.txt` / `completed_today.json`：今日已完成任务。
- `archive/`：每天换日后，前一天的已完成任务会自动归档到这里。
- `settings.json`：窗口位置、大小、配色及显示设置。

`paper_task_data/` 包含个人数据，分享程序时请只发送 EXE。

## 从源码构建

构建脚本调用 Windows 自带的 .NET Framework MSBuild 编译 WPF 界面和 C# 源码。请保留项目文件、`Note.xaml` 和 `assets` 目录，先从托盘退出运行中的便签。

在项目目录双击或运行以下脚本。

```bat
build_task_widget.bat
```

构建完成后会在同目录生成以下文件。

```text
PaperTaskWidget.exe
```

## 打包发布

运行 `release_pack.bat` 会重新编译并生成 `dist/PaperTaskWidget-v1.0.0.zip`，其中包含程序、启动脚本、使用说明和许可证。

## 开源协议

MIT License。详见 [LICENSE](LICENSE)。
