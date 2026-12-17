<div align="center">
  <h1>Foldspace · 折叠空间</h1>
  <p>把常用应用留在手边，把桌面还给壁纸。</p>
  <p><a href="https://github.com/rinkyuumei-arch/Foldspace/releases/tag/v0.14.0-beta.1">下载 Windows 体验版</a>　·　<a href="https://github.com/rinkyuumei-arch/Foldspace/issues">反馈问题</a>　·　<a href="LICENSE">MIT 许可</a></p>
</div>

![星轨布局的黑曜、象牙、雾和幻影主题，使用演示分组渲染](assets/orbit.png)

Foldspace 是一款本地运行的 Windows 桌面侧栏。把常用应用直接放在手边，其他入口按用途分组。鼠标移到分组上就能展开，拖着快捷方式悬停也能打开目标分组。

## 第一次使用

1. 在上方下载页的 **Assets** 中选择 `Foldspace-0.14.0-beta.1-windows.zip`，解压后运行 `Foldspace.exe`。无需安装、登录或运行脚本。
2. 靠近主屏右侧的金色把手。初始布局为经典竖式。程序会读取本机应用列表，只加入能明确匹配的入口。也可以手动拖入可信的快捷方式、文件或文件夹。
3. 右键把手打开 **设置中心 → 外观与布局**。选择「星轨」后，内圈放常用入口和分组，外圈显示分组内容。将鼠标放到任一圆弧上滚动，两圈互不影响。
4. 拖动把手调整位置，点击立方体固定。全屏隐藏、虚拟桌面跟随和触发延迟可在「常规与行为」中调整。

![设置中心的星轨与琉璃预览，使用示例入口](assets/settings.png)

## 使用文件整理前

**拖入侧栏只添加入口。确认桌面整理或开启自动模式会移动真实文件。** 默认手动，建议先用无关紧要的文件试用。自动模式限个人桌面上新出现且符合规则的文档和媒体。未知项目留在原地。识别与监测在本机完成，无需 AI 服务。

- 右键 → 桌面整理与复原。整理前记录路径和校验值，可逐批撤销。重名、文件缺失或内容变化会阻止复原，移动也可能让其他程序里的旧路径失效。
- 布局丢失或损坏时，如果 .bak 通过结构校验，程序会从备份恢复并保留损坏原件。中断的整理或复原优先处理，请先选择「复原上次整理」。遇到冲突请保留两处文件，核对后再试。
- 新用户配置在 `%LOCALAPPDATA%\Foldspace`。布局为 `layout.xml`，规则为 `rules.xml`。升级旧版时保留程序旁的布局文件，程序优先读取它。
- **Snapshots 文件夹存放归档原件，不能当缓存清理。** 卸载前先复原或取回文件，再关闭开机启动。快照不能代替独立备份。
- 请勿在公开反馈中附带原始配置、归档或未经遮挡的个人路径。

## 体验版范围

面向 Windows 10 / 11，建议 64 位系统和 .NET Framework 4.8。当前程序未签名，尚未在多台实体设备上验证。侧栏定位在主屏。文件整理要求桌面与归档同盘，暂不支持自动排列或包含重解析点的桌面目录。图标位置恢复受显示环境影响。

## 从源码构建

在 Windows PowerShell 中进入仓库目录，运行以下命令。建议在独立开发目录运行自测。

```powershell
.\build.ps1
.\Foldspace.exe --test
```

界面自测会生成本地截图和日志。单项测试见 `VerifyFirstRun.ps1`、`Verify.ps1`、`VerifyAuto.ps1` 和 `VerifyEvents.ps1`。文件测试会创建独立的模拟目录。安全回归测试见 `VerifySafety.ps1`。运行 `package.ps1` 可构建压缩包，输出到 `dist`。

欢迎在 [Issues](https://github.com/rinkyuumei-arch/Foldspace/issues) 留下 Windows 版本、屏幕缩放比例、操作步骤与预期结果。
