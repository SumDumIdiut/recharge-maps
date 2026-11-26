using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Display names for Navigator map saves. One small JSON file lives beside the
// per-map save folders (<persistentDataPath>/SavedataMaps/navigator-names.json),
// NOT inside /Savedata or /Savedatabackup, so SaveSwap never moves, copies or
// deletes it when a map's save is swapped in for a scene load. It also survives
// a map save being reset or deleted (rename before playing, then play fresh).
//
// Entries: { "<map id>": { "name": "...", "played": "<UTC ISO timestamp>" } }
internal static class SaveNames
{
    // Mirrors MapSaves.MapsRoot; deliberately kept here so this file stays independent.
    private const string FileName = "/SavedataMaps/navigator-names.json";
    private const int MaxNameLength = 48;
    private static readonly object Gate = new object();

    private static string Path => Application.persistentDataPath + FileName;

    // The file is tiny; read it on each call so a rename is visible immediately
    // and no in-memory cache can drift from what's on disk.
    private static JObject Read()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(Path)) return new JObject();
                var token = JToken.Parse(File.ReadAllText(Path));
                return token as JObject ?? new JObject();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RechargeMaps] couldn't read save names: " + e.Message);
                return new JObject();
            }
        }
    }

    private static void Write(JObject data)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                var tmp = Path + ".tmp";
                File.WriteAllText(tmp, data.ToString());
                // Replace in one step: a crash mid-write leaves the old file intact.
                File.Copy(tmp, Path, true);
                File.Delete(tmp);
            }
            catch (Exception e) { Debug.LogWarning("[RechargeMaps] couldn't save names: " + e.Message); }
        }
    }

    private static JObject Entry(JObject data, string mapId, bool create)
    {
        if (string.IsNullOrEmpty(mapId)) return null;
        var entry = data[mapId] as JObject;
        if (entry == null && create)
        {
            entry = new JObject();
            data[mapId] = entry;
        }
        return entry;
    }

    // TMP's rich-text parser would swallow <...> in a name; keep names plain.
    public static string Sanitize(string name)
    {
        if (name == null) return "";
        var chars = name.Replace('<', ' ').Replace('>', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
        return chars.Length > MaxNameLength ? chars.Substring(0, MaxNameLength).TrimEnd() : chars;
    }

    public static bool HasCustomName(string mapId)
    {
        if (string.IsNullOrEmpty(mapId)) return false;
        var entry = Entry(Read(), mapId, false);
        return entry != null && !string.IsNullOrWhiteSpace(entry["name"]?.ToString());
    }

    public static string DisplayName(string mapId, string fallback = null)
    {
        var named = HasCustomName(mapId) ? Entry(Read(), mapId, false)?["name"]?.ToString() : null;
        return !string.IsNullOrWhiteSpace(named) ? named.Trim() : (string.IsNullOrWhiteSpace(fallback) ? mapId : fallback.Trim());
    }

    // An empty name clears the custom name, so the row falls back to the map's own name.
    public static void SetName(string mapId, string name)
    {
        var clean = Sanitize(name);
        var data = Read();
        var entry = Entry(data, mapId, clean.Length > 0);
        if (entry == null) return;
        if (clean.Length > 0) entry["name"] = clean;
        else entry.Remove("name");
        if (!entry.HasValues) data.Remove(mapId);
        Write(data);
        Debug.Log("[RechargeMaps] save name for '" + mapId + "' set to '" + (clean.Length > 0 ? clean : "(map name)") + "'");
    }

    public static void NotePlayed(string mapId)
    {
        if (string.IsNullOrEmpty(mapId)) return;
        var data = Read();
        var entry = Entry(data, mapId, true);
        if (entry == null) return;
        entry["played"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        Write(data);
    }

    public static DateTime? LastPlayed(string mapId)
    {
        if (string.IsNullOrEmpty(mapId)) return null;
        var entry = Entry(Read(), mapId, false);
        var stamp = entry?["played"]?.ToString();
        if (string.IsNullOrEmpty(stamp)) return null;
        DateTime when;
        return DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when) ? (DateTime?)when : null;
    }
}
