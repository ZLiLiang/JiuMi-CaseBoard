using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed class PdfFontProvider : IDisposable
{
    private readonly Lazy<SKTypeface> _typeface;

    public PdfFontProvider()
    {
        _typeface = new Lazy<SKTypeface>(LoadTypeface, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public SKTypeface Typeface => _typeface.Value;

    private static SKTypeface LoadTypeface()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "NotoSansSC-Regular.otf"),
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Fonts", "NotoSansSC-Regular.otf"),
            "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
            "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc"
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                var loaded = SKTypeface.FromFile(path);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }

        return SKTypeface.Default;
    }

    public void Dispose()
    {
        if (_typeface.IsValueCreated && !ReferenceEquals(_typeface.Value, SKTypeface.Default))
        {
            _typeface.Value.Dispose();
        }
    }
}
