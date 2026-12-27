# 拾光 Todo 局域网同步协议 v1

[用户配对步骤](手机使用说明.md) · [服务配置与备份](../sync-server/README.md) · [服务端实现](../sync-server/server.js) · [数据校验与合并](web/merge.js)

## 连接与身份

Windows 客户端默认在本机启动同步服务，监听 `0.0.0.0:43861`。电脑通过 `127.0.0.1` 连接，手机使用电脑的局域网 IPv4 地址。服务接受回环和私有地址的连接，不应映射到公网。

手机连接串格式为 `https://<局域网地址>:43861#<证书指纹>`。指纹取证书 DER 编码的 SHA-256 摘要前 16 字节，写成 32 位小写十六进制字符串。客户端读取片段后对 HTTPS 服务进行证书校验，不跟随重定向。地址变化时可以沿用原指纹，证书变化时需要用户重新核实。

所有接口使用 `POST`，请求体和响应体为 UTF-8 编码的 JSON 对象。注册和登录请求上限为 8 KiB。账号限 3 至 32 位英文字母、数字、下划线和短横线，密码长度为 8 至 128 个字符。

| 路径 | 请求体 | 成功响应 |
| --- | --- | --- |
| `/v1/register` | `{username, password, invite}` | `{userId, username, token}` |
| `/v1/login` | `{username, password}` | `{userId, username, token}` |
| `/v1/logout` | `{}` | `{}` |
| `/v1/sync` | `{base, local, choices?, revision?}` | `{revision, book}` |
| `/v1/sync` | `{probe}` | `{revision, unchanged: true}` 或 `{revision, book}` |

表中列出字段名，带问号的字段可省略。每个服务目录只支持一个账号，首次注册成功后邀请码失效。同步与退出使用 `Authorization: Bearer <token>`。每次登录返回独立的令牌，有效期 90 天。不要把令牌、密码和邀请码写入日志或导出文件。

## 数据与版本

`book` 是完整的日程对象。必填集合包括 `Items`、`Trash`、`Templates`、`Categories`、`SmartLists`、`Habits`，另含 `TimerMode`、`UsePomodoro` 和 `Rhythm`。单份日程序列化后最大 8 MiB，同步请求和响应各不超过 24 MiB。`revision` 是服务端分配的版本号，按十进制字符串传输。

1. **首次合并**　`base` 设为 `null`，`local` 提交本机完整数据。若服务端还没有共享副本，用本机数据初始化。已有副本时合并两边的记录。
2. **后续修改**　以最后成功接收并保存的共享副本为 `base`，以本机当前副本为 `local`。服务端与当前共享数据做三方合并，保存前保留最近 10 个变更版本。读取、合并、保存快照和写入在同一个事务内完成。
3. **只读检查**　本机无待上传修改且已知上次版本时，仅提交 `{probe: revision}`。版本相同则返回 `unchanged: true`，否则返回最新副本。该请求不会初始化或覆盖共享数据。

## 冲突与重试

无法自动合并时，服务返回 HTTP 409 和 `{revision, conflicts}`。客户端应逐项展示差异，用户选定后带原版本和 `choices` 重新提交。`choices` 可以是按冲突键映射到 `local` 或 `remote` 的对象，也可以用单一值统一指定。若服务端版本已变，旧选择失效，服务会重新计算冲突。

其他错误返回 `{error}`。同步收到 HTTP 401 时需重新登录。同一服务与账号重新登录时保留合并基准，切换账号前先提示用户确认。请求期间若本机又有修改，保留新修改并安排重试，避免旧响应覆盖新数据。
