using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using HappyCheats.Core;
using UnityEngine;

namespace HappyCheats.Dearbnb;

[BepInPlugin("happycheats.dearbnb", "HappyCheats Dearbnb", DearbnbRules.Version)]
[BepInProcess("Dearbnb.exe")]
public sealed class Plugin : BaseUnityPlugin
{
    private readonly int pid = Process.GetCurrentProcess().Id;
    private Mailbox mailbox;
    private Runtime game;
    private string hash = "";
    private string message = "Load a Dearbnb game. / 请载入游戏。";
    private float pollAt, publishAt;

    private void Awake()
    {
        try
        {
            mailbox = new Mailbox(Path.Combine(Paths.BepInExRootPath, "HappyCheats", "dearbnb"));
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(Path.Combine(Paths.GameRootPath, DearbnbRules.Assembly)))
                hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            if (hash != DearbnbRules.Sha256)
                throw new NotSupportedException("Unsupported Dearbnb game files. Check Library Update.");
            game = new Runtime();
        }
        catch (Exception ex) { message = ex.Message; Logger.LogError(ex); }
    }

    private void Update()
    {
        float now = Time.realtimeSinceStartup;
        if (mailbox == null || now < pollAt) return;
        pollAt = now + 0.12f;
        try
        {
            bool changed = game != null && game.Refresh();
            if (changed) message = game.Ready ? "Dearbnb ready. / 已就绪。" : "Load a Dearbnb game. / 请载入游戏。";
            var result = game == null ? null : mailbox.Poll(game, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (result != null) message = result;
            if (!changed && result == null && now < publishAt) return;
            publishAt = now + 0.5f;
            mailbox.Publish(new {
                schema_version = 1, plugin_version = DearbnbRules.Version, process_id = pid, session_id = game?.Session,
                assembly_sha256 = hash, bindings_valid = game != null, ready = game?.Ready == true,
                message, values = game?.Values(), last_command = mailbox.LastCommand
            });
        }
        catch (Exception ex) { pollAt = now + 2f; Logger.LogError(ex); }
    }
}
