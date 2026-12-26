using Librory.Application.Metadata;

namespace Librory.Application.Scanning;

public sealed record CorrectionRequest(
    string DisplayTitle,
    string ConfidenceLabel,
    string? Author = null,
    bool IsAlreadyOwned = false,
    string? DuplicateMessage = null,
    string? RecognitionEvidence = null,
    int? RecognitionRank = null,
    IReadOnlyList<BookMetadataCandidate>? MetadataMatches = null);
