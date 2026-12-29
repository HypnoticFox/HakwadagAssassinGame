using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class ConditionDescriptionsTests
{
    [Fact]
    public void AloneCondition_MirrorsEnglishAndDutchEquivalent()
    {
        var condition = AloneCondition.Create();

        Assert.Equal("Alone", ConditionDescriptions.English(condition));
        Assert.Equal("In je eentje", ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void WithXPeople_UsesMinPeopleInBothLanguages()
    {
        var condition = WithXPeopleCondition.Create(3);

        Assert.Equal("With at least 3 people", ConditionDescriptions.English(condition));
        Assert.Equal("Met minstens 3 personen", ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void WithSpecificPerson_WithName_UsesNameInBothLanguages()
    {
        var condition = WithSpecificPersonCondition.Create(Guid.NewGuid());

        Assert.Equal("With Casey", ConditionDescriptions.English(condition, "Casey"));
        Assert.Equal("Samen met Casey", ConditionDescriptions.Dutch(condition, "Casey"));
    }

    [Fact]
    public void WithSpecificPerson_WithoutName_UsesNoTargetPhrasing()
    {
        var condition = WithSpecificPersonCondition.Create(Guid.NewGuid());

        Assert.Equal("With a specific person", ConditionDescriptions.English(condition));
        Assert.Equal("Met een specifieke persoon", ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void WithSpecificPerson_DoesNotEmitTargetPersonId()
    {
        var personId = Guid.NewGuid();
        var condition = WithSpecificPersonCondition.Create(personId);

        var english = ConditionDescriptions.English(condition);
        var dutch = ConditionDescriptions.Dutch(condition);

        Assert.DoesNotContain(personId.ToString(), english);
        Assert.DoesNotContain(personId.ToString(), dutch);
    }

    [Theory]
    [InlineData("eating", "eten")]
    [InlineData("drinking", "drinken")]
    [InlineData("sitting", "zitten")]
    [InlineData("talking", "praten")]
    [InlineData("walking", "lopen")]
    [InlineData("laughing", "lachen")]
    public void MundaneAction_KnownAction_TranslatesDutch(string action, string dutch)
    {
        var condition = MundaneActionCondition.Create(action);

        Assert.Equal(action, ConditionDescriptions.English(condition));
        Assert.Equal(dutch, ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void MundaneAction_UnknownAction_FallsBackToStoredText()
    {
        var condition = MundaneActionCondition.Create("juggling");

        Assert.Equal("juggling", ConditionDescriptions.English(condition));
        Assert.Equal("juggling", ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void CustomCondition_ReturnsDescriptionInBothLanguages()
    {
        var condition = CustomCondition.Create("Hide behind the plant");

        Assert.Equal("Hide behind the plant", ConditionDescriptions.English(condition));
        Assert.Equal("Hide behind the plant", ConditionDescriptions.Dutch(condition));
    }

    [Fact]
    public void UnknownSubclass_FallsBackToDescribe()
    {
        var condition = new TestCondition();

        Assert.Equal("test", ConditionDescriptions.English(condition));
        Assert.Equal("test", ConditionDescriptions.Dutch(condition));
    }

    /// <summary>A test-only condition type not registered in the description translator.</summary>
    private sealed class TestCondition : Condition
    {
        public TestCondition() : base((ConditionType)999) { }
        public override string Describe() => "test";
    }
}
