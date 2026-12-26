namespace Librory.Domain.Models;

public sealed class LastActiveAdminException()
    : InvalidOperationException("A family must keep at least one active admin.");
