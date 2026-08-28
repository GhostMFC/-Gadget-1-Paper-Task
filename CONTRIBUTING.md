# 贡献指南

欢迎提交 issue、建议和 pull request。这个项目刻意保持很小：一个 Windows 桌面任务便签，尽量不引入复杂依赖。

## 开发

1. 修改 `PaperTaskWidget.cs`。
2. 运行 `build_task_widget.bat` 生成 `PaperTaskWidget.exe`。
3. 手动启动程序，检查添加任务、完成任务、右键菜单、托盘显示和宽度设置。

## 提交建议

- 不要提交 `paper_task_data/`，这里是个人任务记录。
- 不要提交 `PaperTaskWidget.exe`，编译产物建议放到 GitHub Releases。
- 保持功能简单、离线可用、启动快速。
- UI 文案可以中文优先，但代码内部尽量保持清晰易读。
