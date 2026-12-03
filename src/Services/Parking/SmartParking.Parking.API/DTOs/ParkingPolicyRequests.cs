namespace SmartParking.Parking.API.DTOs;

/// <summary>POST /api/v1/parking-lots/{lotId}/policy/acceptances: the version the customer read and accepts.</summary>
public class AcceptLotPolicyRequest
{
    public Guid? PolicyVersionId { get; init; }
}

/// <summary>PUT /api/v1/manager/parking-lots/{lotId}/policy/draft: full content of the draft.</summary>
public class SaveLotPolicyDraftRequest
{
    public string? Title { get; init; }
    public List<PolicyClauseRequest?>? Clauses { get; init; }
}

/// <summary>One clause of <see cref="SaveLotPolicyDraftRequest"/>: plain text, only **bold** and line breaks are meaningful.</summary>
public class PolicyClauseRequest
{
    public string? Title { get; init; }
    public string? Body { get; init; }
}
