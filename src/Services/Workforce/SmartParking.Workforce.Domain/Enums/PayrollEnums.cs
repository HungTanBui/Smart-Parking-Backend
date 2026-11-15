namespace SmartParking.Workforce.Domain.Enums;

/// <summary>Kind of labour contract; decides how pay, insurance and tax are worked out.</summary>
public enum ContractType
{
    /// <summary>Full-time contract: monthly salary by working days, compulsory insurance, progressive tax.</summary>
    FullTime = 0,

    /// <summary>Part-time contract: hourly rate; insured and progressively taxed only on a contract of 3+ months.</summary>
    PartTime = 1,

    /// <summary>Probation: at least 85% of the job's salary, no insurance, flat 10% tax.</summary>
    Probation = 2,

    /// <summary>Seasonal work under one month: hourly rate, no insurance, flat 10% tax.</summary>
    Seasonal = 3
}

/// <summary>Job family of a pay grade.</summary>
public enum PayGradeCategory
{
    /// <summary>Parking lot staff.</summary>
    Staff = 0,

    /// <summary>Shift lead.</summary>
    ShiftLead = 1,

    /// <summary>Lot manager (paid by the admin, does not clock in).</summary>
    Manager = 2
}

/// <summary>Kind of calendar day for pay purposes.</summary>
public enum DayKind
{
    /// <summary>Normal working day.</summary>
    Normal = 0,

    /// <summary>Weekly rest day of the lot.</summary>
    WeeklyRest = 1,

    /// <summary>Public holiday.</summary>
    Holiday = 2
}

/// <summary>Review state of an overtime request.</summary>
public enum OvertimeStatus
{
    /// <summary>Waiting for the lot manager.</summary>
    Pending = 0,

    /// <summary>Approved: paid at the overtime rate for the time actually worked.</summary>
    Approved = 1,

    /// <summary>Rejected: not paid.</summary>
    Rejected = 2
}

/// <summary>Workflow state of a payroll period.</summary>
public enum PayrollPeriodStatus
{
    /// <summary>Calculated, still editable by the manager.</summary>
    Draft = 0,

    /// <summary>Approved by the admin; no more edits.</summary>
    Approved = 1,

    /// <summary>Finalized: payslips are visible to the staff.</summary>
    Finalized = 2,

    /// <summary>Paid out.</summary>
    Paid = 3
}

/// <summary>Section of a payslip a line belongs to.</summary>
public enum PayslipLineGroup
{
    /// <summary>Income of the employee.</summary>
    Earning = 0,

    /// <summary>Withheld from the employee (insurance, tax, advance, deduction).</summary>
    Deduction = 1,

    /// <summary>Paid by the employer on top (employer insurance, union fee).</summary>
    EmployerCost = 2
}
