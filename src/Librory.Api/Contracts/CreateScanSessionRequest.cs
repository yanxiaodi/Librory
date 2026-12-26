namespace Librory.Api.Contracts;

public sealed record CreateScanSessionRequest(
    Guid RecognitionJobId,
    int? RetentionWindowDays = null,
    IReadOnlyList<CreateScanCandidateRequest>? Candidates = null,
    Guid? TargetMemberId = null);
