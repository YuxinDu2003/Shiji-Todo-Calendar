# 参与拾记的开发

欢迎反馈自己在使用中遇到的具体问题。报告界面问题时，请写明拾记版本、Windows 版本、显示缩放比例、操作步骤、预期结果和实际结果。截图请遮住私人记录，也请勿提交个人数据库、图片目录、口令文件或备份。

## 运行项目

### Windows 11

准备 .NET 10 SDK 和 .NET Framework 4.8 Developer Pack。在仓库根目录打开 PowerShell。

```powershell
dotnet build app -c Release
& ".\app\bin\Release\net48\拾记.exe"
```

调试前先从托盘退出已运行的拾记。程序有单实例限制。测试用的数据库会保存在构建输出目录，清理构建产物时可能被删除，请使用示例数据。

检查 WPF 布局时运行 `dotnet run --project tests-wpf -c Release`。测试会创建透明窗口，需要可用的桌面会话。

### Linux x64

需要 Bash、curl、unzip、Python 3、系统 SQLite 库 `libsqlite3.so.0` 和 .NET SDK 运行依赖。在仓库根目录运行以下命令。

```bash
bash build.sh
```

脚本在项目的 `.build/` 中准备 SDK 和编译所需的参考程序集，运行核心测试，然后将 Windows 程序、配置、使用说明和许可声明输出到 `dist/拾记/`。这个构建过程可以在 Linux 上完成，运行图形界面需要 Windows。

## 代码地图

| 想改的部分 | 建议从这里读起 |
| --- | --- |
| 窗口、日历和桌面小窗 | [Main.cs](app/Main.cs)、[Ui.cs](app/Ui.cs)、[Widget.cs](app/Widget.cs) |
| 拖动排序、重复任务和撤销 | [Ordering.cs](app/Ordering.cs)、[Planner.cs](app/Planner.cs)、[History.cs](app/History.cs) |
| 图文心笺和草稿 | [Journal.cs](app/Journal.cs)、[Editor.cs](app/Editor.cs) |
| 本地数据库、备份与回收站 | [Store.cs](app/Store.cs)、[Trash.cs](app/Trash.cs) |
| 昼夜、四季和圆满动效 | [Themes.cs](app/Themes.cs)、[Night.cs](app/Night.cs)、[Festival.cs](app/Festival.cs) |
| 年度回忆录 | [YearData.cs](app/YearData.cs)、[Yearbook.cs](app/Yearbook.cs) |

## 提交修改

1. Fork 仓库，在自己的分支上完成一项改动。
2. 数据或排序逻辑有改动时，在 `tests/` 补充能复现问题的用例。核心测试在 Linux 上调用系统 SQLite，使用已有 .NET 10 SDK 时可直接运行 `dotnet run --project tests`。
3. 参考[验证清单](TESTING.md)检查受影响的操作。修改界面时，建议对照昼夜模式、窄窗口和较高的 Windows 缩放比例。
4. 在 Pull Request 里说明变化、测试结果和未验证的部分。变更数据库结构时，请注明对旧数据和备份恢复的影响。

## 发布自己的版本

仓库使用 [MIT 许可证](LICENSE)。独立发布修改版时，请保留原有的版权和许可声明。建议在介绍中说明你的版本有哪些改动，方便用户识别。

仓库中的「生成 Windows 发布草稿」工作流可在默认分支手动运行。先同步更新 `app/Shiji.csproj` 中的版本号、使用说明和更新日志。工作流会运行测试、编译程序、打包、计算 SHA-256，并在 Releases 中创建草稿。确认版本号和附件无误后，再手动发布。重复使用已发布的版本号不会覆盖原有发布。
