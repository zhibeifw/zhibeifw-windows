# 智悲佛网 Windows 桌面版

支持 Windows 11 22H2（内部版本 22621）及以上的 x64 和 ARM64 电脑。2026.12.12 的下载版和商店版均使用 WinUI 3 浅色界面，音频由 Windows MediaPlayer 播放。课程目录、收藏和收听进度保存在本机用户的 %LOCALAPPDATA%\ZhibeiFW。封面可在「关于」中清除。

在主页或分类选择课程，点击单集开始收听。底部播放栏支持拖动进度、后退 15 秒、前进 30 秒、倍速和睡眠定时。课程内按目录顺序连播，从最近播放选择时只播放一集。Alt+左箭头返回，Ctrl+F 搜索课程名、拼音全拼或首字母。桌面版沿用 Mac 的在线收听范围。

## 构建 12.12

在 Windows 11 上安装 .NET 10 SDK，从仓库根目录运行。桌面应用入口为 `windows/WinUI/ZhibeiFW.WinUI.csproj`。项目依赖提供 Windows App SDK 和 XAML 编译工具，版本号与构建号从 `Version.xcconfig` 读取。核心测试使用 `dotnet run --project windows/Tests`。

### 下载版

```powershell
dotnet build windows/WinUI/ZhibeiFW.WinUI.csproj -c Release -r win-arm64 --self-contained true -p:ZhibeiStoreBuild=false
dotnet build windows/WinUI/ZhibeiFW.WinUI.csproj -c Release -r win-x64 --self-contained true -p:ZhibeiStoreBuild=false
```

### 商店版

```powershell
dotnet build windows/WinUI/ZhibeiFW.WinUI.csproj -c Release -r win-arm64 --self-contained true -p:ZhibeiStoreBuild=true
dotnet build windows/WinUI/ZhibeiFW.WinUI.csproj -c Release -r win-x64 --self-contained true -p:ZhibeiStoreBuild=true
```

两个渠道分别使用同一提交的干净工作目录，避免后一次构建覆盖前一次的输出。保留默认输出目录 `windows/WinUI/bin/Release/net10.0-windows10.0.22621.0/<运行时标识>/`。在打包前用 Windows SDK 的 MakePri 检查每个目录的 `智悲佛网.pri` 包含 `/Files/App.xbf`，然后将完整目录按 `win-arm64` 和 `win-x64` 暂存到对应渠道。直接用 `-o` 改写构建输出路径可能导致 XAML 资源错名，进入课程页时闪退。

下载版由应用检查更新，商店版由 Microsoft Store 更新。Debug 构建及使用 `-p:ZhibeiTestBuild=true` 的本地 Release 构建在「关于」显示「测试版」。`windows/App/ZhibeiFW.csproj` 是旧 WPF 应用入口，可用于旧版对照。

用下载版的两份输出生成下述安装器；用商店版的两份输出及许可声明运行 `windows/store/Package.ps1` 生成 MSIXBundle。下载版通过安装器注册 `zhibeifw` 协议，商店版通过 `windows/store/AppxManifest.xml` 声明同一协议。覆盖旧版时核对收藏、收听进度和课程链接。

## 双架构安装器

在 Windows 上使用带简体中文语言文件的 Inno Setup 6.7.4。使用仓库中的 `windows/installer/Setup.iss` 和 `windows/App/App.ico`，将应用、.NET 和 Windows App SDK 的许可与声明文本放在 `windows/Notices/*.txt`。将下载版的两个自包含 Release 输出分别放在 `Payload/win-arm64` 和 `Payload/win-x64`。

向 `ISCC.exe` 传入 `/DAppVersion`（发行版本号）、`/DFileVersion`（发行版本号与末两位构建号组成的四段文件版本）、`/DPayloadRoot`（`Payload` 绝对路径）和 `/DPayloadSize`（两套中较大的单架构输出字节数，排除 PDB）。安装器在运行时选择对应架构，为当前用户安装。对外签名应在打包流程中配置 Authenticode。
