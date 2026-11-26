using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Reads a map's save folder into plain strings for the save-info popup. The
// game writes playerdata.txt (Movement.save), Timer.txt (playtime) and the
// course files; nothing here changes any of them. Every field is optional and
// parsed defensively - a renamed or missing field just shows "unknown".
internal sealed class SaveStats
{
    public bool HasSave;
    public string Folder;
    public string Playtime = "unknown";
    public string Position = "unknown";
    public string Camera = "unknown";
    public string Checkpoint = "unknown";
    public string Currencies = "unknown";
    public string Upgrades = "unknown";
    public string Abilities = "unknown";
    public string Progress = "unknown";
    public string LastPlayed = "unknown";
    public string Courses = "unknown";

    public static SaveStats Read(string folder, string mapId = null)
    {
        var stats = new SaveStats { Folder = folder };
        try
        {
            var dir = SaveSwap.Full(folder);
            if (!Directory.Exists(dir)) return stats;
            var playerFile = dir + "/playerdata.txt";
            stats.HasSave = File.Exists(playerFile);

            var timer = dir + "/Timer.txt";
            if (File.Exists(timer))
            {
                double seconds;
                if (double.TryParse(File.ReadAllText(timer).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
                    stats.Playtime = Duration(seconds);
            }

            var last = SaveNames.LastPlayed(mapId);
            var when = last ?? (stats.HasSave ? File.GetLastWriteTime(playerFile) : (DateTime?)null);
            if (when.HasValue)
                stats.LastPlayed = when.Value.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)
                    + (last.HasValue ? "" : " (file time)");

            if (stats.HasSave)
            {
                var player = Parse(playerFile);
                if (player != null)
                {
                    stats.Position = Point(player["_respawnPoint"]); // the player resumes at the checkpoint
                    stats.Checkpoint = Point(player["_respawnPoint"]);
                    stats.Camera = Point(player["_camPos"]);
                    stats.Currencies = Pairs(player["_currencies"], typeof(globalStats.Currencies));
                    stats.Upgrades = UpgradeSummary(player["_globalUpgradeDict"]);
                    stats.Abilities = AbilitySummary(player);
                    stats.Progress = ProgressSummary(player);
                }
            }

            int courses = 0;
            try { courses = Directory.GetFiles(dir, "course*data.txt").Length; } catch { }
            stats.Courses = courses.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RechargeMaps] reading save stats for '" + folder + "': " + e.Message);
        }
        return stats;
    }

    private static JObject Parse(string file)
    {
        try { return JObject.Parse(File.ReadAllText(file)); }
        catch (Exception e) { Debug.LogWarning("[RechargeMaps] couldn't parse " + file + ": " + e.Message); return null; }
    }

    private static double? Num(JToken token)
    {
        if (token == null || token.Type == JTokenType.Null) return null;
        try
        {
            double value;
            if (double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
        }
        catch { }
        return null;
    }

    private static bool Bool(JToken token)
    {
        try { return token != null && token.Value<bool>(); }
        catch { return false; }
    }

    private static string Point(JToken token)
    {
        var x = Num(token?["x"]);
        var y = Num(token?["y"]);
        if (!x.HasValue || !y.HasValue) return "unknown";
        return x.Value.ToString("0.#", CultureInfo.InvariantCulture) + ", " + y.Value.ToString("0.#", CultureInfo.InvariantCulture);
    }

    // The game saves dictionaries as arrays of { _Key, _Value } pairs. Enum
    // names come from the game itself, so a game update adding a currency or
    // upgrade needs no change here.
    private static string Pairs(JToken token, Type enumType)
    {
        var array = token as JArray;
        if (array == null || array.Count == 0) return "none";
        var parts = new List<string>();
        foreach (var pair in array)
        {
            var keyToken = pair?["_Key"];
            var value = Num(pair?["_Value"]);
            if (value == null || value.Value == 0d) continue;
            int key;
            string name = "unknown";
            if (keyToken != null && int.TryParse(keyToken.ToString(), out key))
                name = Enum.GetName(enumType, key) ?? ("#" + key.ToString(CultureInfo.InvariantCulture));
            parts.Add(name + ": " + Amount(value.Value));
        }
        return parts.Count == 0 ? "none" : string.Join(", ", parts.ToArray());
    }

    private static string UpgradeSummary(JToken token)
    {
        var array = token as JArray;
        if (array == null || array.Count == 0) return "none unlocked";
        var names = new List<string>();
        int total = 0;
        foreach (var pair in array)
        {
            var value = Num(pair?["_Value"]);
            if (value == null || value.Value <= 0d) continue;
            total++;
            int key;
            if (pair?["_Key"] != null && int.TryParse(pair["_Key"].ToString(), out key))
            {
                var name = Enum.GetName(typeof(globalStats.globalUpgradeSet), key);
                if (!string.IsNullOrEmpty(name)) names.Add(name);
            }
        }
        if (total == 0) return "none unlocked";
        const int maxShown = 5;
        var shown = names.Count > maxShown ? names.GetRange(0, maxShown) : names;
        return total + " unlocked" + (names.Count == 0 ? "" : " (" + string.Join(", ", shown.ToArray())
            + (names.Count > maxShown ? " +" + (names.Count - maxShown) + " more" : "") + ")");
    }

    private static string AbilitySummary(JObject player)
    {
        var parts = new List<string>();
        if (Bool(player["_dashUnlocked"])) parts.Add("dash x" + (Num(player["_maxDashes"])?.ToString("0", CultureInfo.InvariantCulture) ?? "?"));
        if (Bool(player["_airJumpUnlocked"])) parts.Add("air jump x" + (Num(player["_maxAirJumps"])?.ToString("0", CultureInfo.InvariantCulture) ?? "?"));
        if (Bool(player["_wallJumpUnlocked"])) parts.Add("wall jump");
        if (Bool(player["_blockSwapUnlocked"])) parts.Add("block swap");
        if (Bool(player["_omniDashUnlocked"])) parts.Add("omni dash");
        return parts.Count == 0 ? "none" : string.Join(", ", parts.ToArray());
    }

    private static string ProgressSummary(JObject player)
    {
        var parts = new List<string>();
        var zone = Num(player["_currentZone"]);
        if (zone.HasValue) parts.Add("zone " + zone.Value.ToString("0", CultureInfo.InvariantCulture));
        var state = Num(player["_area1State"]);
        if (state.HasValue)
        {
            var stateName = Enum.GetName(typeof(globalStats.area1states), (int)state.Value);
            parts.Add("area 1: " + (string.IsNullOrEmpty(stateName) ? state.Value.ToString("0", CultureInfo.InvariantCulture) : stateName));
        }
        var teleporters = player["_visitedTeleporters"] as JArray;
        if (teleporters != null) parts.Add(teleporters.Count + " teleporters");
        if (Bool(player["_zone2cleared"])) parts.Add("zone 2 cleared");
        var score = Num(player["_vmanScore"]);
        if (score.HasValue && score.Value != 0d) parts.Add("V-man " + Amount(score.Value));
        return parts.Count == 0 ? "unknown" : string.Join(", ", parts.ToArray());
    }

    private static string Duration(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds) return "unknown";
        var span = TimeSpan.FromSeconds(seconds);
        return (int)span.TotalHours + "h " + span.Minutes.ToString("00", CultureInfo.InvariantCulture) + "m " + span.Seconds.ToString("00", CultureInfo.InvariantCulture) + "s";
    }

    // Currency amounts run into 1e24; abbreviate so a row doesn't overflow the popup.
    private static string Amount(double value)
    {
        var sign = value < 0 ? "-" : "";
        value = Math.Abs(value);
        var units = new[] { "", "K", "M", "B", "T", "Qa", "Qi", "Sx" };
        int i = 0;
        while (value >= 1000d && i < units.Length - 1) { value /= 1000d; i++; }
        return sign + value.ToString(i == 0 ? "N0" : "0.##", CultureInfo.InvariantCulture) + units[i];
    }
}
