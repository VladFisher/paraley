using Parley.Core;
using Parley.Translate;

namespace Parley.Tests;

public class CallPromptTests
{
    private static readonly Prompts Prompts = Prompts.LoadDefault();

    [Fact]
    public void IncomingPromptNamesTheLanguage()
    {
        var system = CallPrompt.IncomingSystem(Prompts, TranslationLanguage.Russian);
        Assert.Contains("на русский язык", system);
        Assert.DoesNotContain("{language}", system);
    }

    [Fact]
    public void OutgoingPromptNamesTheLanguage()
    {
        var system = CallPrompt.OutgoingSystem(Prompts, TranslationLanguage.English);
        Assert.Contains("на английский язык", system);
        Assert.DoesNotContain("{language}", system);
    }

    [Fact]
    public void UserMessageWithoutContextHasOnlyTheLine()
    {
        Assert.Equal("<line>Fine with me.</line>", CallPrompt.User("Fine with me.", []));
    }

    [Fact]
    public void UserMessagePutsContextBeforeTheLine()
    {
        var user = CallPrompt.User("Fine with me.", ["Джон: Let's move it to Friday."]);
        Assert.Equal("<context>\nДжон: Let's move it to Friday.\n</context>\n<line>Fine with me.</line>", user);
    }

    [Fact]
    public void CleanRemovesRepeatedTags()
    {
        Assert.Equal("Меня устраивает.", CallPrompt.Clean("  <line>Меня устраивает.</line>\n"));
    }

    [Fact]
    public void AllPromptsLoad()
    {
        Assert.False(string.IsNullOrWhiteSpace(Prompts.Summary));
        Assert.False(string.IsNullOrWhiteSpace(Prompts.SummaryNotes));
    }
}
