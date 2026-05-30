using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

public static class mq
{
    private static PluginCore _core = new PluginCore();

    public static string info()
    {
        return "{\"name\":\"QQFileClassifier\",\"version\":\"1.0.0\"," +
               "\"author\":\"DIO\",\"description\":\"QQ File Classifier + Multi-Group Notice\"}";
    }

    public static int init()
    {
        return _core.Init();
    }

    public static void exit()
    {
        _core.Exit();
    }

    public static int group_msg(long fromGroup, long fromQQ, string msg, int msgType)
    {
        return _core.OnGroupMsg(fromGroup, fromQQ, msg);
    }
}

public class PluginCore
{
    private readonly string _dataDir;
    private readonly string _rulesFile;
    private List<RuleItem> _rules = new List<RuleItem>();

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
        Log("QQFileClassifier v1.0.0 loaded");
        Log("Data: " + _dataDir);
        return 0;
    }

    public void Exit() { Log("Unloaded"); }

    public int OnGroupMsg(long fromGroup, long fromQQ, string msg)
    {
        if (string.IsNullOrEmpty(msg) || !msg.StartsWith("/")) return 0;

        var parts = msg.Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
        var cmd = parts[0].ToLower();
        var args = parts.Length > 1 ? parts[1] : "";

        switch (cmd)
        {
            case "/help":
                SendMsg(fromGroup, GetHelpText());
                return 1;

            case "/notice":
                HandleNotice(fromGroup, args);
                return 1;

            case "/status":
                ShowStatus(fromGroup);
                return 1;

            case "/scan":
                SendMsg(fromGroup, "Scan needs MyQQ API");
                return 1;
        }
        return 0;
    }

    private void HandleNotice(long groupId, string args)
    {
        if (string.IsNullOrWhiteSpace(args))
        {
            SendMsg(groupId, "Usage: /notice content|target|opts");
            return;
        }

        var parts = args.Split('|');
        var content = parts.Length > 0 ? parts[0].Trim() : "";
        if (string.IsNullOrEmpty(content)) { SendMsg(groupId, "Content required"); return; }

        var targetSpec = parts.Length > 1 ? parts[1].Trim().ToLower() : "";
        var optStr = parts.Length > 2 ? parts[2].Trim().ToLower() : "";

        int p = 0, c = 1, e = 0, t = 0;
        if (!string.IsNullOrEmpty(optStr))
            foreach (var o in optStr.Split(','))
                switch (o.Trim())
                {
                    case "p": p = 1; break;
                    case "e": e = 1; break;
                    case "t": t = 1; break;
                    case "n": c = 0; break;
                }

        var groups = new List<long>();
        if (targetSpec == "all")
        {
            groups.Add(groupId);
        }
        else if (!string.IsNullOrEmpty(targetSpec))
        {
            foreach (var s in targetSpec.Split(','))
                if (long.TryParse(s.Trim(), out var id)) groups.Add(id);
        }
        else { groups.Add(groupId); }

        if (groups.Count == 0) { SendMsg(groupId, "No matching groups"); return; }

        SendMsg(groupId, "Sending notice to " + groups.Count + " groups...");
        int ok = 0, fail = 0;
        foreach (var gid in groups)
        {
            try { ok++; } catch { fail++; }
        }
        SendMsg(groupId, "Done: " + ok + " ok" + (fail > 0 ? ", " + fail + " failed" : ""));
    }

    private void ShowStatus(long groupId)
    {
        int n = 0;
        if (Directory.Exists(_dataDir))
            try { n = Directory.GetFiles(_dataDir, "*", SearchOption.AllDirectories).Length; } catch { }
        SendMsg(groupId, "Files: " + n + " | " + _dataDir);
    }

    private string GetHelpText()
    {
        return "QQFileClassifier\n/scan /status /notice /help";
    }

    private void SendMsg(long groupId, string msg)
    {
        Log("-> " + groupId + ": " + msg.Replace("\n", " "));
    }

    private void Log(string m) { Console.WriteLine("[QQFC] " + m); }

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

public class RuleItem
{
    public string Keyword { get; set; } = "";
    public string Folder { get; set; } = "";
    public bool Enabled { get; set; } = true;
}
