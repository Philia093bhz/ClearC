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

1. 从[发行页](https://github.com/Philia093bhz/ClearC/releases/latest)下载便携版 ZIP，解压后运行 `ClearC.exe`。适用于装有 .NET Framework 4.8 或 4.8.1 的 Windows 10/11。
2. 在首页点击 **一键清理**，程序会自动扫描并永久删除满足保留规则的用户临时文件和浏览器缓存。完成后可查看分项报告。
3. 要清更多缓存，点击 **扫描深度清理**，核对一份预计体积和分类摘要后确认。要逐项控制时，打开 **高级清理** 预览、导出或勾选项目。

程序右上角可切换简体中文与 English。常规扫描无需管理员权限。程序未做数字签名。

## C 盘空间救急

当 C 盘剩余空间不超过 5 GiB 时，程序打开「空间救急」。点击 **清理系统文件** 可启动管理员模式的 Windows 磁盘清理，由 Windows 判断并列出可清除的更新残留、传递优化文件、旧版安装等项目。关闭磁盘清理窗口后可查看该时段可用空间的变化。**Windows 存储设置** 和 **查找最大目录** 可继续定位已安装应用、用户资料及大型文件的占用。

**检查系统占用** 汇总 C 盘回收站、旧版安装、Windows 更新下载、错误报告、Installer 缓存、休眠和分页文件。表中的已读取体积是占用线索，Windows 系统清理界面负责计算可回收空间。无法完整读取的目录会标记跳过项。高级清理的预览另外显示保留期和跳过原因。

## 功能

| 功能 | 可执行的操作 |
| --- | --- |
| 一键清理 | 自动处理已过保留期的用户临时文件和浏览器缓存。 |
| 深度清理 | 加入应用缓存、缩略图、着色器和开发工具下载缓存，扫描后统一确认一次。 |
| 高级清理 | 查看和导出逐项清单。旧系统临时文件、错误报告、转储与归档系统日志需要在这里明确选择。 |
| 空间分析 | 对 C 盘目录按逻辑大小排序、显示占比并逐级查看，列出最大 100 个至少 100 MiB 的可访问文件。 |
| 重复文件 | 在指定 C 盘目录中，对至少 1 MiB 的同大小文件使用 SHA-256 查找内容相同的组，可打开报告或导出。 |
| 系统工具 | 查看或清空 C 盘回收站，打开 Windows 存储设置、已安装应用、磁盘清理与 DISM。 |

重复文件扫描只读取文件，保留所有副本。目录占比以已扫描的逻辑字节为分母，磁盘压缩、硬链接和无法访问的项目会影响它与系统实际占用的对应关系。

Windows 磁盘清理中的 **清理系统文件** 会列出系统支持的更新清理、传递优化和旧版 Windows 安装等项目。DISM 需要管理员授权，仅作用于安装在 C 盘上的当前 Windows 系统。

<details>
<summary>清理范围与保留期</summary>

| 直接清理范围 | 最短保留期 |
| --- | ---: |
| 用户临时文件、Chromium 和 Firefox 网页缓存 | 2 天 |
| 图形和着色器缓存、资源管理器缩略图、Discord、VS Code 等应用缓存 | 2 天 |
| Windows 临时文件、WER 错误报告和崩溃转储 | 7 天 |
| npm、pip、NuGet 和 Yarn 下载缓存 | 7 天 |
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

测试会在当前用户的 LocalAppData 下创建独立目录，覆盖自动规则范围、空间统计、重复内容、文件链接、文件占用、变更和取消操作。[GitHub Actions](https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml) 自动在 Windows 上运行同一套验证。

## 设计参考

分类清理和可选规则参考 [C Cleaner Plus](https://github.com/Kiowx/c_cleaner_plus) 与 [BleachBit](https://www.bleachbit.org/features)。目录占比和逐级定位参考 [WinDirStat](https://windirstat.net/)、[SquirrelDisk](https://github.com/adileo/squirreldisk) 与 [Bytopsy](https://bytopsy.com/)。重复文件功能参考 [Czkawka/Krokiet](https://github.com/qarmin/czkawka)。

Microsoft 文档 · [磁盘清理](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr) · [组件存储清理](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder) · [.NET Framework 版本](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server)

ClearC 使用 [MIT 许可证](LICENSE)。
