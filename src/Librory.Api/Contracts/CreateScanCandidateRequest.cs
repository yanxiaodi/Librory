using Librory.Application.Metadata;
using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public sealed record CreateScanCandidateRequest(
    string DisplayTitle,
    string ConfidenceLabel,
    string? Author = null,
    bool IsAlreadyOwned = false,
    string? DuplicateMessage = null,
    PreferredLanguage? DetectedLanguage = null,
    string? RecognitionEvidence = null,
    int RecognitionRank = 0,
    IReadOnlyList<BookMetadataImportCandidateRequest>? MetadataMatches = null);
