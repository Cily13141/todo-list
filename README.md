# 今日清单 · Todo List

一款中文 Windows 桌面清单。把今天要做的事放在半透明小窗里，随时切换到周计划、月计划，或集中查看之前没完成的任务。数据保存在本机，无需登录。

## 从源码运行

在 64 位 Windows 10 或 11 上使用 .NET Framework 4.8 和 Windows PowerShell 5.1。下载并解压源码，在可写的项目目录打开 PowerShell，执行以下命令。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\今日清单.exe
~~~

构建脚本使用系统自带的 C# 编译器，无需安装 Visual Studio。再次编译前，请从系统托盘退出正在运行的程序。

## 使用

- 在日、周、月视图中安排任务，添加子任务和备注。任务可标记为待办、已完成或未完成。
- 在未完成列表里回到任务原来的日期。用习惯打卡记录每天的进度，在月末整理复盘。
- 复制计划模板，按模板填写后批量导入。下面是一段每日计划示例。

~~~text
【每日计划】2026-12-15
- [ ] 09:00 | 整理书桌
- [ ] 14:00 | 准备读书会
  - [ ] 选出两个讨论问题
~~~

## 数据与备份

主数据保存在程序旁的 `data/tasks.json`。换电脑或升级前，先导出 ZIP 备份。到新版本右上角菜单选择「恢复备份」，载入 ZIP 或 JSON。恢复会替换当前数据。备份含个人任务、复盘和规划偏好，请妥善保存。

公开版不包含个人同步脚本、账号凭据或真实清单。仓库采用文件白名单，新增文件时请检查 `git status`。

## 开发与测试

在完成构建后运行以下命令。测试使用独立的临时目录，不读取个人清单。

~~~powershell
$dir = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
$p = Start-Process '.\今日清单.exe' -ArgumentList "--self-test `"--test-dir=$dir`"" -Wait -PassThru
Get-Content (Join-Path $dir 'test-result.txt') -Encoding UTF8
if ($p.ExitCode -ne 0) { throw '自测失败' }
~~~

可选的独立清空工具使用 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\clear.ps1` 编译。它与主程序共用数据，执行清空前请先备份。

## 许可证

[MIT](LICENSE)
