using System.Globalization;

namespace Launcher.Core;

public sealed class RconServerStatus
{
    public string ServerName { get; set; } = "";
    public string Map { get; set; } = "";
    public string Mode { get; set; } = "";
    public int Players { get; set; }
    public int MaxPlayers { get; set; }
    public int RoundsPlayed { get; set; }
    public int RoundsTotal { get; set; }
    public int RoundTime { get; set; }
}

public sealed class RconPlayerRow
{
    public string Name { get; set; } = "";
    public int TeamId { get; set; }
    public int SquadId { get; set; }
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Score { get; set; }
    public int Ping { get; set; }
    public string Kind { get; set; } = "";
}

public sealed class RconSnapshot
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public RconServerStatus? Status { get; init; }
    public List<RconPlayerRow> Players { get; init; } = new();
    public List<MapListEntry> Rotation { get; init; } = new();
    public int CurrentIndex { get; init; } = -1;
    public int NextIndex { get; init; } = -1;
}

public static class RconControlService
{
    private static string T(string language, string key, params object[] args) =>
        args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);

    public static async Task<RconSnapshot> RefreshAsync(ServiceDefinition def, string language, int timeoutMs = 5000)
    {
        if (!FrostbiteRcon.IsSupported(def))
            return new RconSnapshot { Ok = false, Message = T(language, "rcon.err_not_supported") };
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var snapshot = new RconSnapshot { Ok = true };
            var info = await rcon.SendCommandAsync("serverInfo", timeoutMs).ConfigureAwait(false);
            if (info.Length >= 6 && string.Equals(info[0], "OK", StringComparison.OrdinalIgnoreCase))
            {
                var status = new RconServerStatus
                {
                    ServerName = info[1],
                    Mode = info[4],
                    Map = info[5],
                };
                if (int.TryParse(info[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var players)) status.Players = players;
                if (int.TryParse(info[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxPlayers)) status.MaxPlayers = maxPlayers;
                if (info.Length > 6 && int.TryParse(info[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var played)) status.RoundsPlayed = played;
                if (info.Length > 7 && int.TryParse(info[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var total)) status.RoundsTotal = total;
                if (info.Length > 8 && int.TryParse(info[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var teams) && info.Length > 9 + teams + 6)
                {
                    if (int.TryParse(info[9 + teams + 6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var roundTime)) status.RoundTime = roundTime;
                }
                snapshot = new RconSnapshot
                {
                    Ok = true,
                    Status = status,
                    Players = snapshot.Players,
                    Rotation = snapshot.Rotation,
                    CurrentIndex = snapshot.CurrentIndex,
                    NextIndex = snapshot.NextIndex,
                };
            }
            else
            {
                return new RconSnapshot { Ok = false, Message = T(language, "rcon.err_failed", "serverInfo: " + string.Join(" ", info)) };
            }

            var pw = await rcon.SendCommandAsync("admin.listPlayers all", timeoutMs).ConfigureAwait(false);
            if (pw.Length == 0 || !string.Equals(pw[0], "OK", StringComparison.OrdinalIgnoreCase))
                pw = await rcon.SendCommandAsync("listPlayers all", timeoutMs).ConfigureAwait(false);
            var playersList = ParsePlayers(pw);

            var rotation = new List<MapListEntry>();
            var mw = await rcon.SendCommandAsync("mapList.list", timeoutMs).ConfigureAwait(false);
            if (mw.Length >= 3 && string.Equals(mw[0], "OK", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(mw[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) &&
                    int.TryParse(mw[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var per) && per >= 2)
                {
                    for (var k = 0; k < count; k++)
                    {
                        var b = 3 + k * per;
                        if (b + per > mw.Length) break;
                        var rounds = per >= 3 && int.TryParse(mw[b + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : 1;
                        rotation.Add(new MapListEntry { Map = mw[b], Mode = mw[b + 1], Rounds = Math.Max(1, rounds) });
                    }
                }
            }
            var cur = -1;
            var nxt = -1;
            var iw = await rcon.SendCommandAsync("mapList.getMapIndices", timeoutMs).ConfigureAwait(false);
            if (iw.Length >= 3 && string.Equals(iw[0], "OK", StringComparison.OrdinalIgnoreCase))
            {
                int.TryParse(iw[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cur);
                int.TryParse(iw[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out nxt);
            }
            var finalStatus = snapshot.Status;
            return new RconSnapshot
            {
                Ok = true,
                Status = finalStatus,
                Players = playersList,
                Rotation = rotation,
                CurrentIndex = cur,
                NextIndex = nxt,
            };
        }
        catch (Exception ex)
        {
            return new RconSnapshot { Ok = false, Message = T(language, "rcon.err_failed", ex.Message) };
        }
    }

    public static List<RconPlayerRow> ParsePlayers(string[] words)
    {
        var result = new List<RconPlayerRow>();
        if (words.Length < 4 || !string.Equals(words[0], "OK", StringComparison.OrdinalIgnoreCase)) return result;
        if (!int.TryParse(words[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fieldCount) || fieldCount <= 0) return result;
        if (words.Length < 3 + fieldCount) return result;
        var fields = new string[fieldCount];
        for (var i = 0; i < fieldCount; i++) fields[i] = words[2 + i].Trim().ToLowerInvariant();
        if (!int.TryParse(words[2 + fieldCount], NumberStyles.Integer, CultureInfo.InvariantCulture, out var playerCount)) return result;
        var start = 3 + fieldCount;
        for (var p = 0; p < playerCount; p++)
        {
            var rowStart = start + p * fieldCount;
            if (rowStart + fieldCount > words.Length) break;
            var row = new RconPlayerRow();
            for (var f = 0; f < fieldCount; f++)
            {
                var value = words[rowStart + f];
                switch (fields[f])
                {
                    case "name":
                        row.Name = value;
                        break;
                    case "teamid":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var team);
                        row.TeamId = team;
                        break;
                    case "squadid":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var squad);
                        row.SquadId = squad;
                        break;
                    case "kills":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var kills);
                        row.Kills = kills;
                        break;
                    case "deaths":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var deaths);
                        row.Deaths = deaths;
                        break;
                    case "score":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var score);
                        row.Score = score;
                        break;
                    case "ping":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ping);
                        row.Ping = ping;
                        break;
                    case "type":
                        row.Kind = value;
                        break;
                }
            }
            result.Add(row);
        }
        return result;
    }

    private static async Task<OperationResult> SendCheckedAsync(ServiceDefinition def, string command, string language, int timeoutMs = 5000)
    {
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var words = await rcon.SendCommandAsync(command, timeoutMs).ConfigureAwait(false);
            if (words.Length > 0 && string.Equals(words[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Success(words.Length > 1 ? string.Join(" ", words.Skip(1)) : "");
            return OperationResult.Failure(words.Length == 0 ? "no answer" : string.Join(" ", words));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T(language, "rcon.err_failed", ex.Message));
        }
    }

    private static async Task<OperationResult> SendWordsCheckedAsync(ServiceDefinition def, IReadOnlyList<string> words, string language, int timeoutMs = 5000)
    {
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var answer = await rcon.SendWordsAsync(words, timeoutMs).ConfigureAwait(false);
            if (answer.Length > 0 && string.Equals(answer[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Success(answer.Length > 1 ? string.Join(" ", answer.Skip(1)) : "");
            return OperationResult.Failure(answer.Length == 0 ? "no answer" : string.Join(" ", answer));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T(language, "rcon.err_failed", ex.Message));
        }
    }

    private static string CleanMessage(string? text, int maxLength = 128)
    {
        var clean = new string((text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > maxLength) clean = clean.Substring(0, maxLength).TrimEnd();
        return clean;
    }

    public static async Task<OperationResult> SayAsync(ServiceDefinition def, string message, string language)
    {
        var text = CleanMessage(message, 128);
        if (text.Length == 0) return OperationResult.Failure(T(language, "rcon.err_say_empty"));
        var res = await SendWordsCheckedAsync(def, new[] { "admin.say", text, "all" }, language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.say_ok", text)) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> KickAsync(ServiceDefinition def, string player, string reason, string language)
    {
        if (string.IsNullOrWhiteSpace(player)) return OperationResult.Failure(T(language, "rcon.err_player_empty"));
        var why = CleanMessage(string.IsNullOrWhiteSpace(reason) ? T(language, "rcon.default_kick_reason") : reason, 80);
        var res = await SendWordsCheckedAsync(def, new[] { "admin.kickPlayer", player, why }, language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.kick_ok", player)) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> BanAsync(ServiceDefinition def, string player, string reason, string language)
    {
        if (string.IsNullOrWhiteSpace(player)) return OperationResult.Failure(T(language, "rcon.err_player_empty"));
        var why = CleanMessage(string.IsNullOrWhiteSpace(reason) ? T(language, "rcon.default_ban_reason") : reason, 80);
        var res = await SendWordsCheckedAsync(def, new[] { "banList.add", "name", player, "perm", why }, language).ConfigureAwait(false);
        if (!res.Ok) return OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
        var save = await SendCheckedAsync(def, "banList.save", language).ConfigureAwait(false);
        if (!save.Ok) return OperationResult.Failure(T(language, "rcon.err_failed", "banList.save: " + save.Message));
        return OperationResult.Success(T(language, "rcon.ban_ok", player));
    }

    public static async Task<OperationResult> KillAsync(ServiceDefinition def, string player, string language)
    {
        if (string.IsNullOrWhiteSpace(player)) return OperationResult.Failure(T(language, "rcon.err_player_empty"));
        var res = await SendWordsCheckedAsync(def, new[] { "admin.killPlayer", player }, language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.kill_ok", player)) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> ReloadMapListAsync(ServiceDefinition def, string language)
    {
        var res = await SendCheckedAsync(def, "mapList.load", language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.maplist_load_ok")) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> SaveMapListAsync(ServiceDefinition def, string language)
    {
        var res = await SendCheckedAsync(def, "mapList.save", language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.maplist_save_ok")) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> ApplyIndexAsync(ServiceDefinition def, int index, string map, string mode, bool now, string language)
    {
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var next = await rcon.SendWordsAsync(new[] { "mapList.setNextMapIndex", index.ToString(CultureInfo.InvariantCulture) }, 5000).ConfigureAwait(false);
            if (next.Length == 0 || !string.Equals(next[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Failure(T(language, "rcon.err_failed", "mapList.setNextMapIndex: " + string.Join(" ", next)));
            if (now)
            {
                var run = await rcon.SendWordsAsync(new[] { "mapList.runNextRound" }, 5000).ConfigureAwait(false);
                if (run.Length == 0 || !string.Equals(run[0], "OK", StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failure(T(language, "rcon.err_failed", "mapList.runNextRound: " + string.Join(" ", run)));
            }
            return OperationResult.Success(T(language, now ? "rcon.map_now_ok" : "rcon.map_next_only_ok", MapCatalog.MapName(def.GameKey, map), MapCatalog.ModeName(def.GameKey, mode)));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T(language, "rcon.err_failed", ex.Message));
        }
    }

    public static async Task<OperationResult> ChangePasswordAsync(ServiceDefinition def, string newPassword, string language)
    {
        if (!ServerSettingsService.IsValidPassword(newPassword)) return OperationResult.Failure(T(language, "rcon.password_invalid"));
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var res = await rcon.SendWordsAsync(new[] { "admin.password", newPassword }, 5000).ConfigureAwait(false);
            if (res.Length == 0 || !string.Equals(res[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Failure(res.Length == 0 ? "no answer" : string.Join(" ", res));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(ex.Message);
        }
        try
        {
            using var check = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, newPassword, 4000).ConfigureAwait(false);
            var info = await check.SendCommandAsync("serverInfo", 5000).ConfigureAwait(false);
            if (info.Length == 0 || !string.Equals(info[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Failure("new password was not accepted");
        }
        catch (Exception ex)
        {
            return OperationResult.Failure("new password check: " + ex.Message);
        }
        return OperationResult.Success(T(language, "rcon.password_server_ok"));
    }

    public static async Task<OperationResult> RunNextRoundAsync(ServiceDefinition def, string language)
    {
        var res = await SendCheckedAsync(def, "mapList.runNextRound", language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.round_next_ok")) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> RestartRoundAsync(ServiceDefinition def, string language)
    {
        var res = await SendCheckedAsync(def, "mapList.restartRound", language).ConfigureAwait(false);
        return res.Ok ? OperationResult.Success(T(language, "rcon.round_restart_ok")) : OperationResult.Failure(T(language, "rcon.err_failed", res.Message));
    }

    public static async Task<OperationResult> EndRoundAsync(ServiceDefinition def, string language)
    {
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var before = await rcon.SendCommandAsync("serverInfo", 5000).ConfigureAwait(false);
            var ticketsBefore = TeamTickets(before);
            var res = await rcon.SendWordsAsync(new[] { "mapList.endRound", "1" }, 5000).ConfigureAwait(false);
            if (res.Length > 0 && string.Equals(res[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Success(T(language, "rcon.round_end_ok"));
            var reply = res.Length == 0 ? "no answer" : string.Join(" ", res);
            if (res.Length > 0 && string.Equals(res[0], "UnableToEndRound", StringComparison.OrdinalIgnoreCase))
            {
                if (ticketsBefore == 0) return OperationResult.Failure(T(language, "rcon.round_end_warmup"));
                if (ticketsBefore > 0)
                {
                    for (var attempt = 0; attempt < 4; attempt++)
                    {
                        await Task.Delay(400).ConfigureAwait(false);
                        var after = await rcon.SendCommandAsync("serverInfo", 5000).ConfigureAwait(false);
                        if (after.Length > 0 && string.Equals(after[0], "OK", StringComparison.OrdinalIgnoreCase) && TeamTickets(after) == 0)
                            return OperationResult.Success(T(language, "rcon.round_end_ok"));
                    }
                }
            }
            return OperationResult.Failure(T(language, "rcon.err_failed", reply));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T(language, "rcon.err_failed", ex.Message));
        }
    }

    private static int TeamTickets(string[] info)
    {
        if (info.Length < 10 || !string.Equals(info[0], "OK", StringComparison.OrdinalIgnoreCase)) return -1;
        if (!int.TryParse(info[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var teams) || teams < 0) return -1;
        if (teams == 0) return 0;
        if (info.Length < 9 + teams) return -1;
        var sum = 0;
        for (var i = 0; i < teams; i++)
        {
            if (!int.TryParse(info[9 + i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var score)) return -1;
            sum += score;
        }
        return sum;
    }

    public static async Task<OperationResult> PlayMapAsync(ServiceDefinition def, string map, string mode, bool now, string language)
    {
        if (!FrostbiteRcon.IsSupported(def)) return OperationResult.Failure(T(language, "rcon.err_not_supported"));
        try
        {
            using var rcon = await FrostbiteRcon.ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var mw = await rcon.SendCommandAsync("mapList.list", 5000).ConfigureAwait(false);
            var index = -1;
            var count = 0;
            if (mw.Length >= 3 && string.Equals(mw[0], "OK", StringComparison.OrdinalIgnoreCase))
            {
                int.TryParse(mw[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
                int.TryParse(mw[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var per);
                if (per >= 2)
                {
                    for (var k = 0; k < count; k++)
                    {
                        var b = 3 + k * per;
                        if (b + per > mw.Length) break;
                        if (string.Equals(mw[b], map, StringComparison.OrdinalIgnoreCase) && string.Equals(mw[b + 1], mode, StringComparison.OrdinalIgnoreCase))
                        {
                            index = k;
                            break;
                        }
                    }
                }
            }
            if (index < 0)
            {
                var add = await rcon.SendWordsAsync(new[] { "mapList.add", map, mode, "1" }, 5000).ConfigureAwait(false);
                if (add.Length == 0 || !string.Equals(add[0], "OK", StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failure(T(language, "rcon.err_failed", "mapList.add: " + string.Join(" ", add)));
                index = count;
            }
            var next = await rcon.SendWordsAsync(new[] { "mapList.setNextMapIndex", index.ToString(CultureInfo.InvariantCulture) }, 5000).ConfigureAwait(false);
            if (next.Length == 0 || !string.Equals(next[0], "OK", StringComparison.OrdinalIgnoreCase))
                return OperationResult.Failure(T(language, "rcon.err_failed", "mapList.setNextMapIndex: " + string.Join(" ", next)));
            if (now)
            {
                var run = await rcon.SendCommandAsync("mapList.runNextRound", 5000).ConfigureAwait(false);
                if (run.Length == 0 || !string.Equals(run[0], "OK", StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failure(T(language, "rcon.err_failed", "mapList.runNextRound: " + string.Join(" ", run)));
            }
            return OperationResult.Success(T(language, now ? "rcon.map_now_ok" : "rcon.map_next_ok", MapCatalog.MapName(def.GameKey, map), MapCatalog.ModeName(def.GameKey, mode)));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T(language, "rcon.err_failed", ex.Message));
        }
    }
}
