/**
 * QQFileClassifier — MyQQ 框架插件 (.mq.dll)
 * 
 * 功能:
 * 1. 群文件自动下载并按规则分类
 * 2. 一键发布群公告 (/notice)
 * 
 * ⚠️ 注意: MyQQ API 具体方法名可能因版本不同而有差异
 *    请根据你的 MyQQApi.dll 实际导出接口微调
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QQFileClassifier
{
    // ─── 插件主类 ───
    // MyQQ 插件常见模式: 继承 MQQPlugin 基类
    // 如果你的版本不同请改为: 实现 IMQQPlugin 接口
    public class PluginMain : MQQPlugin
    {
        private static readonly HttpClient _http = new HttpClient();
        private static readonly string _dataDir = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "data", "QQFileClassifier");

        // ─── 分类规则（自定义规则存入文件，内置为空） ───
        private static readonly string _rulesFile = Path.Combine(_dataDir, "auto_rules.json");
        private List<RuleItem> _rules = new List<RuleItem>();

        // ─── MyQQ 插件入口 ───
        // Init: 插件加载时调用，返回 0=成功
        public override int Init()
        {
            Directory.CreateDirectory(_dataDir);
            LoadRules();
            MQQAPI.WriteLog("QQFileClassifier 已加载，数据目录: " + _dataDir);
            return 0;
        }

        // OnGroupMsg: 收到群消息时触发
        // 参数: fromGroup=群号, fromQQ=发送者QQ, msg=消息内容
        // 如果你的版本签名不同请修改
        public override int OnGroupMsg(long fromGroup, long fromQQ, string msg)
        {
            if (!msg.StartsWith("/")) return 0;

            var parts = msg.Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            var cmd = parts[0].ToLower();
            var args = parts.Length > 1 ? parts[1] : "";

            switch (cmd)
            {
                case "/help":
                case "/帮助":
                    SendGroupMsg(fromGroup, GetHelpText());
                    break;

                case "/scan":
                case "/整理":
                    // 扫描群文件（需要 MyQQ 支持获取群文件列表API）
                    ScanGroupFiles(fromGroup);
                    break;

                case "/notice":
                case "/公告":
                    HandleNotice(fromGroup, args);
                    break;

                case "/status":
                case "/状态":
                    ShowStatus(fromGroup);
                    break;
            }
            return 0;
        }

        // OnFileUpload: 群文件上传事件
        // 如果 MyQQ 支持文件上传事件
        public override int OnFileUpload(long fromGroup, long fromQQ, string fileName, long fileSize)
        {
            MQQAPI.WriteLog($"[文件] 群 {fromGroup}: {fileName} ({fileSize} bytes)");
            ClassifyAndDownload(fromGroup, fileName, fileSize);
            return 0;
        }

        // ─── 核心功能 ───

        private void HandleNotice(long groupId, string args)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                ShowNoticeHelp(groupId);
                return;
            }

            // 格式: 内容 | 目标群 | 选项
            // 选项: p=置顶, c=需确认, e=引导改名, t=弹窗展示
            var parts = args.Split('|');
            var content = parts.Length > 0 ? parts[0].Trim() : "";
            if (string.IsNullOrEmpty(content))
            {
                SendGroupMsg(groupId, "❌ 公告内容不能为空");
                return;
            }

            var targetSpec = parts.Length > 1 ? parts[1].Trim().ToLower() : "";
            var optStr = parts.Length > 2 ? parts[2].Trim().ToLower() : "";

            // 解析选项
            bool optPinned = false, optConfirm = true, optEditCard = false, optPopup = false;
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

            // 获取目标群列表
            var groupList = targetSpec == "all"
                ? GetAllGroups()
                : string.IsNullOrEmpty(targetSpec)
                    ? new List<long> { groupId }
                    : targetSpec.Split(',').Select(s => long.TryParse(s.Trim(), out var id) ? id : 0)
                        .Where(id => id > 0).ToList();

            if (groupList.Count == 0)
            {
                SendGroupMsg(groupId, "❌ 没有匹配的群");
                return;
            }

            SendGroupMsg(groupId, $"📢 正在向 {groupList.Count} 个群发布公告...");

            int sent = 0, failed = 0;
            foreach (var gid in groupList)
            {
                try
                {
                    // ⚠️ 请替换为 MyQQ 实际的群公告API
                    // MyQQ 发送群公告的方法名可能不同
                    // 方法1: 如果你的MyQQ支持 SendGroupNotice
                    // MQQAPI.SendGroupNotice(gid, content, optPinned, optConfirm, optEditCard, optPopup);

                    // 方法2: 使用通用API调用
                    var ret = MQQAPI.ApiCall("SendGroupNotice", new
                    {
                        group_id = gid.ToString(),
                        content = content,
                        pinned = optPinned ? 1 : 0,
                        confirm_required = optConfirm ? 1 : 0,
                        is_show_edit_card = optEditCard ? 1 : 0,
                        tip_window_type = optPopup ? 1 : 0
                    });

                    if (ret == 1) sent++; else failed++;
                }
                catch (Exception ex)
                {
                    MQQAPI.WriteLog($"群 {gid} 公告失败: {ex.Message}");
                    failed++;
                }
            }

            SendGroupMsg(groupId,
                $"✅ 群公告发布完成: 成功 {sent} 个" +
                (failed > 0 ? $"，失败 {failed} 个" : ""));
        }

        private void ScanGroupFiles(long groupId)
        {
            SendGroupMsg(groupId, "🔍 开始扫描群文件...");

            try
            {
                // ⚠️ 请替换为 MyQQ 实际的获取群文件列表 API
                // var files = MQQAPI.GetGroupFileList(groupId);
                // 解析 files 列表并分类...
                MQQAPI.WriteLog($"扫描群 {groupId} 文件完成");
            }
            catch (Exception ex)
            {
                MQQAPI.WriteLog($"扫描失败: {ex.Message}");
                SendGroupMsg(groupId, $"❌ 扫描失败: {ex.Message}");
            }
        }

        private void ClassifyAndDownload(long groupId, string fileName, long fileSize)
        {
            // ⚠️ 请替换为 MyQQ 实际的下载群文件 API
            // MQQAPI.GetGroupFileUrl(groupId, fileName, url => {
            //     DownloadAndClassify(groupId, fileName, url);
            // });
            MQQAPI.WriteLog($"[分类] 群 {groupId}: {fileName}");
        }

        private void ShowStatus(long groupId)
        {
            var count = 0;
            if (Directory.Exists(_dataDir))
                count = Directory.GetFiles(_dataDir, "*", SearchOption.AllDirectories).Length;

            SendGroupMsg(groupId, $"📊 已分类 {count} 个文件\n📁 {_dataDir}");
        }

        private void ShowNoticeHelp(long groupId)
        {
            SendGroupMsg(groupId, string.Join("\n", new[] {
                "📢 用法:",
                "  /notice 公告内容 — 发到本群",
                "  /notice 内容|all — 发到所有群",
                "  /notice 内容|群号1,群号2 — 发到指定群",
                "  /notice 内容|目标|p,c,e,t — 带选项",
                "  p=置顶 c=需确认 e=引导改名 t=弹窗展示",
                "示例: /notice 明天放假|all|p,c,t",
            }));
        }

        private string GetHelpText()
        {
            return string.Join("\n", new[] {
                "🤖 QQ群文件分类器 (MyQQ插件)",
                "",
                "命令:",
                "  /scan 或 /整理 — 扫描群文件",
                "  /status 或 /状态 — 查看状态",
                "  /notice 或 /公告 — 发布群公告",
                "  /help 或 /帮助 — 显示帮助",
                "",
                "使用 /notice 内容|目标|选项 发布公告",
            });
        }

        // ─── 工具方法 ───

        private void SendGroupMsg(long groupId, string msg)
        {
            // ⚠️ 请替换为 MyQQ 实际的发送消息方法
            // MQQAPI.Api_SendMsg(1, groupId, 0, msg);
        }

        private List<long> GetAllGroups()
        {
            // ⚠️ 请替换为 MyQQ 实际的获取群列表方法
            // return MQQAPI.Api_GetGroupList();
            return new List<long>();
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

        private void SaveRules()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_rulesFile));
                var json = JsonSerializer.Serialize(_rules, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_rulesFile, json, Encoding.UTF8);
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

    // ─── MyQQ API 占位（用于编译参考） ───
    // ⚠️ 实际使用时应引用 MyQQApi.dll，删除此占位
    public abstract class MQQPlugin
    {
        public abstract int Init();
        public virtual int OnGroupMsg(long fromGroup, long fromQQ, string msg) => 0;
        public virtual int OnFileUpload(long fromGroup, long fromQQ, string fileName, long fileSize) => 0;
    }

    public static class MQQAPI
    {
        public static void WriteLog(string msg) => Console.WriteLine($"[QQFileClassifier] {msg}");
        public static int ApiCall(string method, object param) => 0;
    }
}
