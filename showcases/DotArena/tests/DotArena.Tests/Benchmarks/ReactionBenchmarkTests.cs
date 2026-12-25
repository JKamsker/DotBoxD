using DotArena.Reactions;

namespace DotArena.Tests.Benchmarks;

/// <summary>Keeps the reaction benchmark honest: every way of reacting reaches the player and gives the same advice.</summary>
public sealed class ReactionBenchmarkTests
{
    [Fact]
    public async Task Every_reaction_gives_the_player_the_same_advice()
    {
        var advice = new Dictionary<Reaction, string>();
        foreach (var reaction in Enum.GetValues<Reaction>().Where(r => r != Reaction.None))
        {
            await using var session = await Session.StartAsync(reaction, playerPing: TimeSpan.Zero, pluginPing: TimeSpan.Zero);
            var result = await session.OneByOneAsync(candidates: 24, requests: 10, TimeSpan.FromSeconds(60));

            Assert.True(result.Failed == 0, $"{reaction}: {result.Failure}");
            Assert.Equal(10, result.Answered);
            advice[reaction] = session.LastAnswers;
        }

        Assert.NotEmpty(advice[Reaction.CallsInTurn]);
        Assert.Single(advice.Values.Distinct());
    }
}
