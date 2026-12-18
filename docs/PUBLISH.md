# Windows 发布清单

1. 核对 `Version.cs`、`App.manifest`、`Main.xaml`、`Desktop.cs` 与版本文档一致。确认工作区不含真实群资料、日志、凭据、个人截图或额外二进制文件。
2. 在干净的 Windows x64 环境运行 `.\tools\package.ps1`。若使用 GitHub Actions，选择对应提交的 **Windows build**。它使用 [checkout](https://github.com/actions/checkout) 和 [upload-artifact](https://github.com/actions/upload-artifact)，权限仅为读取仓库。工作流不会创建 Release。
3. 查看测试结果。解开工作流下载的外层产物，保留内层 `QingJian-v2.0.3-win-x64.zip` 和同次生成的 `SHA256SUMS.txt`。不要把整个工作流产物当便携包发布。
4. 用 `Get-FileHash -Algorithm SHA256` 校验 ZIP。解压后确认只有 `QingJian.exe`、`GUIDE.txt`、`CHANGELOG.md`，检查程序版本、图标与启动。不要连接实际账号或发送消息。
5. 确定 PR 已合并或目标分支已通过检查，在对应提交上创建标签。若标签已存在，核对它指向的提交，禁止覆盖或移动。
6. 将 [本版发布说明](release-v2.0.3.md) 用作发布正文。可通过 GitHub 网页或 [gh release create](https://cli.github.com/manual/gh_release_create) 创建草稿，核对标签及附件后再发布。
7. 下载公开附件再次校验，记录页面链接、提交 SHA、标签和 ZIP 的 SHA-256。源码通过标签对应的仓库文件提供。

如果命令行使用的编译器生成不同的时间戳，独立构建的 ZIP 摘要可能不同。始终使用同一轮产出的校验文件。
