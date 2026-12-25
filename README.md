# NC2P3 · NCM 转 MP3 工具

批量把 .ncm 加密文件还原成普通 MP3 的 Windows 桌面小工具。纯本地处理，不联网、不上传任何文件。

- **软件名称**：NC2P3
- **作者**：卡特大叔
- **网站**：<https://zangbai.com>
- **许可**：MIT License

## 功能

- 批量解密 .ncm 文件，MP3 音源原样无损导出（不重新编码）
- FLAC 音源自动调用 ffmpeg 转为 320 kbps MP3，或保留原始格式
- 支持添加文件夹（含子目录）、多选文件、直接拖拽入窗口
- 导出到源文件夹或指定文件夹，可保持子文件夹结构
- 按「歌手 - 歌名」自动命名，补全 ID3 标签与封面
- 同名文件自动重命名 / 覆盖 / 跳过，可选转换后删除源文件

## 运行

直接双击 `NCM转MP3.exe`，无需安装。Windows 7 SP1 及以上，系统自带 .NET Framework 4.5+ 即可。

> **关于 ffmpeg**：仓库不包含 `bin\ffmpeg.exe`（约 105 MB，超出 GitHub 单文件限制）。
> 只有遇到 FLAC 音源时才需要它：从 [ffmpeg.org](https://ffmpeg.org/download.html) 或 [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) 下载 Windows 版，
> 把 `ffmpeg.exe` 放到程序目录的 `bin\` 文件夹下即可。纯 MP3 音源不需要 ffmpeg。

## 自行编译

无需 Visual Studio，用系统自带的 .NET Framework C# 编译器即可（PowerShell）：

```powershell
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /win32icon:app.ico /out:NCM转MP3.exe (Get-ChildItem cs\*.cs).FullName
```

## 目录说明

```
NCM转MP3.exe     主程序，双击运行
app.ico          程序图标
使用说明.txt     详细使用说明
cs\              C# 源代码
bin\ffmpeg.exe   FLAC 转 MP3 用（需自行下载，可选）
```

## 免责声明

- 本工具为 MIT License 免费开源软件，仅供个人学习与合法用途。
- 仅用于转换您本人合法获取的文件，请勿传播未经授权的版权内容。
- 软件按「现状」提供，作者不对使用或无法使用本软件造成的损失承担责任。
- 完全本地运行，不联网，不收集、不上传任何文件或使用信息。
- 本工具与任何音乐平台、软件厂商均无关联。第三方组件：FFmpeg（LGPL/GPL）、.NET Framework（Microsoft）。