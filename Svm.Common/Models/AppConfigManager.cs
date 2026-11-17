namespace Svm.Common.Models;

public class AppConfigManager<T>
{
    private const string filenameTempalte = "{0}-AppConfig.json";
    private string _appName;
    private string _directory;
    private Func<T, Task<T>> _saveConfig;
    private Func<T, Task> _loadConfig;
    private Func<T> _makeConfig;

    public string FilePath => Path.Combine(_directory, string.Format(filenameTempalte, [_appName]));
    public T Config { get; private set; } = default!;

    public AppConfigManager(string appName, Func<T, Task<T>> saveConfig, Func<T, Task> loadConfig, Func<T> makeConfig, string? directory = null)
    {
        _appName = appName;
        _directory = directory is not null && directory.DirectoryExist() ? directory : Environment.CurrentDirectory;
        _saveConfig = saveConfig;
        _loadConfig = loadConfig;
        _makeConfig = makeConfig;
    }

    public async Task Load()
    {
        try
        {
            Config = FilePath.FromJsonFile<T>() ?? _makeConfig();
        }
        catch (Exception)
        {
            Config = _makeConfig();
        }
        await _loadConfig(Config);
    }

    public async Task Save()
    {
        try
        {
            var newConfig = (await _saveConfig(Config)) ?? _makeConfig();
            newConfig?.ToJsonIndented().WriteToFile(FilePath);
        }
        catch (Exception)
        {

        }
    }
}
