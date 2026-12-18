<div align="center">
  <h1>Foldspace · 折叠空间</h1>
  <p>把常用应用留在手边，把桌面还给壁纸。</p>
  <p><strong><a href="https://github.com/rinkyuumei-arch/Foldspace/releases/tag/v0.15.3-beta.2">下载 Windows 体验版 · Beta 2</a></strong>　·　<a href="docs/guide.md">使用指南</a>　·　<a href="CHANGELOG.md">更新记录</a>　·　<a href="https://github.com/rinkyuumei-arch/Foldspace/issues">反馈问题</a></p>
</div>

![星轨布局的黑曜、象牙、雾和幻影主题，使用演示分组渲染](assets/orbit.png)

Foldspace 是一款在本机运行的 Windows 桌面侧栏。把常用应用放在手边，游戏、学习工具和文件夹按组收起。鼠标停在分组上即可展开，拖着快捷方式悬停也能放进去。

## 第一次使用

1. 在下载页的 **Assets** 中选择 `Foldspace-0.15.3-beta.2-windows.zip`，解压后双击 `Foldspace.exe`。无需安装或登录。
2. 将鼠标移到主屏右侧的金色把手，拖入常用入口。右键打开设置中心，选择经典竖式或双层星轨。
3. 通过「入口管理」编辑分组、替换图标或检查失效入口。

面向 Windows 10 / 11，建议使用 64 位系统和 .NET Framework 4.8。体验版尚未签名。**拖入侧栏只添加入口，确认桌面整理或开启自动模式会移动原文件。** 请先阅读[整理与复原说明](docs/guide.md#使用文件整理前)，妥善保留存放原件的 `Snapshots` 目录。

![设置中心的星轨与琉璃预览，使用示例入口](assets/settings.png)

## 正在开发

公开下载仍为 **v0.15.3-beta.2**。开发版还包含「寻星」搜索、配置备份与迁移、首次启动动画、文件整理保护改进和[运行状态面板](docs/guide.md#守望--运行状态开发版)。各版本差异见[更新记录](CHANGELOG.md)。

## 参与开发

在仓库根目录打开 PowerShell，运行 `.\scripts\build.ps1` 生成 `dist\app\Foldspace.exe`。

[源码](src/) · [构建与测试](docs/CONTRIBUTING.md) · [星鉴审查报告](docs/v0.19-review.md) · [MIT 许可](LICENSE)
