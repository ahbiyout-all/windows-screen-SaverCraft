namespace ScreenSaverCraft.Core;

/// <summary>
/// 재생목록 순환 순서를 계산한다. 섞기 모드에서는 한 순환이 끝날 때마다 다시 섞어
/// 같은 항목이 연속으로 반복되지 않도록 한다.
/// </summary>
public sealed class PlaylistRotation
{
    private readonly List<string> _templates;
    private readonly bool _shuffle;
    private readonly Random _random;
    private int _index = -1;

    public PlaylistRotation(IEnumerable<string> templates, bool shuffle, Random? random = null)
    {
        var known = Templates.All;
        _templates = (templates ?? [])
            .Where(template => !string.IsNullOrWhiteSpace(template))
            .Select(template => Array.Find(known, t =>
                string.Equals(t, template, StringComparison.OrdinalIgnoreCase)))
            .Where(template => template is not null)
            .Select(template => template!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _shuffle = shuffle;
        _random = random ?? Random.Shared;
        if (_shuffle && _templates.Count > 1) Shuffle();
    }

    public IReadOnlyList<string> TemplateIds => _templates;
    public int Count => _templates.Count;
    public string? Current => _index >= 0 && _index < _templates.Count ? _templates[_index] : null;

    /// <summary>다음에 표시할 템플릿을 돌려준다. 목록이 비어 있으면 null.</summary>
    public string? Next()
    {
        if (_templates.Count == 0) return null;
        _index++;
        if (_index >= _templates.Count)
        {
            _index = 0;
            if (_shuffle && _templates.Count > 1) Shuffle();
        }
        return _templates[_index];
    }

    private void Shuffle()
    {
        for (var i = _templates.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (_templates[i], _templates[j]) = (_templates[j], _templates[i]);
        }
    }
}
