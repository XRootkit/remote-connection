# 远程连接

远程连接是一款 Windows 远程桌面连接管理器。它用一张服务器列表整理常用连接，实际远程会话由 Windows 自带的远程桌面客户端（MSTSC）打开。

## 实机界面

截图来自发布版 v1.0.10 的 WinForms 窗口，使用虚构服务器数据。

**深色主题**

![深色主题](https://github.com/XRootkit/remote-connection/releases/download/v1.0.10/remote-connection-v1.0.10-dark.png)

**浅色主题**

![浅色主题](https://github.com/XRootkit/remote-connection/releases/download/v1.0.10/remote-connection-v1.0.10-light.png)


## 下载与使用

1. 在本仓库的 **Releases** 下载对应版本的 `远程连接-vX.Y.Z.exe`，可用同页的 `SHA256SUMS.txt` 校验。
2. 已有旧版列表时，可将 EXE 放到自己的 `dhacker.ini` 所在目录。请先自行备份配置；不要上传该文件或其中的账号、密码与服务器资料。
3. 从表格选择服务器后点击「连接」。可选择全屏或小屏模式；只对信任的远程计算机共享本地磁盘。

## 功能

- 搜索、编辑和整理服务器；支持行内更改备注、拖动排序、移动到顶部或底部。
- 序号标签可自选颜色；支持深色、浅色主题。
- 直接读取兼容的旧配置，可将本地修改写回同一格式。
- 通过原生远程桌面连接，支持分辨率选项、管理员会话及剪贴板与磁盘重定向。

## 构建与发布

在 Windows PowerShell 里运行 `.\新版源码\Build.ps1 -Test`。测试只使用临时生成的虚构数据；没有个人配置或旧版二进制依赖。提交到 `main` 或发起 Pull Request 会构建和测试，不自动发布。需要发布时，在 Actions 中手动运行 **Windows build and release**，选择 `main` 并填写 `Version.cs` 中的版本。只有构建和测试通过才会生成 Release。

更多操作说明见 [使用说明](新版源码/使用说明.md)。
