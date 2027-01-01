using HakwadagAssassinGame.Application.Dtos;
using HakwadagAssassinGame.Application.Exceptions;
using HakwadagAssassinGame.Application.Services;
using HakwadagAssassinGame.Core.Entities;
using HakwadagAssassinGame.Core.Entities.Conditions;
using HakwadagAssassinGame.Core.Enums;
using HakwadagAssassinGame.Core.Interfaces;
using NSubstitute;

namespace HakwadagAssassinGame.Tests.Unit.Application;

public sealed class ServiceHelpersTests
{
    // ── CreateDerangement ──────────────────────────────────────────────────

    [Fact]
    public void CreateDerangement_Valid_ProducesDerangement()
    {
        var memberships = new List<GamePlayer>
        {
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
        };
        // All active by default

        var result = ServiceHelpers.CreateDerangement(memberships);

        Assert.Equal(memberships.Count, result.Count);
        // No element should be at its original position
        for (var i = 0; i < memberships.Count; i++)
        {
            Assert.NotEqual(memberships[i].PlayerId, result[i]);
        }
    }

    [Fact]
    public void CreateDerangement_IgnoresInactiveMembers()
    {
        var active1 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var active2 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var active3 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var inactive = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        inactive.Deactivate();

        var memberships = new List<GamePlayer> { active1, inactive, active2, active3 };
        var result = ServiceHelpers.CreateDerangement(memberships);

        Assert.Equal(3, result.Count);
        Assert.NotEqual(active1.PlayerId, result[0]);
        Assert.NotEqual(active2.PlayerId, result[1]);
        Assert.NotEqual(active3.PlayerId, result[2]);
        Assert.DoesNotContain(inactive.PlayerId, result);
    }

    [Fact]
    public void CreateDerangement_LessThan3Active_ThrowsInvalidGameStateException()
    {
        var memberships = new List<GamePlayer>
        {
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
            GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid()),
        };

        var ex = Assert.Throws<InvalidGameStateException>(() =>
            ServiceHelpers.CreateDerangement(memberships));
        Assert.Contains("at least three", ex.Message.ToLower());
    }

    [Fact]
    public void CreateDerangement_EmptyList_ThrowsInvalidGameStateException()
    {
        var ex = Assert.Throws<InvalidGameStateException>(() =>
            ServiceHelpers.CreateDerangement(new List<GamePlayer>()));
        Assert.Contains("at least three", ex.Message.ToLower());
    }

    [Fact]
    public void CreateDerangement_ThreePlayers_ProducesDerangement()
    {
        var p1 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var p2 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var p3 = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid());
        var memberships = new List<GamePlayer> { p1, p2, p3 };

        var result = ServiceHelpers.CreateDerangement(memberships);

        Assert.Equal(3, result.Count);
        Assert.NotEqual(p1.PlayerId, result[0]);
        Assert.NotEqual(p2.PlayerId, result[1]);
        Assert.NotEqual(p3.PlayerId, result[2]);
    }

    // ── IsAdmin ────────────────────────────────────────────────────────────

    [Fact]
    public void IsAdmin_Creator_ReturnsTrue()
    {
        var membership = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid(), GameRole.Creator);
        Assert.True(ServiceHelpers.IsAdmin(membership));
    }

    [Fact]
    public void IsAdmin_CoAdmin_ReturnsTrue()
    {
        var membership = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid(), GameRole.CoAdmin);
        Assert.True(ServiceHelpers.IsAdmin(membership));
    }

    [Fact]
    public void IsAdmin_Player_ReturnsFalse()
    {
        var membership = GamePlayer.Create(Guid.NewGuid(), Guid.NewGuid(), GameRole.Player);
        Assert.False(ServiceHelpers.IsAdmin(membership));
    }

    // ── CloneCondition ─────────────────────────────────────────────────────

    [Fact]
    public void CloneCondition_AloneCondition_ClonesCorrectly()
    {
        var original = AloneCondition.Create();
        var cloned = ServiceHelpers.CloneCondition(original, Array.Empty<Player>());

        Assert.IsType<AloneCondition>(cloned);
        Assert.NotEqual(original.Id, cloned.Id);
        Assert.Equal(ConditionType.Alone, cloned.Type);
    }

    [Fact]
    public void CloneCondition_WithSpecificPersonCondition_ClonesCorrectly()
    {
        var otherPlayer = Player.Create("other@test.com", "Other", id: Guid.NewGuid());
        var original = WithSpecificPersonCondition.Create(Guid.NewGuid());
        var players = new[] { otherPlayer, Player.Create("another@test.com", "Another", id: Guid.NewGuid()) };

        var cloned = ServiceHelpers.CloneCondition(original, players);

        Assert.IsType<WithSpecificPersonCondition>(cloned);
        Assert.NotEqual(original.Id, cloned.Id);
        Assert.Equal(ConditionType.WithSpecificPerson, cloned.Type);
        var typedCloned = (WithSpecificPersonCondition)cloned;
        Assert.NotNull(typedCloned.TargetPersonId);
        // Should pick one of the other players
        Assert.Contains(typedCloned.TargetPersonId!.Value, players.Select(p => p.Id));
    }

    [Fact]
    public void CloneCondition_WithSpecificPersonCondition_NoOtherPlayers_SetsTargetPersonIdNull()
    {
        var original = WithSpecificPersonCondition.Create(Guid.NewGuid());

        var cloned = ServiceHelpers.CloneCondition(original, Array.Empty<Player>());

        var typedCloned = (WithSpecificPersonCondition)cloned;
        Assert.Null(typedCloned.TargetPersonId);
    }

    [Fact]
    public void CloneCondition_WithXPeopleCondition_ClonesCorrectly()
    {
        var original = WithXPeopleCondition.Create(3);
        var cloned = ServiceHelpers.CloneCondition(original, Array.Empty<Player>());

        Assert.IsType<WithXPeopleCondition>(cloned);
        Assert.NotEqual(original.Id, cloned.Id);
        Assert.Equal(ConditionType.WithXPeople, cloned.Type);
        Assert.Equal(3, ((WithXPeopleCondition)cloned).MinPeople);
    }

    [Fact]
    public void CloneCondition_MundaneActionCondition_ClonesCorrectly()
    {
        var original = MundaneActionCondition.Create("eating");
        var cloned = ServiceHelpers.CloneCondition(original, Array.Empty<Player>());

        Assert.IsType<MundaneActionCondition>(cloned);
        Assert.NotEqual(original.Id, cloned.Id);
        Assert.Equal(ConditionType.MundaneAction, cloned.Type);
        Assert.NotNull(((MundaneActionCondition)cloned).Action);
    }

    [Fact]
    public void CloneCondition_CustomCondition_ClonesCorrectly()
    {
        var original = CustomCondition.Create("Must be holding a coffee cup");
        var cloned = ServiceHelpers.CloneCondition(original, Array.Empty<Player>());

        Assert.IsType<CustomCondition>(cloned);
        Assert.NotEqual(original.Id, cloned.Id);
        Assert.Equal(ConditionType.Custom, cloned.Type);
        Assert.Equal("Must be holding a coffee cup", ((CustomCondition)cloned).Description);
    }

    [Fact]
    public void CloneCondition_UnknownConditionType_DefaultsToAlone()
    {
        var unknown = new TestCondition();
        var cloned = ServiceHelpers.CloneCondition(unknown, Array.Empty<Player>());

        Assert.IsType<AloneCondition>(cloned);
    }

    /// <summary>A test-only condition type not registered in CloneCondition's switch.</summary>
    private sealed class TestCondition : Condition
    {
        public TestCondition() : base((ConditionType)999) { }
        public override string Describe() => "test";
    }

    // ── CreateConditions ───────────────────────────────────────────────────

    [Fact]
    public async Task CreateConditions_EmptyLibrary_DefaultsToAloneCondition()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>())
            .Returns(new List<Condition>());

        var player = Player.Create("player@test.com", "Player", id: Guid.NewGuid());
        var result = await ServiceHelpers.CreateConditions(
            gameId, Guid.NewGuid(), Guid.NewGuid(),
            new[] { player }, library, CancellationToken.None);

        Assert.NotNull(result);
        // The default Alone template is the only one available, so it is duplicated to reach two.
        Assert.Equal(2, result.Count);
        Assert.All(result, condition => Assert.IsType<AloneCondition>(condition));
    }

    [Fact]
    public async Task CreateConditions_WithTemplates_SelectsConditions()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        var templates = new List<Condition>
        {
            AloneCondition.Create(),
            WithXPeopleCondition.Create(2),
            MundaneActionCondition.Create("eating"),
            CustomCondition.Create("Custom"),
        };
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(templates);

        var player = Player.Create("player@test.com", "Player", id: Guid.NewGuid());
        var result = await ServiceHelpers.CreateConditions(
            gameId, Guid.NewGuid(), Guid.NewGuid(),
            new[] { player }, library, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task CreateConditions_SingleTemplate_DuplicatesToTwo()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        var templates = new List<Condition>
        {
            WithXPeopleCondition.Create(3),
        };
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(templates);

        var player = Player.Create("player@test.com", "Player", id: Guid.NewGuid());
        var result = await ServiceHelpers.CreateConditions(
            gameId, Guid.NewGuid(), Guid.NewGuid(),
            new[] { player }, library, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.All(result, condition => Assert.IsType<WithXPeopleCondition>(condition));
        Assert.All(result, condition => Assert.Equal(3, ((WithXPeopleCondition)condition).MinPeople));
    }

    [Fact]
    public async Task CreateConditions_WithSpecificPerson_ExcludesHunterAndTarget()
    {
        var gameId = Guid.NewGuid();
        var hunterId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var bystander1 = Player.Create("b1@test.com", "Bystander1", id: Guid.NewGuid());
        var bystander2 = Player.Create("b2@test.com", "Bystander2", id: Guid.NewGuid());
        var hunter = Player.Create("hunter@test.com", "Hunter", id: hunterId);
        var target = Player.Create("target@test.com", "Target", id: targetId);
        var players = new[] { hunter, target, bystander1, bystander2 };

        var library = Substitute.For<IConditionLibrary>();
        var templates = new List<Condition> { WithSpecificPersonCondition.Create(null) };
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(templates);

        // Run many times to be confident — random selection should never pick hunter or target.
        for (var i = 0; i < 50; i++)
        {
            var result = await ServiceHelpers.CreateConditions(
                gameId, hunterId, targetId, players, library, CancellationToken.None);

            Assert.Equal(2, result.Count);
            foreach (var condition in result)
            {
                var specific = Assert.IsType<WithSpecificPersonCondition>(condition);
                Assert.NotNull(specific.TargetPersonId);
                Assert.NotEqual(hunterId, specific.TargetPersonId.Value);
                Assert.NotEqual(targetId, specific.TargetPersonId.Value);
            }
        }
    }

    [Fact]
    public async Task CreateConditions_WithExcludedConditions_SkipsEquivalentTemplates()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            AloneCondition.Create(),
            WithXPeopleCondition.Create(3),
            CustomCondition.Create("Custom"),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var excluded = new List<Condition> { AloneCondition.Create() };

        for (var i = 0; i < 20; i++)
        {
            var result = await ServiceHelpers.CreateConditions(
                gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
                CancellationToken.None, excluded);

            Assert.Equal(2, result.Count);
            Assert.Contains(result, condition => condition is WithXPeopleCondition { MinPeople: 3 });
            Assert.Contains(result, condition => condition is CustomCondition { Description: "Custom" });
            Assert.DoesNotContain(result, condition => condition is AloneCondition);
        }
    }

    [Fact]
    public async Task CreateConditions_ExcludedParameterizedCondition_MatchesOnParameters()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            WithXPeopleCondition.Create(2),
            WithXPeopleCondition.Create(3),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var excluded = new List<Condition> { WithXPeopleCondition.Create(2) };

        var result = await ServiceHelpers.CreateConditions(
            gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
            CancellationToken.None, excluded);

        // Excluding "with 2 people" leaves only "with 3 people" in the filtered pool, which is
        // fewer than two candidates, so the draw falls back to the full library: the preferred
        // "with 3 people" template is still included and the second condition is topped up from
        // the remaining library template ("with 2 people").
        Assert.Equal(2, result.Count);
        Assert.Contains(result, condition => condition is WithXPeopleCondition { MinPeople: 3 });
        Assert.Contains(result, condition => condition is WithXPeopleCondition { MinPeople: 2 });
    }

    [Fact]
    public async Task CreateConditions_ExcludedSpecificPersonTemplateWithoutPerson_MatchesAnySpecificPerson()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            WithSpecificPersonCondition.Create(null),
            AloneCondition.Create(),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var bystander = Player.Create("bystander@test.com", "Bystander", id: Guid.NewGuid());
        var excluded = new List<Condition> { WithSpecificPersonCondition.Create(bystander.Id) };

        var result = await ServiceHelpers.CreateConditions(
            gameId, hunter.Id, target.Id, new[] { hunter, target, bystander }, library,
            CancellationToken.None, excluded);

        // The specific-person template matches the exclusion, leaving only Alone in the filtered
        // pool. That is fewer than two candidates, so the draw falls back to the full library:
        // Alone is preferred and the specific-person template is topped up as the second condition.
        Assert.Equal(2, result.Count);
        Assert.Single(result, condition => condition is AloneCondition);
        Assert.Single(result, condition => condition is WithSpecificPersonCondition);
    }

    [Fact]
    public async Task CreateConditions_ExcludingAllTemplates_FallsBackToFullLibrary()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            AloneCondition.Create(),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var excluded = new List<Condition> { AloneCondition.Create() };

        var result = await ServiceHelpers.CreateConditions(
            gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
            CancellationToken.None, excluded);

        // The library has only one distinct template, so it is repeated to reach the fixed count.
        Assert.Equal(2, result.Count);
        Assert.All(result, condition => Assert.IsType<AloneCondition>(condition));
    }

    [Fact]
    public async Task CreateConditions_WithoutExcludedConditions_DrawsFromFullLibrary()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            AloneCondition.Create(),
            WithXPeopleCondition.Create(2),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());

        var result = await ServiceHelpers.CreateConditions(
            gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, condition => condition is AloneCondition);
        Assert.Contains(result, condition => condition is WithXPeopleCondition { MinPeople: 2 });
    }

    [Fact]
    public async Task CreateConditions_FilteredPoolHasAtLeastTwo_ReturnsTwoNonExcludedConditions()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            AloneCondition.Create(),
            WithXPeopleCondition.Create(3),
            MundaneActionCondition.Create("eating"),
            CustomCondition.Create("Custom"),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var excluded = new List<Condition> { AloneCondition.Create(), WithXPeopleCondition.Create(3) };

        for (var i = 0; i < 20; i++)
        {
            var result = await ServiceHelpers.CreateConditions(
                gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
                CancellationToken.None, excluded);

            Assert.Equal(2, result.Count);
            Assert.Contains(result, condition => condition is MundaneActionCondition);
            Assert.Contains(result, condition => condition is CustomCondition { Description: "Custom" });
            Assert.DoesNotContain(result, condition => condition is AloneCondition);
            Assert.DoesNotContain(result, condition => condition is WithXPeopleCondition);
        }
    }

    [Fact]
    public async Task CreateConditions_FilteredPoolHasOne_FallsBackAndIncludesNonExcludedTemplate()
    {
        var gameId = Guid.NewGuid();
        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var bystander = Player.Create("bystander@test.com", "Bystander", id: Guid.NewGuid());

        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            WithSpecificPersonCondition.Create(null),
            WithSpecificPersonCondition.Create(bystander.Id),
            AloneCondition.Create(),
        });
        var excluded = new List<Condition> { WithSpecificPersonCondition.Create(bystander.Id) };

        for (var i = 0; i < 20; i++)
        {
            var result = await ServiceHelpers.CreateConditions(
                gameId, hunter.Id, target.Id, new[] { hunter, target, bystander }, library,
                CancellationToken.None, excluded);

            // Both specific-person templates match the exclusion, leaving only Alone in the filtered
            // pool. That is fewer than two candidates, so the draw falls back to the full library:
            // Alone is the preferred template and a specific-person template is topped up as the
            // second condition.
            Assert.Equal(2, result.Count);
            Assert.Single(result, condition => condition is AloneCondition);
            Assert.Single(result, condition => condition is WithSpecificPersonCondition);
        }
    }

    [Fact]
    public async Task CreateConditions_LibraryOfTwoBothExcluded_FallsBackToBothTemplates()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            AloneCondition.Create(),
            CustomCondition.Create("Custom"),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var excluded = new List<Condition> { AloneCondition.Create(), CustomCondition.Create("Custom") };

        for (var i = 0; i < 20; i++)
        {
            var result = await ServiceHelpers.CreateConditions(
                gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
                CancellationToken.None, excluded);

            // Excluding everything leaves the filtered pool empty, so the full library is used and
            // both distinct templates are returned even though both were excluded.
            Assert.Equal(2, result.Count);
            Assert.Single(result, condition => condition is AloneCondition);
            Assert.Single(result, condition => condition is CustomCondition { Description: "Custom" });
        }
    }

    [Fact]
    public async Task CreateConditions_LibraryOfOneTemplate_ReturnsSameConditionTwice()
    {
        var gameId = Guid.NewGuid();
        var library = Substitute.For<IConditionLibrary>();
        library.GetAsync(gameId, Arg.Any<CancellationToken>()).Returns(new List<Condition>
        {
            CustomCondition.Create("Custom"),
        });

        var hunter = Player.Create("hunter@test.com", "Hunter", id: Guid.NewGuid());
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());

        var result = await ServiceHelpers.CreateConditions(
            gameId, hunter.Id, target.Id, new[] { hunter, target }, library,
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, condition => Assert.IsType<CustomCondition>(condition));
        Assert.All(result, condition => Assert.Equal("Custom", ((CustomCondition)condition).Description));
    }

    // ── RequirePlayerAsync ─────────────────────────────────────────────────

    [Fact]
    public async Task RequirePlayerAsync_PlayerExists_ReturnsPlayer()
    {
        var playerId = Guid.NewGuid();
        var expected = Player.Create("test@test.com", "Test", id: playerId);
        var repository = Substitute.For<IPlayerRepository>();
        repository.GetByIdAsync(playerId, Arg.Any<CancellationToken>()).Returns(expected);

        var result = await ServiceHelpers.RequirePlayerAsync(repository, playerId, CancellationToken.None);

        Assert.Same(expected, result);
    }

    [Fact]
    public async Task RequirePlayerAsync_PlayerNotFound_ThrowsPlayerNotFoundException()
    {
        var playerId = Guid.NewGuid();
        var repository = Substitute.For<IPlayerRepository>();
        repository.GetByIdAsync(playerId, Arg.Any<CancellationToken>()).Returns((Player?)null);

        await Assert.ThrowsAsync<PlayerNotFoundException>(() =>
            ServiceHelpers.RequirePlayerAsync(repository, playerId, CancellationToken.None));
    }

    // ── RequireGameAsync ───────────────────────────────────────────────────

    [Fact]
    public async Task RequireGameAsync_GameExists_ReturnsGame()
    {
        var gameId = Guid.NewGuid();
        var expected = Game.Create("Test", "CODE", DateTimeOffset.UtcNow.AddDays(1), 4, 10);
        var repository = Substitute.For<IGameRepository>();
        repository.GetByIdAsync(gameId, Arg.Any<CancellationToken>()).Returns(expected);

        var result = await ServiceHelpers.RequireGameAsync(repository, gameId, CancellationToken.None);

        Assert.Same(expected, result);
    }

    [Fact]
    public async Task RequireGameAsync_GameNotFound_ThrowsGameNotFoundException()
    {
        var gameId = Guid.NewGuid();
        var repository = Substitute.For<IGameRepository>();
        repository.GetByIdAsync(gameId, Arg.Any<CancellationToken>()).Returns((Game?)null);

        await Assert.ThrowsAsync<GameNotFoundException>(() =>
            ServiceHelpers.RequireGameAsync(repository, gameId, CancellationToken.None));
    }

    // ── RequireMembershipAsync ─────────────────────────────────────────────

    [Fact]
    public async Task RequireMembershipAsync_MembershipExists_ReturnsMembership()
    {
        var gameId = Guid.NewGuid();
        var playerId = Guid.NewGuid();
        var expected = GamePlayer.Create(gameId, playerId);
        var repository = Substitute.For<IGamePlayerRepository>();
        repository.GetAsync(gameId, playerId, Arg.Any<CancellationToken>()).Returns(expected);

        var result = await ServiceHelpers.RequireMembershipAsync(repository, gameId, playerId, CancellationToken.None);

        Assert.Same(expected, result);
    }

    [Fact]
    public async Task RequireMembershipAsync_MembershipNotFound_ThrowsUnauthorizedException()
    {
        var gameId = Guid.NewGuid();
        var playerId = Guid.NewGuid();
        var repository = Substitute.For<IGamePlayerRepository>();
        repository.GetAsync(gameId, playerId, Arg.Any<CancellationToken>()).Returns((GamePlayer?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            ServiceHelpers.RequireMembershipAsync(repository, gameId, playerId, CancellationToken.None));
    }

    // ── MapAssignment ──────────────────────────────────────────────────────

    [Fact]
    public void MapAssignment_Valid_ReturnsAssignmentDto()
    {
        var target = Player.Create("target@test.com", "Target", id: Guid.NewGuid());
        var assignment = Assignment.Create(
            Guid.NewGuid(), Guid.NewGuid(), target.Id,
            new List<Condition>
            {
                AloneCondition.Create(),
                MundaneActionCondition.Create("eating"),
            });

        var players = new List<Player> { target };
        var result = ServiceHelpers.MapAssignment(assignment, target, players);

        Assert.NotNull(result);
        Assert.Equal(assignment.Id, result.Id);
        Assert.Equal(target.Id, result.Target.Id);
        Assert.Equal(2, result.Conditions.Count);
    }

    [Fact]
    public void MapConditionFragment_MapsBuiltInAndRawConditions()
    {
        var specificPerson = Player.Create("person@test.com", "Alice", id: Guid.NewGuid());
        var players = new[] { specificPerson };

        var specific = ServiceHelpers.MapConditionFragment(
            WithSpecificPersonCondition.Create(specificPerson.Id),
            players);
        var specificDefault = ServiceHelpers.MapConditionFragment(
            WithSpecificPersonCondition.Create(null),
            players);
        var alone = ServiceHelpers.MapConditionFragment(AloneCondition.Create(), players);
        var people = ServiceHelpers.MapConditionFragment(WithXPeopleCondition.Create(3), players);
        var action = ServiceHelpers.MapConditionFragment(MundaneActionCondition.Create("walking"), players);
        var custom = ServiceHelpers.MapConditionFragment(CustomCondition.Create("Hold a coffee cup"), players);

        Assert.Equal("condition.withSpecificPerson", specific.Key);
        Assert.Equal("Alice", specific.Params!["name"]);
        Assert.Equal("condition.withSpecificPersonDefault", specificDefault.Key);
        Assert.Equal("condition.alone", alone.Key);
        Assert.Equal("condition.withXPeople", people.Key);
        Assert.Equal("3", people.Params!["count"]);
        Assert.Equal("condition.duringAction", action.Key);
        Assert.Equal("walking", action.Params!["action"]);
        Assert.Equal("condition.raw", custom.Key);
        Assert.Equal("Hold a coffee cup", custom.Params!["text"]);
    }

    [Fact]
    public void DescribeConditions_ResolvesSpecificPersonAndTranslatesActions()
    {
        var specificPerson = Player.Create("person@test.com", "Alice", id: Guid.NewGuid());
        var conditions = new List<Condition>
        {
            AloneCondition.Create(),
            WithSpecificPersonCondition.Create(specificPerson.Id),
            WithXPeopleCondition.Create(3),
            MundaneActionCondition.Create("walking"),
            CustomCondition.Create("Hold a coffee cup"),
        };

        var descriptions = ServiceHelpers.DescribeConditions(conditions, new[] { specificPerson });

        Assert.Equal(
            ["Alone", "With Alice", "With at least 3 people", "walking", "Hold a coffee cup"],
            descriptions.Select(description => description.English).ToArray());
        Assert.Equal(
            ["In je eentje", "Samen met Alice", "Met minstens 3 personen", "lopen", "Hold a coffee cup"],
            descriptions.Select(description => description.Dutch).ToArray());
    }

    [Fact]
    public void CreateAssignmentPushTemplate_EmbedsEnglishAndDutchConditionParams()
    {
        var specificPerson = Player.Create("person@test.com", "Alice", id: Guid.NewGuid());
        var players = new[] { specificPerson };
        var conditions = new List<Condition>
        {
            AloneCondition.Create(),
            WithSpecificPersonCondition.Create(specificPerson.Id),
            MundaneActionCondition.Create("walking"),
        };

        var template = ServiceHelpers.CreateAssignmentPushTemplate(
            "Sam",
            ServiceHelpers.DescribeConditions(conditions, players),
            players,
            "/games/1/assignment");

        Assert.Equal("push.assignment", template.Key);
        Assert.Equal("Sam", template.Params!["target"]);
        Assert.Equal("Alone; With Alice; walking", template.Params!["conditions"]);
        Assert.Equal("In je eentje; Samen met Alice; lopen", template.Params!["conditionsNl"]);
        Assert.Equal(
            "You have a new target: Sam. Conditions: Alone; With Alice; walking.",
            template.FallbackBody);
        Assert.Equal(3, template.Conditions!.Count);
    }

    // ── MapTag ─────────────────────────────────────────────────────────────

    [Fact]
    public void MapTag_Valid_ReturnsTagSubmissionDto()
    {
        var submission = TagSubmission.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = ServiceHelpers.MapTag(submission);

        Assert.NotNull(result);
        Assert.Equal(submission.Id, result.Id);
        Assert.Equal(TagStatus.Pending, result.Status);
        Assert.Equal(submission.SubmittedAt, result.SubmittedAt);
    }
}
