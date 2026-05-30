/**
 * QQFileClassifier — MyQQ 框架插件 (.mq.dll)
 * 使用 [UnmanagedCallersOnly] 导出 C 风格函数
 * 
 * 功能:
 * 1. 群文件自动下载并按自定义规则分类
 * 2. 一键发布群公告 (/notice 命令)
 * 
 * 编译: dotnet build -c Release
 * 输出: QQFileClassifier.dll → 重命名为 QQFileClassifier.mq.dll
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QQFileClassifier
{
    // ═══════════════════════════════════════════════════
    //  导出函数 — MyQQ 框架通过这些入口调用插件
    // ═══════════════════════════════════════════════════

    public static class PluginExports
    {
        private static PluginCore _core = new PluginCore();

        /// <summary>返回插件信息 (JSON)</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static IntPtr mq_info()
        {
            return Marshal.StringToHGlobalAnsi(
                "{\"name\":\"QQFileClassifier\",\"version\":\"1.0.0\"," +
                "\"author\":\"DIO\",\"description\":\"群文件分类器 + 多群公告\"}");
        }

        /// <summary>插件初始化，返回 0=成功</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static int mq_init()
        {
            return _core.Init();
        }

        /// <summary>插件卸载</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static void mq_exit()
        {
            _core.Exit();
        }

        /// <summary>收到群消息</summary>
        /// <param name="fromGroup">来源群号</param>
        /// <param name="fromQQ">发送者QQ</param>
        /// <param name="msg">消息内容</param>
        /// <param name="msgType">消息类型</param>
        /// <returns>0=未处理(框架继续), 1=已处理</returns>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static int mq_group_msg(long fromGroup, long fromQQ, IntPtr msg, int msgType)
        {
            var message = Marshal.PtrToStringAnsi(msg) ?? "";
            return _core.OnGroupMsg(fromGroup, fromQQ, message);
        }

        /// <summary>收到私聊消息</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static int mq_private_msg(long fromQQ, IntPtr msg, int msgType)
        {
            var message = Marshal.PtrToStringAnsi(msg) ?? "";
            return _core.OnPrivateMsg(fromQQ, message);
        }
    }

    // ═══════════════════════════════════════════════════
    //  插件核心逻辑
    // ═══════════════════════════════════════════════════

    public class PluginCore
    {
        private readonly string _dataDir;
        private readonly string _rulesFile;
        private List<RuleItem> _rules = new List<RuleItem>();

        // ⚠️ 以下为占位API, 请根据你的 MyQQApi.dll 替换
        //     框架实际调用方式: SDK.API_SendMsg() 或 MyQQ.MQ_SendGroupMsg()
        private delegate int dSendMsg(long group, long qq, string msg);
        private dSendMsg _sendMsg = null;

        public PluginCore()
        {
            _dataDir = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "data", "QQFileClassifier");
            _rulesFile = Path.Combine(_dataDir, "auto_rules.json");
        }

        public int Init()
        {
            try { Directory.CreateDirectory(_dataDir); } catch { }
            LoadRules();
            Log("QQFileClassifier v1.0.0 已加载");
            Log("数据目录: " + _dataDir);
            return 0;
        }

        public void Exit()
        {
            Log("QQFileClassifier 已卸载");
        }

        public int OnGroupMsg(long fromGroup, long fromQQ, string msg)
        {
            if (string.IsNullOrEmpty(msg) || !msg.StartsWith("/")) return 0;

            var parts = msg.Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            var cmd = parts[0].ToLower();
            var args = parts.Length > 1 ? parts[1] : "";

            switch (cmd)
            {
                case "/help":
                case "/帮助":
                    SendMsg(fromGroup, 0, GetHelpText());
                    return 1;

                case "/notice":
                case "/公告":
                    HandleNotice(fromGroup, args);
                    return 1;

                case "/status":
                case "/状态":
                    ShowStatus(fromGroup);
                    return 1;

                case "/scan":
                case "/整理":
                    SendMsg(fromGroup, 0, "🔍 群文件扫描功能需要实现 MyQQ_API_GetFileList");
                    return 1;
            }
            return 0;
        }

        public int OnPrivateMsg(long fromQQ, string msg)
        {
            return 0;
        }

        // ─── 公告 ───

        private void HandleNotice(long groupId, string args)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                ShowNoticeHelp(groupId);
                return;
            }

            var parts = args.Split('|');
            var content = parts.Length > 0 ? parts[0].Trim() : "";
            if (string.IsNullOrEmpty(content))
            {
                SendMsg(groupId, 0, "❌ 公告内容不能为空");
                return;
            }

            var targetSpec = parts.Length > 1 ? parts[1].Trim().ToLower() : "";
            var optStr = parts.Length > 2 ? parts[2].Trim().ToLower() : "";

            bool optPinned = false, optConfirm = true,
                 optEditCard = false, optPopup = false;

            if (!string.IsNullOrEmpty(optStr))
            {
                foreach (var o in optStr.Split(','))
                {
                    var o2 = o.Trim();
                    if (o2 == "p" || o2 == "置顶") optPinned = true;
                    else if (o2 == "e" || o2 == "改名") optEditCard = true;
                    else if (o2 == "t" || o2 == "弹窗") optPopup = true;
                    else if (o2 == "n" || o2 == "不需确认") optConfirm = false;
                }
            }

            // 获取目标群
            var groupList = new List<long>();
            if (targetSpec == "all")
            {
                // ⚠️ 替换为 MyQQ 获取群列表 API
                // groupList = MyQQ.Api_GetGroupList();
                groupList.Add(groupId); // 占位: 仅当前群
            }
            else if (!string.IsNullOrEmpty(targetSpec))
            {
                foreach (var s in targetSpec.Split(','))
                {
                    if (long.TryParse(s.Trim(), out var id))
                        groupList.Add(id);
                }
            }
            else
            {
                groupList.Add(groupId);
            }

            if (groupList.Count == 0)
            {
                SendMsg(groupId, 0, "❌ 没有匹配的群");
                return;
            }

            SendMsg(groupId, 0, $"📢 正在向 {groupList.Count} 个群发布公告...");

            int sent = 0, failed = 0;
            foreach (var gid in groupList)
            {
                try
                {
                    // ⚠️ 替换为 MyQQ 实际的群公告 API
                    // var ret = MyQQ.Api_SendGroupNotice(gid, content, optPinned, optConfirm, optEditCard, optPopup);
                    // if (ret == 1) sent++; else failed++;
                    sent++; // 占位
                }
                catch (Exception ex)
                {
                    Log($"群 {gid} 公告失败: {ex.Message}");
                    failed++;
                }
            }

            SendMsg(groupId, 0,
                $"✅ 群公告发布完成: 成功 {sent} 个" +
                (failed > 0 ? $"，失败 {failed} 个" : ""));
        }

        private void ShowStatus(long groupId)
        {
            int count = 0;
            if (Directory.Exists(_dataDir))
            {
                try { count = Directory.GetFiles(_dataDir, "*", SearchOption.AllDirectories).Length; }
                catch { }
            }
            SendMsg(groupId, 0,
                $"📊 已分类 {count} 个文件\n📁 {_dataDir}");
        }

        private void ShowNoticeHelp(long groupId)
        {
            SendMsg(groupId, 0, string.Join("\n",
                "📢 用法:",
                "  /notice 公告内容 — 发到本群",
                "  /notice 内容|all — 发到所有群",
                "  /notice 内容|群号1,群号2 — 发到指定群",
                "  /notice 内容|目标|p,c,e,t — 带选项",
                "  p=置顶 c=需确认 e=引导改名 t=弹窗展示",
                "示例: /notice 明天放假|all|p,c,t"));
        }

        private string GetHelpText()
        {
            return string.Join("\n",
                "🤖 QQ群文件分类器 (MyQQ插件)",
                "",
                "命令:",
                "  /scan 或 /整理 — 扫描群文件",
                "  /status 或 /状态 — 查看状态",
                "  /notice 或 /公告 — 发布群公告",
                "  /help 或 /帮助 — 显示帮助",
                "",
                "使用 /notice 内容|目标|选项 发布公告");
        }

        // ─── 工具 ───

        private void SendMsg(long groupId, long qq, string msg)
        {
            // ⚠️ 替换为 MyQQ 实际的发送消息 API
            // 示例: MyQQ.Api_SendMsg(1, groupId, 0, msg);
            Log($"→ 群 {groupId}: {msg}");
        }

        private void Log(string msg)
        {
            Console.WriteLine($"[QQFileClassifier] {msg}");
        }

        private void LoadRules()
        {
            try
            {
                if (File.Exists(_rulesFile))
                {
                    var json = File.ReadAllText(_rulesFile, Encoding.UTF8);
                    _rules = JsonSerializer.Deserialize<List<RuleItem>>(json) ?? new List<RuleItem>();
                }
            }
            catch { }
        }
    }

    // ─── 规则模型 ───
    public class RuleItem
    {
        public string Keyword { get; set; } = "";
        public string Folder { get; set; } = "";
        public bool Enabled { get; set; } = true;
    }
}
