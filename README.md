<p align="center">
  <img src="docs/clearc-cover.webp" alt="ClearC 封面：深蓝背景上的青色硬盘" width="900">
</p>

<h1 align="center">ClearC</h1>

<p align="center">便携式 Windows C 盘清理工具，支持清理预览、大文件定位和系统维护。</p>

<p align="center">
  <strong>简体中文</strong> · <a href="README.en.md">English</a>
  <br>
  <strong><a href="https://github.com/Philia093bhz/ClearC/releases/latest">下载 Windows 便携版</a></strong> · <a href="https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml">Windows 构建与测试</a> · <a href="LICENSE">MIT 许可证</a>
</p>

## 快速开始

1. 从[发行页](https://github.com/Philia093bhz/ClearC/releases/latest)下载便携版 ZIP，解压后运行 `ClearC.exe`。适用于装有 .NET Framework 4.8 或 4.8.1 的 Windows 10/11，常规扫描无需管理员权限。
2. 点击 **扫描 C 盘**。选中分类后点击 **预览文件**，即可查看文件路径、大小和跳过数量，也可导出候选清单。默认勾选达到保留期的用户临时文件和浏览器缓存。
3. 勾选分类并点击 **清理所选**。确认后会永久删除复核成功的候选文件。结果页分别显示文件逻辑大小和 C 盘可用空间的变化。停止操作时，已经删除的文件不会恢复。

程序右上角可切换简体中文与 English。v1.0.0 便携包约 56 KiB，程序未做数字签名。

## 功能

| 功能 | 可执行的操作 |
| --- | --- |
| 分类清理 | 预览并清理临时文件、浏览器及应用缓存、缩略图、着色器缓存、崩溃转储、归档日志和开发工具下载缓存。 |
| 大文件 | 列出 C 盘上至少 100 MiB 的前 100 个最大可访问文件，支持打开所在文件夹和导出清单。 |
| 系统工具 | 查看或清空 C 盘回收站，打开 Windows 存储设置、已安装应用和磁盘清理，并通过 DISM 分析或清理组件存储。 |

在 Windows 磁盘清理中点击 **清理系统文件**，可查看更新清理、传递优化和旧版 Windows 安装等可用项目。DISM 需要管理员授权，仅用于安装在 C 盘上的当前 Windows 系统。

<details>
<summary>清理范围与保留期</summary>

| 直接清理范围 | 最短保留期 |
| --- | ---: |
| 用户临时文件、Chromium 和 Firefox 网页缓存 | 2 天 |
| 图形和着色器缓存、资源管理器缩略图、Discord 与 VS Code 缓存 | 2 天 |
| Windows 临时文件、WER 错误报告和崩溃转储 | 7 天 |
| npm、pip 和 NuGet 下载缓存 | 7 天 |
| 归档 CBS 维护日志 | 14 天 |

直接清理保留目录本身，并在删除前使用系统文件句柄复核身份和路径。创建或修改时间仍在保留期内的文件会保留。工具跳过多硬链接、重解析点、离线文件、只读或系统文件，以及处于占用状态、缺少权限或无法复核的文件。

浏览历史、登录数据、密码、Cookie、注册表、文档、下载目录、Windows Installer 与驱动仓库不在直接清理范围内。浏览器规则覆盖常规配置目录中的网页、代码和图形缓存；自定义用户资料路径如果离开 C 盘或当前用户目录，对应规则会跳过。

每类扫描最多保留 25,000 个候选，达到上限后可再次扫描。磁盘压缩、并发写入和其它进程持有文件等因素会影响实际释放空间。程序没有遥测或自动更新逻辑。

</details>

## 构建与测试

需要 .NET SDK 8 或更高版本。在仓库根目录运行以下命令。

```powershell
dotnet build ClearC.csproj -c Release
```

便携程序位于 `bin/Release/net48/ClearC.exe`。在 LocalAppData 位于 C 盘的 Windows 环境中运行测试。

```powershell
dotnet build tests/ClearC.Tests.csproj -c Release
.\tests\bin\Release\net48\ClearC.Tests.exe
```

测试会在当前用户的 LocalAppData 下创建独立目录，覆盖扫描、规则重叠、文件链接、占用、变更和取消操作。[GitHub Actions](https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml) 自动在 Windows 上运行同一套验证。

Microsoft 文档 · [磁盘清理](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr) · [组件存储清理](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder) · [.NET Framework 版本](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server)

ClearC 使用 [MIT 许可证](LICENSE)。
