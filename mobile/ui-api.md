# 安卓界面开发

[入口页面](web/index.html)使用普通脚本和本地样式。`logic.js` 提供[日程与计时逻辑](logic-api.md)，`merge.js` 负责校验与合并，`app.js` 通过 `window.SGUI` 提供页面、存储和事件接口。新增脚本时请检查页面中的加载顺序，并运行[安卓构建](android/README.md)确认资源齐全。

## 页面与事件

| 模块 | 用途 |
| --- | --- |
| `SGPlanner`、`SGWeek` | 日程和周视图。`SGUI.go('plan', day)` 跳到指定日期。 |
| `SGTasks` | `edit`、`detail`、`start` 负责编辑、详情和计时。`list()` 渲染清单，`selectList(name)` 可选择收件箱、全部任务、回收站或模板。 |
| `SGReports` | `habits()` 和 `stats()` 分别返回习惯与统计页面的 HTML。 |
| `SGSettings`、`SGSync` | 分类、外观、提醒、备份和[局域网同步](protocol.md)。 |

`SGUI.go(page, day)` 支持 `plan`、`list`、`habits`、`stats` 和 `settings`，第二个参数可省略。`SGUI.selected()` 返回本地日期字符串。`render()` 刷新主页面，`sheet(title, html)` 打开底部面板，`close()` 关闭面板。`card(entry)` 生成标准任务卡片。

点击操作统一使用 `data-act` 和 `SGUI.on`。处理函数接收元素的 `dataset` 和元素本身，抛出的错误由页面统一提示。为模块使用独立的动作前缀，动态插入 HTML 的文字和属性值都要转义。不要写行内事件脚本。

```js
const U = window.SGUI;
U.on('example-detail', ({id}) => SGTasks.detail(id));
function detailButton(entry) {
  return `<button data-act="example-detail" data-id="${U.esc(entry.Id)}">${U.esc(entry.Title)}</button>`;
}
```

## 保存与撤销

通过 `SGUI.book()` 和 `SGUI.find(id)` 读取当前数据。同步、撤销、恢复及失败回滚都可能替换整个对象，跨异步操作时请重新读取。

- 常规编辑调用 `SGUI.change(fn, message, history)`。`fn(book)` 同步修改数据，校验并保存成功后再刷新界面、安排提醒和通知同步模块。校验或保存失败时回滚。
- `message` 默认为空。`history` 默认为 `true`，保存变更时记录撤销快照。传入 `false` 的变更会清空撤销记录。
- `SGUI.generation()` 用于检测异步请求期间的本地变更。`SGUI.accept(next, extra)` 用于接收经过校验的完整副本。替换前的内容会保留为恢复副本。

安卓应用通过原生接口读写应用私有数据和导出文件。普通浏览器预览使用 `localStorage`，不能替代安卓端的 HTTPS、文件权限与通知测试。
