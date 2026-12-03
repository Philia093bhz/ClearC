# ClearC

便携式 Windows C 盘清理工具。提供简体中文和 English 界面，可在右上角切换。

## 使用

1. 解压发行包并运行 `ClearC.exe`。适用于装有 .NET Framework 4.8 或 4.8.1 的 Windows 10/11。程序为 AnyCPU，使用系统里的 Framework。常规扫描无需管理员权限。
2. 点击 **扫描 C 盘**。默认勾选达到最短保留期的用户临时文件和浏览器缓存。选中某行，再点击 **预览文件** 可查看路径、大小和跳过数量，也可导出候选清单。
3. 勾选所需类别，点击 **清理所选**。确认后会永久删除这批扫描过且复核成功的文件。结果中会显示已删除项的逻辑大小、跳过项和操作期间 C 盘可用空间的变化。停止后已经删除的文件会保持删除状态。
4. **大文件** 页可查找 100 MiB 起、按大小排列的前 100 项，支持打开所在文件夹和导出清单。
5. **系统工具** 提供 C 盘回收站查询与清空、Windows 存储设置、已安装应用、磁盘清理和 DISM 组件维护。磁盘清理中的 **清理系统文件** 可查看更新清理、传递优化和旧版 Windows 安装等选项，实际项目取决于系统。DISM 会请求 UAC，仅作用于位于 C 盘的当前 Windows 系统。

| 直接清理范围 | 最短保留期 |
| --- | ---: |
| 用户临时文件、Chromium 和 Firefox 网页缓存 | 2 天 |
| 图形与着色器缓存、资源管理器缩略图、Discord 和 VS Code 缓存 | 2 天 |
| Windows 临时文件、WER 错误报告和崩溃转储 | 7 天 |
| npm、pip 和 NuGet 下载缓存 | 7 天 |
| 归档 CBS 日志 | 14 天 |

直接清理采用预设路径，保留目录本身。创建或修改时间处于保留期内的文件会保留。多硬链接、重解析点、离线、只读、系统、锁定、缺少权限和无法核验的文件会跳过。启用的浏览器规则覆盖常规配置目录中的网页、代码和图形缓存。浏览历史、登录数据、密码、Cookie、注册表、文档、下载目录、Windows Installer 和驱动仓库不在直接清理范围内。自定义用户资料路径如果离开 C 盘或当前用户目录，对应规则会跳过。

每类扫描保留最多 25,000 个候选，达到上限时界面会提示可再次扫描。磁盘压缩、并发写入、文件仍被其它进程持有等因素会影响实际释放空间。系统功能使用 Windows 自己的界面或命令。源代码与应用没有遥测或自动更新逻辑。构建产物无 Authenticode 签名。

## English

ClearC is a portable Windows C: drive cleaner. Run `ClearC.exe` on Windows 10/11 with .NET Framework 4.8 or 4.8.1. Use the top-right button to switch languages.

- **Cleanup** previews known temporary files, browser and app caches, shader caches, thumbnails, Windows Error Reporting files, dumps, archived servicing logs and developer download caches. The default selection covers aged user temporary files and browser caches. Categories retain files created or updated within the last 2, 7 or 14 days. Review the preview and confirm before permanent removal.
- **Large files** lists the 100 largest accessible files of at least 100 MiB. Open their containing folders or export a text report.
- **Windows tools** includes the C: Recycle Bin, Storage settings, Installed apps, Disk Cleanup and DISM. Use **Clean up system files** in Disk Cleanup for the options exposed by Windows, such as Windows Update Cleanup, Delivery Optimization or previous installations. DISM requests elevation and is only available when Windows is installed on C:.

Direct cleanup checks file identity and path on the opened handle, skips hard links and reparse points, and limits each category to 25,000 candidates per scan. Logical bytes and observed free-space changes are reported separately. ClearC includes no telemetry or automatic update mechanism. The executable is unsigned.

## Build and test / 构建与测试

Requires .NET SDK 8 or later. Build the executable with:

```powershell
dotnet build ClearC.csproj -c Release
```

The portable executable is `bin/Release/net48/ClearC.exe`. Run the fixture tests on Windows with LocalAppData on C:

```powershell
dotnet build tests/ClearC.Tests.csproj -c Release
.\tests\bin\Release\net48\ClearC.Tests.exe
```

The fixture uses a unique directory under the current user's LocalAppData. It exercises scanning, overlapping rules, links, locked files, changed files and cancellation. The bundled GitHub Actions workflow builds ClearC and runs the fixture on Windows.

Microsoft documentation: [Disk Cleanup](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr), [component store cleanup](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder), [installed .NET Framework versions](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server).

## License / 许可证

MIT.
