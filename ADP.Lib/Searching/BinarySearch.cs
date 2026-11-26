namespace ADP.Lib.Searching;

public class BinarySearch<T> where T : IComparable<T>
{
    private readonly List<T> _list;

    public BinarySearch(List<T> list)
    {
        // Copy, so the caller's list is not reordered and outside changes cannot break the sorted order.
        _list = [.. list];
        _list.Sort();
    }

    public void Add(T item)
    {
        _list.Insert(FindInsertionIndex(item), item);
    }

    public void RemoveAt(int index)
    {
        _list.RemoveAt(index);
    }

    public int IndexOfLinearSearch(T item)
    {
        for (int i = 0; i < _list.Count; i++)
        {
            if (_list[i].CompareTo(item) == 0)
                return i;
        }
        return -1;
    }

    public int IndexOfBInarySearch(T searchedItem)
    {
        return IndexOfBinarySearch(_list, 0, _list.Count - 1, searchedItem);
    }

    private static int IndexOfBinarySearch(List<T> sortedList, int left, int right, T searchedItem)
    {
        if (right >= left)
        {
            int mid = left + (right - left) / 2;
            int comparisonResult = searchedItem.CompareTo(sortedList[mid]);
            if (comparisonResult < 0)
            {
                return IndexOfBinarySearch(sortedList, left, mid - 1, searchedItem);
            }
            else if (comparisonResult > 0)
            {
                return IndexOfBinarySearch(sortedList, mid + 1, right, searchedItem);
            }

            int earlierMatch = IndexOfBinarySearch(sortedList, left, mid - 1, searchedItem);
            return earlierMatch != -1 ? earlierMatch : mid;
        }
        else
        {
            return -1;
        }
    }

    // Index of the first element greater than the item, so duplicates are inserted after existing ones.
    private int FindInsertionIndex(T item)
    {
        int left = 0;
        int right = _list.Count;
        while (left < right)
        {
            int mid = left + (right - left) / 2;
            if (_list[mid].CompareTo(item) <= 0)
            {
                left = mid + 1;
            }
            else
            {
                right = mid;
            }
        }
        return left;
    }
}
