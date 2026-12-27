# SGLogic

经典脚本 `web/logic.js`。Date 或毫秒数参数 `now` 均可省略，默认当前时间。日期字符串 `day` 等为本地 YYYY-MM-DD，`today` 参数默认今天。输入模型沿用 C# PascalCase，Running、LastReminderUtc、SnoozeUtc 是十进制字符串（未启用为 `"0"`，判断请用 `L.running(e)`），其他数值是 number。无存储和界面副作用。

除特别标注外，修改方法直接修改所传对象，成功返回 true，拒绝时抛出 Error（message 为可展示的中文）。修改对象请使用当前 book 内的条目，不传副本。

- `id()` 32 位随机十六进制字符串，`newBook()` 带三种默认分类，`entry(book,patch={})` 返回完整新条目，默认首个分类，今天，预计 30 分钟。不会自动加入 Items，调用者自己 push。`record(e,message,now)` 追加历史。
- `day(now)`、`add(day,n)`、`monday(day)`、`addMonths(day,n)` 返回日期字符串，`validDay(day)` 校验 1902–2099。`parse(text,selectedDay,today)` 返回 {Title,Day,Original,Start,Estimate} 或 null（应保留原文）。`tags(text)` 拆分为去重的字符串数组，不合法抛错。
- `active(book)` 返回进行中任务或 null，`running(e)` 布尔值，`logged(e)` 已结算秒数，`snapshot(e,now)` 返回含运行秒数的 Entry，未运行原样返回。`timer(e,now)` 返回 {wall,elapsed,logged,total,left,overtime,deadline,phase}。前五个值以秒为单位，elapsed 为本次专注秒数，total 包含已结算，left 超时为负、无时限为 null，overtime 为布尔，deadline 为毫秒时间戳或 null，phase 为 null 或 {rest,label,round,duration,remaining,worked}。
- `start(book,e,pomodoro=book.UsePomodoro,now)`，`status(book,e,state,now)`，`completeDue(book,now)` 自动完成，返回有无修改，`skip(e,now)` 跳过休息，`overtime(e,choice,now)` 选择 'extend' 续 15 分钟或 'continue'，完成请调用 status。`needsSettlement(e,minutes,now)` 提前询问用，`setEstimate(e,minutes,now)` 按原时刻结算并调整时长。
- `planFor(e,day)` 返回独立新条目，`repeat(book,e,rule,until)` 将后续条目加入 Items，rule 数字 1 每天 2 工作日 3 每周 4 每月，until 截止日含当天，返回新增条目数组。`focus(book,e,today)` 切换当日重点。`move(e,day,start=e.Start)` 修改计划日期，-1 全天，day 为 null 则收件箱。`link(book,child,parent)` 关联子任务，parent 为 null 解绑。`trash(book,e,now,groupId)`、`restore(book,e,now)`、`purge(book,e,now)` 永久删除回收站一项。
- `resetReminder(e)` 清空提醒，`dueReminders(book,now)` 只读返回应提醒的任务数组，发送成功调用 `notified(e,now)`，`snooze(e,minutes,now)` 5、15 或 0 取消。
- `habitPlanned(h,day)` 判断当天是否计划打卡，`habitToggle(h,day,today)` 切换当天打卡。`habitProgress(h,today)` 返回 {met,periods,streak,best,count,goal}，count 和 goal 为当周数据，`habitWeek(h,day,today)` 返回指定周 {count,goal}。
- `match(e,smartList,today)` 包含分类的匹配布尔值，`estimate(book,cat,title,excludeId)` cat 传分类 ID，返回 null 或 {count,average,minutes,exact}，average 为平均分钟数，minutes 为建议整数分钟，exact 为是否同名。
