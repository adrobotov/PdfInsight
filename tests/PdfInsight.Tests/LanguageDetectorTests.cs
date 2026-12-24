using PdfInsight.Core.Routing;

namespace PdfInsight.Tests;

/// <summary>
/// CORE-14: language detection is separate from script detection. A Russian document
/// must yield Language="ru" and Script="cyrillic"; an English one Language="en"/"latin".
/// </summary>
public class LanguageDetectorTests
{
    [Fact]
    public void Russian_text_is_detected_as_ru()
    {
        var text = "Это отчёт за год. Мы показали, что выручка выросла, а издержки остались на прежнем уровне. Отчёт также содержит таблицу и примечание.";

        Assert.Equal("ru", LanguageDetector.Detect(text));
    }

    [Fact]
    public void English_text_is_detected_as_en()
    {
        var text = "This is the annual report. The revenue grew and the costs stayed flat. The report also contains a table and a note.";

        Assert.Equal("en", LanguageDetector.Detect(text));
    }

    [Fact]
    public void Cyrillic_without_stop_words_falls_back_to_ru()
    {
        var text = "Щелкунчик и щёлочь";

        Assert.Equal("ru", LanguageDetector.Detect(text));
    }

    [Fact]
    public void Latin_without_stop_words_falls_back_to_en()
    {
        var text = "Hello world";

        Assert.Equal("en", LanguageDetector.Detect(text));
    }

    [Fact]
    public void Empty_text_is_unknown()
    {
        Assert.Equal("unknown", LanguageDetector.Detect(""));
        Assert.Equal("unknown", LanguageDetector.Detect("   "));
    }

    [Fact]
    public void Script_detection_is_separate_from_language()
    {
        var router = new PageRouter(new RouterOptions());
        var russian = "Это русский текст с достаточным количеством символов для классификации страницы.";
        var english = "This is an English text with enough characters for page classification.";

        Assert.Equal("cyrillic", router.DetectScript(russian));
        Assert.Equal("latin", router.DetectScript(english));
        Assert.Equal("ru", LanguageDetector.Detect(russian));
        Assert.Equal("en", LanguageDetector.Detect(english));
    }
}