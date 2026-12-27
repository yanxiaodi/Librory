using Librory.Application.Metadata;

namespace Librory.Api.Contracts;

public sealed record UpdateScanCandidateRequest(
    string DisplayTitle,
    string ConfidenceLabel,
    string? Author = null,
    bool IsAlreadyOwned = false,
    string? DuplicateMessage = null,
    string? RecognitionEvidence = null,
    int? RecognitionRank = null,
    IReadOnlyList<BookMetadataImportCandidateRequest>? MetadataMatches = null);
