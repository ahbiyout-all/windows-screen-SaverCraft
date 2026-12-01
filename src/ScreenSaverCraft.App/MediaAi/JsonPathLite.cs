using System.Text.Json;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// 사용자 정의 응답 경로를 읽는 최소 JSON 경로 해석기.
/// 예: data.0.b64_json, candidates.0.content.parts.0.inlineData.data
/// </summary>
internal static class JsonPathLite
{
    public static string? ReadString(JsonElement root, string? path)
    {
        var value = Resolve(root, path);
        if (value is null) return null;
        if (value.Value.ValueKind == JsonValueKind.String) return value.Value.GetString();
        if (value.Value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
            return value.Value.GetRawText();
        return null;
    }

    public static JsonElement? Resolve(JsonElement root, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return root;
        var current = root;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, out var index))
            {
                if (index < 0 || index >= current.GetArrayLength()) return null;
                current = current[index];
                continue;
            }
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out var next))
                return null;
            current = next;
        }
        return current;
    }
}
