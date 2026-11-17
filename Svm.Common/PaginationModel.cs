namespace Svm.Common;

public class PaginationModel
{
    public PaginationModel(int total, int pageSize, int current, int around)
    {
        PageSize = pageSize;
        Total = total;
        var fullPagesCount = total / pageSize;
        var lastPageItemsCount = total - fullPagesCount * pageSize;
        var add = lastPageItemsCount > 0 ? 1 : 0;
        TotalPages = fullPagesCount + add;
        Current = current;
        First = 1;
        Last = TotalPages;

        if (current > TotalPages)
        {
            current = TotalPages;
        }

        if (current <= around)
        {
            First = null;
            Around = Enumerable.Range(1, 2 * around + 1).ToArray();
            Last = TotalPages;
        }
        else if (current >= TotalPages - around)
        {
            First = 1;
            Around = Enumerable.Range(TotalPages - 2 * around, 2 * around + 1).ToArray();
        }
        else
        {
            First = 1;
            Around = Enumerable.Range(current - around, 2 * around + 1).ToArray(); ;
            Last = TotalPages;
        }

    }
    public int[] PageNumbers { get; set; } = [];
    public int PageSize { get; }
    public int Total { get; }
    public int TotalPages { get; }
    public int? First { get; set; }
    public int? Last { get; set; }
    public int[] Around { get; set; }
    public int Current { get; set; }

    public int SkipsForPage(int page)
    {
        return PageSize * page;
    }

}
