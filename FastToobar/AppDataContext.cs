using System.IO;
using System.Text.Json;

namespace FastToobar;

public class AppDataContext
{
    static AppDataContext()
    {
        Load();
    }
    public static AppDataContext Instance { get; private set; }
    public DateTime? TimerStart { get; set; }
    public static string DataFileName { get; set; } = "data.json";
    public TimeSpan Passed { get; set; }

    public static void Load()
    {
        if (File.Exists(DataFileName))
        {
            Instance = JsonSerializer.Deserialize<AppDataContext>(System.IO.File.ReadAllText(DataFileName));
        }
        else
        {
            Instance = new AppDataContext();
            Save();
        }
    }

    public static void Save()
    {
        File.WriteAllText(DataFileName, JsonSerializer.Serialize(Instance));
    }
}
