namespace AccountingERP.Domain.Common;

public static class Ids
{
    /// <summary>Time-ordered GUID (version 7): keeps B-tree inserts mostly sequential.</summary>
    public static Guid New() => Guid.CreateVersion7();
}
