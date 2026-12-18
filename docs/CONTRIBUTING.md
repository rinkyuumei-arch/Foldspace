# 参与 Foldspace 开发

欢迎[报告问题或提出想法](https://github.com/rinkyuumei-arch/Foldspace/issues)。反馈时请说明版本、操作步骤和预期效果，截图中请遮住账户名和个人路径。

## 找到相关代码

| 路径 | 内容 |
| --- | --- |
| [src/Foldspace.cs](../src/Foldspace.cs) | 程序入口、侧栏窗口与停靠交互 |
| [src/Core](../src/Core/) | 首次运行、配置迁移、Windows 集成 |
| [src/Desktop](../src/Desktop/) | 桌面预览、文件监测、快照与复原 |
| [src/Interface](../src/Interface/) | 星轨、主题、图标、欢迎页与寻星 |
| [src/Settings](../src/Settings/) | 设置中心、入口管理、健康检查及个性化 |
| [assets](../assets/) | 图标、开场素材和说明截图 |

## 编译、打包与验证

在 64 位 Windows 上使用 .NET Framework 4.8 和 PowerShell。在独立源码目录下执行以下命令。

```powershell
.\scripts\build.ps1
$archive = .\scripts\package.ps1
.\tests\VerifyPackage.ps1 -Archive $archive.Path
```

编译结果在 `dist\app\Foldspace.exe`。打包脚本会另行编译，只将程序、许可和使用说明放入 `dist` 下的 ZIP。已存在的同名包会保留，重新打包前可以先将旧包另存。新增源码时请同步更新 [build.ps1](../scripts/build.ps1) 中的清单。

只验证自己信任的构建。验证脚本会在临时目录执行包内程序，检查界面、开场和迁移，再分别启动 Windows PowerShell 跑五组测试。文件监测用例需要等待约 33 秒。生成的测试截图和日志可能包含本机应用名称，请在分享前检查。

文件测试子进程使用 `RemoteSigned`，仅对该次调用生效。单独验证时可运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\VerifySafety.ps1`。各项测试默认加载本地编译结果，也可以用 `-Executable` 指定可信副本。测试文件使用独立的临时目录。

## 提交前

让每次修改围绕一个问题，并写明验证步骤。请勿提交个人布局、归档、备份、临时截图或编译产物。涉及文件移动的测试请使用模拟桌面。若改动影响已有配置，请说明兼容性和复原方式。
