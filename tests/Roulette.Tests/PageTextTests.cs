using System.Text.RegularExpressions;
using Game.Api.Betting;

namespace Roulette.Tests;

public sealed partial class PageTextTests
{
    private static readonly string Source = Path.Combine(RepositoryRoot(), "src");

    [Fact]
    public void Languages_HaveTheSameKeysAndPlaceholders()
    {
        var (english, german) = Languages();

        Assert.NotEmpty(english);
        Assert.Equal(english.Keys.Order(), german.Keys.Order());
        foreach (var (key, text) in english)
        {
            Assert.False(string.IsNullOrWhiteSpace(german[key]), key);
            Assert.Equal(Placeholders(text), Placeholders(german[key]));
        }
    }

    [Theory]
    [InlineData("Game.Api/wwwroot/index.html")]
    [InlineData("Game.Api/wwwroot/app.js")]
    [InlineData("Roulette.Web/wwwroot/index.html")]
    [InlineData("Roulette.Web/wwwroot/demo.js")]
    [InlineData("Roulette.Web/wwwroot/about.js")]
    public void UsedKeys_Exist(string file)
    {
        var keys = Languages().English.Keys;
        var content = File.ReadAllText(Path.Combine(Source, file));

        var used = UsedKey().Matches(content).Select(match => match.Groups["key"].Value).ToArray();
        Assert.NotEmpty(used);
        Assert.Empty(used.Except(keys));

        // Keys such as `phase.${status}` are put together at run time. The start must exist.
        foreach (Match match in KeyStart().Matches(content))
        {
            Assert.Contains(keys, key => key.StartsWith(match.Groups["start"].Value, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("Game.Api/Program.cs")]
    [InlineData("Roulette.Demo/DemoApi.cs")]
    public void ErrorCodes_HaveATextWithTheSameEnglishWords(string file)
    {
        var english = Languages().English;
        var content = File.ReadAllText(Path.Combine(Source, file));
        var matches = file.StartsWith("Game", StringComparison.Ordinal)
            ? ServerError().Matches(content)
            : DemoError().Matches(content);

        Assert.True(matches.Count >= 4);
        foreach (Match match in matches)
        {
            var text = match.Groups["text"].Value.Replace("{DemoGame.MaxNameLength}", "20", StringComparison.Ordinal);
            Assert.Equal(text, english[$"error.{match.Groups["code"].Value}"]);
        }
    }

    [Fact]
    public void HelpButtons_HaveATitleAndAText()
    {
        var keys = Languages().English.Keys;
        // Only the demo explains the name: there a nickname is enough.
        foreach (var (file, expected) in new (string, string[])[]
        {
            ("Game.Api/wwwroot/index.html", ["page", "lobby", "leaderboard", "account", "table", "log"]),
            ("Roulette.Web/wwwroot/index.html", ["page", "login", "lobby", "leaderboard", "account", "table", "log"])
        })
        {
            var areas = HelpArea().Matches(File.ReadAllText(Path.Combine(Source, file)))
                .Select(match => match.Groups["area"].Value)
                .ToArray();
            Assert.Equal(expected, areas);
            foreach (var area in areas.Concat(["classic", "vip"]))
            {
                Assert.Contains($"help.title.{area}", keys);
                Assert.Contains($"help.{area}", keys);
            }
        }
    }

    [Fact]
    public void PossibleWinOnThePage_MatchesTheRules()
    {
        var script = File.ReadAllText(Path.Combine(Source, "Game.Api/wwwroot/app.js"));

        Assert.Contains($"const numberPayout = {BettingRules.Payout("number:17", 1)};", script);
        Assert.Contains($"const outsidePayout = {BettingRules.Payout("red", 1)};", script);
    }

    private static (Dictionary<string, string> English, Dictionary<string, string> German) Languages()
    {
        var content = File.ReadAllText(Path.Combine(Source, "Game.Api/wwwroot/texts.js"));
        var english = content.IndexOf("  en: {", StringComparison.Ordinal);
        var german = content.IndexOf("  de: {", StringComparison.Ordinal);
        Assert.InRange(english, 0, german);
        return (Entries(content[english..german]), Entries(content[german..]));
    }

    // ToDictionary also fails on a key that is there twice.
    private static Dictionary<string, string> Entries(string block) =>
        Entry().Matches(block).ToDictionary(match => match.Groups["key"].Value, match => match.Groups["text"].Value);

    private static string[] Placeholders(string text) =>
        [.. Placeholder().Matches(text).Select(match => match.Value).Order()];

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Roulette.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Roulette.slnx not found.");
        }

        return directory.FullName;
    }

    [GeneratedRegex("""^    "(?<key>[^"]+)": "(?<text>(?:[^"\\]|\\.)*)",?\r?$""", RegexOptions.Multiline)]
    private static partial Regex Entry();

    [GeneratedRegex("""(?:\bt\(|data-text(?:-\w+)?=|\btext: |dataset\.text = )"(?<key>[^"]+)""")]
    private static partial Regex UsedKey();

    [GeneratedRegex("""\b(?:t|hasText)\(`(?<start>[^`$]+)\$""")]
    private static partial Regex KeyStart();

    [GeneratedRegex("data-help=\"(?<area>[^\"]+)\"")]
    private static partial Regex HelpArea();

    [GeneratedRegex("""\{\w+\}""")]
    private static partial Regex Placeholder();

    [GeneratedRegex("""code = "(?<code>[^"]+)", error = "(?<text>[^"]+)""")]
    private static partial Regex ServerError();

    [GeneratedRegex("""Error\(\d+, \$?"(?<text>[^"]+)", "(?<code>[^"]+)"\)""")]
    private static partial Regex DemoError();
}
