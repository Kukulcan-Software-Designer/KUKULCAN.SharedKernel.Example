namespace KUKULCAN.SharedKernel.Example.WebApi.Persistence;

/// <summary>Identifies persistence conflicts caused by document line-number uniqueness constraints.</summary>
internal static class DocumentLineConstraintException
{
    /// <summary>Determines whether an update exception was raised by the specified unique index.</summary>
    /// <param name="exception">The persistence exception to inspect.</param>
    /// <param name="indexName">The exact unique index name associated with the conflict.</param>
    /// <returns><see langword="true"/> when the exception chain identifies the specified index.</returns>
    public static bool IsViolationOf(Exception exception, string indexName)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(indexName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
