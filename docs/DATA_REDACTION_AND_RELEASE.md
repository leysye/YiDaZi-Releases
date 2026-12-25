# 数据脱敏与公开发布说明

## 发布范围

本项目的 GitHub 发布只上传脱敏后的 Windows x64 安装 ZIP 和校验信息，不上传源码、测试、脚本、本机配置或用户数据。

发布资产：

```text
YiDaZi-win-x64-v0.13.2.zip
YiDaZi-win-x64-v0.13.2.zip.sha256
```

GitHub 仓库可以是只有一个空提交的发布仓库，不需要包含源码目录。发布说明可以写在 GitHub Release 页面，不需要创建源码分支或公开代码。

## ZIP 允许包含

- `YiDaZi.exe`：自包含 Windows x64 程序。
- `README.md`：用户使用说明。
- `CHANGELOG.md`：版本变化。
- `ECDICT-LICENSE.txt`：离线词典包的许可证说明。
- `Install.cmd`、`Install.ps1`、`install-hy-mt2.ps1`：安装和模型导入脚本。

## ZIP 禁止包含

- 任何源代码、测试、构建日志、PDB 或开发工具缓存。
- `settings.json`、历史、聊天记录、翻译缓存、Token 用量和每日用量文件。
- API Key、SecretId、SecretKey、GitHub Token、Cookie、私钥或证书。
- 本机用户名路径、个人工作目录、个人模型名称或私有服务地址。
- 用户截图、剪贴板内容、音频、日志和任何实际翻译文本。
- 模型权重、离线词典数据库和模型下载缓存。

## 脱敏规则

| 原始类别 | 公开替换 |
|---|---|
| 本机用户目录 | `<user-profile>` |
| 项目工作目录 | `<repository-root>` |
| 个人数据目录 | `D:\YiDaZiData` 或 `<data-root>` |
| 个人模型目录 | `D:\Models\HyMT2` 或 `<model-dir>` |
| 个人云端模型名 | `example-chat-model` |
| 原型中的假密钥 | 空输入框或 `<redacted>` |
| 真实凭据 | 完全删除，不写入文档、不放入 ZIP |

## 发布前扫描

对非二进制文本文件至少检查：

- 本机用户目录、用户名和项目绝对路径。
- 真实模型名、私有 API 地址和本机数据目录。
- API Key、SecretId、SecretKey、GitHub Token、私钥和证书。
- 邮箱、手机号、聊天记录、翻译原文和用户截图。

对 `YiDaZi.exe` 进行 UTF-8 和 UTF-16 精确字符串扫描，确认没有本机路径、个人模型名或凭据前缀。二进制随机字节不作为命中，扫描结果是精确标记为零才允许发布。

## 发布前检查清单

- [ ] `artifacts/`、`.build/`、`.dotnet/`、`.nuget-*` 和 `.cache/` 不进入上传内容。
- [ ] ZIP 内文件数量、文件清单和大小符合预期。
- [ ] ZIP 内文本文件敏感命中为 0。
- [ ] EXE 精确敏感标记命中为 0。
- [ ] ZIP SHA256 已记录并与 `.sha256` 文件一致。
- [ ] 仓库没有源码目录或源码提交。
- [ ] GitHub Release 只附加 ZIP 和 SHA256 校验文件。

## 当前验证

最终校验结果在 `artifacts/redaction-audit.json` 中记录。该文件只保存扫描结果和哈希，不包含被扫描的敏感内容。

发布包校验：

```text
文件：artifacts\YiDaZi-win-x64-v0.13.2.zip
版本：0.13.2
SHA256：d4d7fa040ca65068203fd67e25cf6a00ee0cd36910a5524aa850fde9bee68f97
```

已发布：

```text
仓库：https://github.com/leysye/YiDaZi-Releases
Release：https://github.com/leysye/YiDaZi-Releases/releases/tag/v0.13.2
仓库文件数：0
Release 资产数：1
资产：YiDaZi-win-x64-v0.13.2.zip
远程下载 SHA256：d4d7fa040ca65068203fd67e25cf6a00ee0cd36910a5524aa850fde9bee68f97
```

发布仓库是空提交默认分支，没有任何源码文件。Release 只附加脱敏 ZIP，哈希已通过重新下载验证。

## GitHub 发布方式

1. 在 Brave 中确认已登录 GitHub。
2. 创建发布仓库或选择已有发布仓库，不初始化源码。
3. 创建 `v0.13.2` Release。
4. 只上传 ZIP 和 SHA256 文件。
5. 记录最终 Release 链接和资产的 SHA256。

如果使用空提交创建默认分支，仓库树可以保持为空，Release 附件仍然可以正常下载。
