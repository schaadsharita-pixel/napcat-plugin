# QQFileClassifier — MyQQ 插件 (.mq.dll)

## 功能
- **群文件分类**: 自动下载群文件并按自定义规则归档
- **群公告发布**: 一键发布公告到多个群（支持置顶/确认/弹窗/引导改名）

## 安装

1. 编译生成 `QQFileClassifier.mq.dll`
2. 放入 MyQQ 的 `Plugins/` 目录
3. 重启 MyQQ 框架

## 群命令

```
/scan 或 /整理     — 扫描群文件
/status 或 /状态    — 查看状态
/notice 或 /公告    — 发布群公告
/help 或 /帮助     — 显示帮助
```

### /notice 用法

```
/notice 公告内容                     → 发到当前群
/notice 内容|all                     → 发到所有群
/notice 内容|群号1,群号2              → 发到指定群
/notice 内容|目标|p,c,e,t             → 带选项

选项:
  p = 置顶    c = 需确认
  e = 引导改名  t = 弹窗展示
  n = 不需确认

示例:
  /notice 明天放假|all|p,c,t
  /notice 放假通知|123456|p,e
```

## 自定义规则

规则文件存放位置：`data/QQFileClassifier/auto_rules.json`

格式：
```json
[
  { "keyword": "作业", "folder": "📄 文档-作业报告", "enabled": true },
  { "keyword": "截图", "folder": "🖼️ 图片-截图", "enabled": true }
]
```

## 编译

```bash
# 需要 .NET 6 SDK
cd MyQQPlugin/QQFileClassifier
dotnet build -c Release
# 输出: bin/Release/net6.0/QQFileClassifier.dll
# 重命名为 QQFileClassifier.mq.dll 放入 Plugins/
```

⚠️ 注意: 根据你的 MyQQ 版本调整 `PluginMain.cs` 中的 API 调用。
关键的待替换标记:
- `MQQAPI.ApiCall(...)` → MyQQ 实际 API
- `MQQAPI.SendGroupNotice(...)` → 群公告 API
- `MQQAPI.GetGroupFileList(...)` → 获取群文件列表
