using PdfInsight.Core.Parsing;

namespace PdfInsight.Tests;

public class MojibakeRepairerTests
{
    [Fact]
    public void Repair_leaves_plain_latin_text_unchanged()
    {
        const string text = "Hello, world";

        Assert.Equal(text, MojibakeRepairer.Repair(text));
        Assert.False(MojibakeRepairer.LooksLikeMojibake(text));
    }

    [Theory]
    [InlineData("café")]
    [InlineData("Müller")]
    [InlineData("Straße")]
    [InlineData("Grand Hôtel")]
    public void Repair_leaves_accented_latin_text_unchanged(string text)
    {
        Assert.Equal(text, MojibakeRepairer.Repair(text));
        Assert.False(MojibakeRepairer.LooksLikeMojibake(text));
    }

    [Fact]
    public void Repair_leaves_valid_cyrillic_unchanged()
    {
        const string text = "Привет, мир";

        Assert.Equal(text, MojibakeRepairer.Repair(text));
        Assert.False(MojibakeRepairer.LooksLikeMojibake(text));
    }

    [Fact]
    public void Repair_fixes_cp1251_mojibake()
    {
        // "Ïðèâåò" is "Привет" encoded as CP1251 and read as Latin-1.
        Assert.Equal("Привет", MojibakeRepairer.Repair("Ïðèâåò"));
        Assert.True(MojibakeRepairer.LooksLikeMojibake("Ïðèâåò"));
    }

    [Fact]
    public void Repair_fixes_uppercase_map()
    {
        // ÂÇÀÁ -> ВЗАБ: the old map had Â->А and Ç->Г and missed À Á Ã Ä Õ.
        Assert.Equal("ВЗАБ", MojibakeRepairer.Repair("ÂÇÀÁ"));
        Assert.Equal("ГДХ", MojibakeRepairer.Repair("ÃÄÕ"));
    }

    [Fact]
    public void Repair_fixes_lowercase_map()
    {
        // ôõ -> фх: the old map missed ô and õ.
        Assert.Equal("фх", MojibakeRepairer.Repair("ôõ"));
    }

    [Fact]
    public void Repair_keeps_mojibake_punctuation_and_digits()
    {
        Assert.Equal("Привет, 2024!", MojibakeRepairer.Repair("Ïðèâåò, 2024!"));
    }

    [Fact]
    public void Repair_keeps_single_accented_char()
    {
        // A lone "é" could be French é or Cyrillic й; leave it alone.
        Assert.Equal("é", MojibakeRepairer.Repair("é"));
        Assert.False(MojibakeRepairer.LooksLikeMojibake("é"));
    }

    [Fact]
    public void Repair_keeps_mixed_cyrillic_and_latin_text()
    {
        const string text = "Привет, café";

        Assert.Equal(text, MojibakeRepairer.Repair(text));
    }
}
