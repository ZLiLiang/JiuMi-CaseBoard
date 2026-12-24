namespace JiuMiCaseBoard.Api.Domain;

public enum CaseCategory
{
    MutualSeparation,
    PerformanceDispute,
    DisciplinaryInvestigation,
    LaborArbitration,
    ContractRenewal,
    Other
}

public enum CaseStage
{
    Intake,
    Investigation,
    Negotiation,
    Arbitration,
    Closed
}

public enum OcrStatus
{
    None,
    Pending,
    Processing,
    Completed,
    Failed
}

public enum SpeakerRole
{
    HR,
    Employee,
    Timestamp,
    System
}

public enum SeveranceMode
{
    N,
    NPlusOne,
    TwoN,
    Custom
}

public enum TenureRoundingRule
{
    StatutoryHalfYear,
    Exact,
    Ceiling
}
