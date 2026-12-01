using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenSaverCraft.Core;

public sealed class ScreenSaverProject
{
    public string Name { get; set; } = "새 화면보호기";
    public string Version { get; set; } = "1.0";
    public int IdleSeconds { get; set; } = 600;
    public SaverOptions Options { get; set; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static ScreenSaverProject CreateDefault(string template = Templates.Starfield)
    {
        var options = new SaverOptions { Template = template };
        return new ScreenSaverProject { Options = options };
    }
}
