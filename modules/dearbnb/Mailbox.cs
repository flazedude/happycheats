using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static HappyCheats.Core.DearbnbRules;

namespace HappyCheats.Dearbnb;

internal sealed class Mailbox
{
    private readonly string root, commands, responses;
    private readonly HashSet<Guid> seen = new HashSet<Guid>();
    internal string LastCommand { get; private set; }

    internal Mailbox(string root)
    {
        this.root = root;
        commands = Path.Combine(root, "commands");
        responses = Path.Combine(root, "responses");
        CheckPath(commands);
        CheckPath(responses);
        Directory.CreateDirectory(commands);
        Directory.CreateDirectory(responses);
    }

    private static void CheckPath(string path)
    {
        for (var p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked Dearbnb trainer paths are unsupported.");
    }

    private static void Write(string path, object data)
    {
        CheckPath(path);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonConvert.SerializeObject(data), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Publish(object status) => Write(Path.Combine(root, "status.json"), status);

    private static string Run(Runtime game, string path, string id, long now)
    {
        if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Oversized command.");
        var cmd = JObject.Parse(File.ReadAllText(path));
        if (cmd["schema_version"]?.Type != JTokenType.Integer || (int)cmd["schema_version"] != 1 ||
            (string)cmd["request_id"] != id || cmd["created_utc"]?.Type != JTokenType.Integer ||
            cmd["enabled"] != null || cmd["choice"] != null)
            throw new InvalidDataException("Invalid Dearbnb command.");
        long created = (long)cmd["created_utc"];
        if (created < now - Lifetime || created > now + 2) throw new InvalidDataException("Expired Dearbnb command.");
        var token = cmd["value"];
        if (token != null && token.Type != JTokenType.Null && token.Type != JTokenType.Integer)
            throw new InvalidDataException("Use a whole numeric amount.");
        return game.Execute((string)cmd["session_id"], (string)cmd["action"], (int?)token);
    }

    public string Poll(Runtime game, long now)
    {
        CheckPath(commands);
        string message = null;
        foreach (var path in Directory.EnumerateFiles(commands, "*.json")
            .Where(p => Guid.TryParseExact(Path.GetFileNameWithoutExtension(p), "N", out _)).Take(8))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            var response = Path.Combine(responses, id + ".json");
            CheckPath(path);
            CheckPath(response);
            // Mark before calling any setters. A lost response must never duplicate a grant.
            if (seen.Add(Guid.ParseExact(id, "N")) && !File.Exists(response))
            {
                bool ok;
                try { message = Run(game, path, id, now); ok = true; }
                catch (Exception error) { message = error.Message; ok = false; }
                LastCommand = id;
                Write(response, new { schema_version = 1, session_id = game.Session, request_id = id, success = ok, message });
            }
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return message;
    }
}
