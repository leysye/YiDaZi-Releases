# 数据脱敏与公开发布说明

## 发布范围

本项目在同一个 GitHub 仓库公开脱敏后的工具介绍、源码、测试、脚本和文档；GitHub Release 手动附件只上传脱敏后的 Windows x64 安装 ZIP。本机配置、用户数据、模型、离线词典数据库和构建产物不上传。

发布资产：

```text
YiDaZi-win-x64-v0.13.2.zip
```

仓库默认分支为 `main`。`v0.13.2` 标签与 `main` 指向同一份脱敏源码，因此 GitHub Release 页自动生成的 `Source code (zip)` 和 `Source code (tar.gz)` 是完整、非空的源码包。Release 手动附件的 SHA256 同时写在 Release 说明和本文件中。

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
- [ ] 脱敏后的源码、测试、脚本和文档已提交到默认分支。
- [ ] 版本标签指向源码提交，Release 自动生成的源码包非空。
- [ ] GitHub Release 手动附件只保留安装 ZIP，SHA256 写在 Release 说明中。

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
源码位置：默认分支 main，与 v0.13.2 标签一致
Release 资产数：1
资产：YiDaZi-win-x64-v0.13.2.zip
远程下载 SHA256：d4d7fa040ca65068203fd67e25cf6a00ee0cd36910a5524aa850fde9bee68f97
```

`main` 分支包含脱敏后的 README、源代码、测试、脚本和文档；`v0.13.2` 标签与源码提交对齐，Release 页的自动源码包可直接获取。Release 手动附件只保留脱敏 ZIP，哈希已通过重新下载验证。

## GitHub 发布方式

1. 在 Brave 中确认已登录 GitHub。
2. 将脱敏后的工具介绍、源码、测试、脚本和文档提交到默认分支。
3. 在同一个仓库创建 `v0.13.2` Release，标签必须指向该源码提交。
4. Release 手动附件只上传脱敏 ZIP，并在说明中写入 SHA256。
5. 验证 Release 自动生成的源码包非空，记录最终 Release 链接和资产 SHA256。
