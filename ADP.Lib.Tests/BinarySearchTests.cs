using ADP.Lib.Searching;

namespace ADP.Lib.Tests;

public class BinarySearchTests
{
    [Theory]
    [InlineData(new int[] { 5, 1, 4, 2, 3 })]
    [InlineData(new int[] { 115, 100, 51, 41, 16, 31, 13 })]
    [InlineData(new int[] { 42 })]
    public void ShouldFindEveryItemAtItsSortedIndex(int[] input)
    {
        var search = new BinarySearch<int>(input.ToList());

        var sorted = input.Order().ToArray();

        for (int i = 0; i < sorted.Length; i++)
        {
            Assert.Equal(i, search.IndexOfBInarySearch(sorted[i]));
            Assert.Equal(i, search.IndexOfLinearSearch(sorted[i]));
        }
    }

    [Theory]
    [InlineData(new int[] { }, 1)]
    [InlineData(new int[] { 2, 4, 6 }, 1)]
    [InlineData(new int[] { 2, 4, 6 }, 5)]
    [InlineData(new int[] { 2, 4, 6 }, 7)]
    public void ShouldReturnMinusOneWhenItemIsMissing(int[] input, int missing)
    {
        var search = new BinarySearch<int>(input.ToList());

        Assert.Equal(-1, search.IndexOfBInarySearch(missing));
        Assert.Equal(-1, search.IndexOfLinearSearch(missing));
    }

    [Theory]
    [InlineData(new int[] { 1, 2, 2, 2, 3 }, 2, 1)]
    [InlineData(new int[] { 2, 2, 2, 2 }, 2, 0)]
    [InlineData(new int[] { 1, 1, 2, 3, 3 }, 3, 3)]
    [InlineData(new int[] { 1, 2, 3, 3, 3, 3, 3, 3 }, 3, 2)]
    [InlineData(new int[] { 1, 1, 1, 1, 1, 1, 2 }, 1, 0)]
    public void ShouldReturnFirstIndexForDuplicates(int[] input, int searched, int expectedIndex)
    {
        var search = new BinarySearch<int>(input.ToList());

        Assert.Equal(expectedIndex, search.IndexOfBInarySearch(searched));
        Assert.Equal(expectedIndex, search.IndexOfLinearSearch(searched));
    }

    [Fact]
    public void ConstructorShouldNotTouchCallersList()
    {
        var input = new List<int> { 5, 1, 4, 2, 3 };

        var search = new BinarySearch<int>(input);
        input.Add(0);

        Assert.Equal(new List<int> { 5, 1, 4, 2, 3, 0 }, input);
        Assert.Equal(-1, search.IndexOfBInarySearch(0));
        Assert.Equal(0, search.IndexOfBInarySearch(1));
    }

    [Fact]
    public void AddShouldKeepItemsSorted()
    {
        // A small value range on purpose, so the input contains many duplicates.
        const int maxValue = 200;
        var rand = new Random(42);
        var reference = new List<int>();
        var search = new BinarySearch<int>(new List<int>());

        for (int i = 0; i < 1_000; i++)
        {
            int value = rand.Next(0, maxValue);
            reference.Add(value);
            search.Add(value);
        }

        reference.Sort();

        AssertMatchesReference(reference, search, maxValue);
    }

    [Fact]
    public void RemoveAtShouldKeepItemsSorted()
    {
        const int maxValue = 200;
        var rand = new Random(42);
        var reference = Enumerable.Range(0, 1_000)
            .Select(_ => rand.Next(0, maxValue))
            .ToList();
        var search = new BinarySearch<int>(reference);

        reference.Sort();

        for (int i = 0; i < 500; i++)
        {
            int index = rand.Next(reference.Count);
            reference.RemoveAt(index);
            search.RemoveAt(index);
        }

        AssertMatchesReference(reference, search, maxValue);
    }

    // List.IndexOf gives the first occurrence, or -1 for values that are not in the list.
    private static void AssertMatchesReference(List<int> sortedReference, BinarySearch<int> search, int maxValue)
    {
        for (int value = 0; value < maxValue; value++)
        {
            int expectedIndex = sortedReference.IndexOf(value);

            Assert.Equal(expectedIndex, search.IndexOfBInarySearch(value));
            Assert.Equal(expectedIndex, search.IndexOfLinearSearch(value));
        }
    }
}
