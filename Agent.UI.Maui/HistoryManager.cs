using System.Text.Json;
using System.Collections.Generic;
using Microsoft.Maui.Storage;

namespace Agent.UI.Maui;

public static class HistoryManager
{
    private const string UrlsKey = "HistoryUrls";
    private const string CvsKey = "HistoryCvs";

    public static List<string> GetUrls() => GetList(UrlsKey);
    public static List<string> GetCvs() => GetList(CvsKey);

    public static void AddUrl(string url) => AddToList(UrlsKey, url);
    public static void AddCv(string cvPath) => AddToList(CvsKey, cvPath);

    public static void RemoveUrl(string url) => RemoveFromList(UrlsKey, url);
    public static void RemoveCv(string cvPath) => RemoveFromList(CvsKey, cvPath);

    public static void ClearUrls() => Preferences.Default.Remove(UrlsKey);
    public static void ClearCvs() => Preferences.Default.Remove(CvsKey);

    private static List<string> GetList(string key)
    {
        string json = Preferences.Default.Get(key, string.Empty);
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    private static void AddToList(string key, string item)
    {
        if (string.IsNullOrWhiteSpace(item)) return;
        var list = GetList(key);
        list.Remove(item);
        list.Insert(0, item);
        Preferences.Default.Set(key, JsonSerializer.Serialize(list));
    }

    private static void RemoveFromList(string key, string item)
    {
        var list = GetList(key);
        if (list.Remove(item))
        {
            Preferences.Default.Set(key, JsonSerializer.Serialize(list));
        }
    }
}
