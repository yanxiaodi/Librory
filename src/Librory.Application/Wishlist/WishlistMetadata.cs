using Librory.Application.Metadata;
using Librory.Application.Scanning;
using Librory.Domain.Models;

namespace Librory.Application.Wishlist;

/// <summary>Reads and writes the metadata match that a wishlist item keeps, in the same format as scan candidates.</summary>
public static class WishlistMetadata
{
    public static string Serialize(BookMetadataCandidate metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        return ScanCandidateMetadataSnapshotSerializer.Serialize([metadata], evidenceText: null);
    }

    public static string? JoinAuthors(BookMetadataCandidate metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        return metadata.Authors.Count == 0 ? null : string.Join(", ", metadata.Authors);
    }

    public static BookMetadataCandidate? Read(WishlistItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return ScanCandidateMetadataSnapshotSerializer.Deserialize(item.MetadataJson)?.Matches.FirstOrDefault();
    }
}
