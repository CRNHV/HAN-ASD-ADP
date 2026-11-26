using ADP.Osrs.Collision;
using ADP.Osrs.Transports;

namespace ADP.Lib.Tests.Osrs;

public class TransportLoaderTests
{
    private const string TransportsHeader =
        "# Origin\tDestination\tmenuOption menuTarget objectID\tSkills\tItems\tQuests\tVarbits\tVarPlayers\tDuration\tDisplay info";

    private static string Tsv(params string[] lines) => string.Join("\n", lines) + "\n";

    [Fact]
    public void RowWithBothEndpointsIsAFixedTransport()
    {
        var file = TransportLoader.Parse("transports", Tsv(
            TransportsHeader,
            "3097 3107 0\t3098 3107 0\tOpen Door 9398\t\t\t\t\t\t1\t"));

        var transport = Assert.Single(file.Fixed);
        Assert.Equal(TransportKind.Fixed, transport.Kind);
        Assert.Equal(new WorldPoint(3097, 3107, 0), transport.Origin);
        Assert.Equal(new WorldPoint(3098, 3107, 0), transport.Destination);
        Assert.Equal(1, transport.Cost);
        Assert.False(transport.HasRequirements);
        Assert.Equal("Open Door", transport.Label);
        Assert.Equal("transports", transport.File);
        Assert.Empty(file.Permutations);
        Assert.Empty(file.AnywhereTeleports);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("abc", 1)]
    [InlineData("0", 1)]
    [InlineData("-3", 1)]
    [InlineData("1", 1)]
    [InlineData("30", 30)]
    public void CostIsDurationButAtLeastOne(string duration, int expectedCost)
    {
        var file = TransportLoader.Parse("transports", Tsv(
            TransportsHeader,
            $"3097 3107 0\t3098 3107 0\tOpen Door 9398\t\t\t\t\t\t{duration}\t"));

        Assert.Equal(expectedCost, Assert.Single(file.Fixed).Cost);
    }

    [Theory]
    [InlineData("12 Woodcutting\t\t\t\t", true)]
    [InlineData("\tAXE=1\t\t\t", true)]
    [InlineData("\t\tDragon Slayer I\t\t", true)]
    [InlineData("\t\t\t4070=0\t", true)]
    [InlineData("\t\t\t\t451>0", true)]
    [InlineData("\t\t\t\t", false)]
    public void AnyRequirementColumnMarksTheRow(string requirementColumns, bool expected)
    {
        var file = TransportLoader.Parse("transports", Tsv(
            TransportsHeader,
            $"3097 3107 0\t3098 3107 0\tOpen Door 9398\t{requirementColumns}\t1\t"));

        Assert.Equal(expected, Assert.Single(file.Fixed).HasRequirements);
    }

    [Fact]
    public void WildernessLevelIsNotARequirement()
    {
        var file = TransportLoader.Parse("teleportation_levers", Tsv(
            "# Origin\tDestination\tmenuOption menuTarget objectID\tDuration\tWilderness level",
            "3090 3475 0\t3154 3924 0\tPull Lever 26761\t4\t30"));

        var transport = Assert.Single(file.Fixed);
        Assert.False(transport.HasRequirements);
        Assert.Equal(4, transport.Cost);
        Assert.Equal("Pull Lever", transport.Label);
    }

    [Fact]
    public void DisplayInfoWinsOverTheMenuTextAsLabel()
    {
        var file = TransportLoader.Parse("canoes", Tsv(
            "# Origin\tDestination\tmenuOption menuTarget objectID\tSkills\tItems\tDuration\tDisplay info",
            "3132 3510 0\t3109 3415 0\tPaddle Canoe Canoe Station 12166\t12 Woodcutting\tAXE=1\t30\tBarbarian Village"));

        var transport = Assert.Single(file.Fixed);
        Assert.Equal("Barbarian Village", transport.Label);
        Assert.Equal(30, transport.Cost);
        Assert.True(transport.HasRequirements);
    }

    [Fact]
    public void ColumnsAreFoundByHeaderNameNotByPosition()
    {
        // Same data as the door row, with the columns shuffled and a header without the space after '#'.
        var file = TransportLoader.Parse("transports", Tsv(
            "#Duration\tDisplay info\tDestination\tSkills\tOrigin\tmenuOption menuTarget objectID",
            "7\t\t3098 3107 0\t\t3097 3107 0\tOpen Door 9398"));

        var transport = Assert.Single(file.Fixed);
        Assert.Equal(new WorldPoint(3097, 3107, 0), transport.Origin);
        Assert.Equal(new WorldPoint(3098, 3107, 0), transport.Destination);
        Assert.Equal(7, transport.Cost);
        Assert.Equal("Open Door", transport.Label);
    }

    [Fact]
    public void CommentBlankAndEmptyRowsAreSkipped()
    {
        var file = TransportLoader.Parse("transports", Tsv(
            TransportsHeader,
            "# Tutorial Island\t\t\t\t\t\t\t\t\t",
            "",
            "\t\t\t\t\t\t\t\t\t",
            "3097 3107 0\t3098 3107 0\tOpen Door 9398\t\t\t\t\t\t1\t",
            "   ",
            "3098 3107 0\t3097 3107 0\tOpen Door 9398\t\t\t\t\t\t1\t"));

        Assert.Equal(2, file.Fixed.Count);
        Assert.Empty(file.Permutations);
        Assert.Empty(file.AnywhereTeleports);
    }

    [Fact]
    public void ShortRowsAndWindowsLineEndingsAreHandled()
    {
        var file = TransportLoader.Parse("transports",
            TransportsHeader + "\r\n" + "3097 3107 0\t3098 3107 0\tOpen Door 9398\r\n");

        var transport = Assert.Single(file.Fixed);
        Assert.Equal(1, transport.Cost);
        Assert.Equal("Open Door", transport.Label);
        Assert.False(transport.HasRequirements);
    }

    [Fact]
    public void OriginOnlyTimesDestinationOnlyRowsGivePermutations()
    {
        var file = TransportLoader.Parse("spirit_trees", Tsv(
            "# Origin\tDestination\tmenuOption menuTarget objectID\tSkills\tQuests\tDuration\tDisplay info\tVarbits",
            "2543 3167 0\t\tTravel Spirit tree 26261\t\t\t\t\t",
            "2461 3445 0\t\tTravel Spirit tree 1294\t\t\t2\t\t",
            "\t3185 3508 0\t\t\tTree Gnome Village\t3\t4: Grand Exchange\t",
            "\t1252 3751 0\t\t\t\t5\t7: Farming Guild\t",
            "\t2800 3203 0\t\t\t\t\t5: Brimhaven\t"));

        Assert.Empty(file.Fixed);
        Assert.Empty(file.AnywhereTeleports);
        Assert.Equal(6, file.Permutations.Count);
        Assert.All(file.Permutations, transport => Assert.Equal(TransportKind.Permutation, transport.Kind));

        // Origin order × destination order.
        var first = file.Permutations[0];
        Assert.Equal(new WorldPoint(2543, 3167, 0), first.Origin);
        Assert.Equal(new WorldPoint(3185, 3508, 0), first.Destination);
        Assert.Equal("Travel Spirit tree -> 4: Grand Exchange", first.Label);

        // Cost = max(1, max(origin duration, destination duration)).
        Assert.Equal(new[] { 3, 5, 1, 3, 5, 2 }, file.Permutations.Select(transport => transport.Cost));

        // A requirement on either row counts.
        Assert.Equal(
            new[] { true, false, false, true, false, false },
            file.Permutations.Select(transport => transport.HasRequirements));
    }

    [Fact]
    public void PermutationsSkipIdenticalAndNearbyEndpoints()
    {
        // fairy_rings has threshold 6: same plane and at most 6 tiles apart (Chebyshev) is not an edge.
        var file = TransportLoader.Parse("fairy_rings", Tsv(
            "# Origin\tDestination\tmenuOption menuTarget objectID\tSkills\tQuests\tVarbits\tDuration\tDisplay info",
            "2412 4434 0\t\tConfigure Fairy ring 29560\t\t\t\t5\t",
            "\t2412 4434 0\t\t\t\t\t5\tZANARIS",   // identical → skipped
            "\t2418 4440 0\t\t\t\t\t5\tNEAR",      // distance 6 → skipped
            "\t2419 4434 0\t\t\t\t\t5\tFAR",       // distance 7 → kept
            "\t2412 4434 1\t\t\t\t\t5\tUP"));      // other plane → kept

        Assert.Equal(new[] { "FAR", "UP" }, file.Permutations.Select(transport => transport.Label.Split(" -> ")[1]));
    }

    [Fact]
    public void ThresholdIsZeroForOtherFiles()
    {
        var file = TransportLoader.Parse("some_other_file", Tsv(
            "# Origin\tDestination\tDuration\tDisplay info",
            "2412 4434 0\t\t5\t",
            "\t2412 4434 0\t5\tSAME",
            "\t2413 4434 0\t5\tNEXT"));

        var transport = Assert.Single(file.Permutations);
        Assert.Equal(new WorldPoint(2413, 4434, 0), transport.Destination);
    }

    [Theory]
    [InlineData("fairy_rings", 6)]
    [InlineData("gnome_gliders", 6)]
    [InlineData("hot_air_balloons", 7)]
    [InlineData("magic_mushtrees", 5)]
    [InlineData("quetzals", 5)]
    [InlineData("spirit_trees", 5)]
    [InlineData("transports", 0)]
    [InlineData("charter_ships", 0)]
    public void PermutationThresholdsPerFile(string fileName, int expected)
    {
        Assert.Equal(expected, TransportLoader.PermutationThreshold(fileName));
    }

    [Fact]
    public void DestinationOnlyFileWithoutOriginRowsIsAnywhereTeleports()
    {
        var file = TransportLoader.Parse("teleportation_spells", Tsv(
            "# Destination\tItems\tSkills\tQuests\tDuration\tDisplay info\tWilderness level\tVarbits\tVarPlayers",
            "# Standard Spellbook - Varbit 4070=0\t\t\t\t\t\t\t\t",
            "3213 3424 0\tAIR_RUNE=3&&FIRE_RUNE=1&&LAW_RUNE=1\t25 Magic\t\t4\tVarrock Teleport\t20\t4070=0\t",
            "\t\t\t\t\t\t\t\t",
            "3225 3219 0\t\t\t\t\tLumbridge Home Teleport\t\t\t"));

        Assert.Empty(file.Fixed);
        Assert.Empty(file.Permutations);
        Assert.Equal(2, file.AnywhereTeleports.Count);

        var varrock = file.AnywhereTeleports[0];
        Assert.Equal(TransportKind.AnywhereTeleport, varrock.Kind);
        Assert.Null(varrock.Origin);
        Assert.Equal(new WorldPoint(3213, 3424, 0), varrock.Destination);
        Assert.Equal(4, varrock.Cost);
        Assert.Equal("Varrock Teleport", varrock.Label);
        Assert.True(varrock.HasRequirements);

        var home = file.AnywhereTeleports[1];
        Assert.Equal(1, home.Cost);
        Assert.False(home.HasRequirements);
    }

    [Fact]
    public void EdgesForRespectsTheMode()
    {
        var transports = TransportLoader.Parse("transports", Tsv(
            TransportsHeader,
            "3097 3107 0\t3098 3107 0\tOpen Door 9398\t\t\t\t\t\t1\t",
            "3098 3107 0\t3097 3107 0\tOpen Gate 1\t10 Agility\t\t\t\t\t1\t"));
        var canoes = TransportLoader.Parse("canoes", Tsv(
            "# Origin\tDestination\tDuration",
            "3132 3510 0\t3109 3415 0\t30"));
        var rings = TransportLoader.Parse("fairy_rings", Tsv(
            "# Origin\tDestination\tDuration\tDisplay info",
            "2412 4434 0\t\t5\t",
            "\t2996 3114 0\t5\tA I Q"));
        var spells = TransportLoader.Parse("teleportation_spells", Tsv(
            "# Destination\tDuration\tDisplay info",
            "3213 3424 0\t4\tVarrock Teleport"));
        var files = new[] { canoes, rings, spells, transports };

        Assert.Empty(TransportLoader.EdgesFor(files, TransportMode.WalkOnly));

        // Only the requirement-free fixed rows of transports.tsv.
        var doors = TransportLoader.EdgesFor(files, TransportMode.DoorsAndStairs).ToList();
        Assert.Equal("Open Door", Assert.Single(doors).Label);

        // Everything with an origin, requirements ignored, in file order. Anywhere teleports are not edges between tiles.
        var all = TransportLoader.EdgesFor(files, TransportMode.AllTransports).ToList();
        Assert.Equal(new[] { "canoes", "fairy_rings", "transports", "transports" }, all.Select(transport => transport.File));
        Assert.Equal(all, TransportLoader.EdgesFor(files, TransportMode.AllTransportsAndTeleports).ToList());
    }
}
