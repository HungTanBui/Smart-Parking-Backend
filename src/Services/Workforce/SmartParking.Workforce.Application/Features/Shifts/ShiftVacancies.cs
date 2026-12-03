using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Lists active lot staff with their availability to fill an open shift vacancy.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="VacancyId">The vacancy identifier.</param>
public sealed record GetVacancyCandidatesQuery(Guid LotId, Guid VacancyId)
    : IRequest<IReadOnlyList<ReplacementCandidateDto>>;

/// <summary>
/// Handles <see cref="GetVacancyCandidatesQuery"/>.
/// </summary>
public sealed class GetVacancyCandidatesHandler
    : IRequestHandler<GetVacancyCandidatesQuery, IReadOnlyList<ReplacementCandidateDto>>
{
    private readonly IShiftVacancyRepository _vacancies;
    private readonly IShiftRepository _shifts;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IParkingLotGateway _lots;
    private readonly IStaffDirectory _staffDirectory;
    private readonly IStaffRequestRepository _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetVacancyCandidatesHandler"/> class.
    /// </summary>
    /// <param name="vacancies">The shift vacancy repository.</param>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="lots">The parking lot gateway.</param>
    /// <param name="staffDirectory">The Identity staff directory.</param>
    /// <param name="requests">The staff request repository.</param>
    public GetVacancyCandidatesHandler(
        IShiftVacancyRepository vacancies,
        IShiftRepository shifts,
        IShiftAssignmentRepository assignments,
        IParkingLotGateway lots,
        IStaffDirectory staffDirectory,
        IStaffRequestRepository requests)
    {
        _vacancies = vacancies;
        _shifts = shifts;
        _assignments = assignments;
        _lots = lots;
        _staffDirectory = staffDirectory;
        _requests = requests;
    }

    /// <summary>
    /// Evaluates active lot staff (excluding the former assignee) against the vacancy's time window.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replacement candidates.</returns>
    /// <exception cref="NotFoundException">The vacancy does not exist in the lot.</exception>
    /// <exception cref="BusinessRuleException">The vacancy is already closed.</exception>
    public async Task<IReadOnlyList<ReplacementCandidateDto>> Handle(
        GetVacancyCandidatesQuery request,
        CancellationToken cancellationToken)
    {
        var vacancy = await _vacancies.GetByIdAsync(request.VacancyId, cancellationToken);
        if (vacancy == null || vacancy.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.VacancyNotFoundCode, "vacancyId", ShiftMessages.VacancyNotFound);
        }

        if (vacancy.Status != VacancyStatus.Open)
        {
            throw new BusinessRuleException(ShiftMessages.VacancyClosed, ShiftMessages.VacancyClosedCode);
        }

        var shift = await _shifts.GetByIdAsync(vacancy.ShiftId, cancellationToken);
        var probe = ShiftAssignment.CreateCandidateProbe(vacancy, shift, vacancy.FormerStaffUserId);
        return await ShiftReplacementSupport.EvaluateCandidatesAsync(
            request.LotId,
            vacancy.FormerStaffUserId,
            probe,
            _lots,
            _staffDirectory,
            _assignments,
            _requests,
            cancellationToken);
    }
}

/// <summary>
/// Assigns an eligible lot staff member to fill an open shift vacancy.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="VacancyId">The vacancy identifier.</param>
/// <param name="StaffUserId">The staff member to assign.</param>
/// <param name="ManagerId">The manager filling the vacancy.</param>
public sealed record FillVacancyCommand(
    Guid LotId,
    Guid VacancyId,
    Guid StaffUserId,
    Guid ManagerId) : IRequest<AssignmentDto>;

/// <summary>
/// Validates <see cref="FillVacancyCommand"/>.
/// </summary>
public sealed class FillVacancyCommandValidator : AbstractValidator<FillVacancyCommand>
{
    /// <summary>
    /// Initializes the vacancy fill validation rules.
    /// </summary>
    public FillVacancyCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.VacancyId).NotEmpty();
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();
    }
}

/// <summary>
/// Handles <see cref="FillVacancyCommand"/>.
/// </summary>
public sealed class FillVacancyHandler : IRequestHandler<FillVacancyCommand, AssignmentDto>
{
    private readonly IShiftVacancyRepository _vacancies;
    private readonly IShiftRepository _shifts;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IParkingLotGateway _lots;
    private readonly IStaffRequestRepository _requests;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="FillVacancyHandler"/> class.
    /// </summary>
    /// <param name="vacancies">The shift vacancy repository.</param>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="lots">The parking lot gateway.</param>
    /// <param name="requests">The staff request repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="notifications">The notification sender.</param>
    /// <param name="timeProvider">The application clock.</param>
    public FillVacancyHandler(
        IShiftVacancyRepository vacancies,
        IShiftRepository shifts,
        IShiftAssignmentRepository assignments,
        IParkingLotGateway lots,
        IStaffRequestRepository requests,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        TimeProvider timeProvider)
    {
        _vacancies = vacancies;
        _shifts = shifts;
        _assignments = assignments;
        _lots = lots;
        _requests = requests;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates a new assignment from an open vacancy, marks the vacancy filled, saves, and notifies the staff member.
    /// </summary>
    /// <param name="request">The fill command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created assignment DTO.</returns>
    /// <exception cref="NotFoundException">The vacancy or underlying shift does not exist in the lot.</exception>
    /// <exception cref="BusinessRuleException">The vacancy is closed, the shift started, or the candidate is ineligible.</exception>
    public async Task<AssignmentDto> Handle(FillVacancyCommand request, CancellationToken cancellationToken)
    {
        var vacancy = await _vacancies.GetByIdAsync(request.VacancyId, cancellationToken);
        if (vacancy == null || vacancy.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.VacancyNotFoundCode, "vacancyId", ShiftMessages.VacancyNotFound);
        }

        if (vacancy.Status != VacancyStatus.Open)
        {
            throw new BusinessRuleException(ShiftMessages.VacancyClosed, ShiftMessages.VacancyClosedCode);
        }

        var now = _timeProvider.GetUtcNow();
        if (now >= vacancy.StartsAt)
        {
            throw new BusinessRuleException(ShiftMessages.ShiftAssignmentStarted, ShiftMessages.ShiftAssignmentStartedCode);
        }

        var shift = await _shifts.GetByIdAsync(vacancy.ShiftId, cancellationToken);
        if (shift == null || shift.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.ShiftNotFoundCode, "shiftId", ShiftMessages.ShiftNotFound);
        }

        var assignment = ShiftAssignment.CreateFromVacancy(shift, vacancy, request.StaffUserId, request.ManagerId, now);
        var activeStaffIds = (await _lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken))
            .Select(x => x.StaffUserId)
            .ToHashSet();

        await ShiftReplacementSupport.EnsureCandidateEligibleAsync(
            request.StaffUserId,
            assignment,
            activeStaffIds,
            _assignments,
            _requests,
            cancellationToken);

        vacancy.Fill(assignment.Id, request.ManagerId, now);
        await _assignments.AddAsync(assignment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await ShiftReplacementSupport.NotifyAssignedReplacementAsync(
            _notifications,
            request.StaffUserId,
            assignment.Id,
            vacancy.ShiftName,
            vacancy.WorkDate,
            vacancy.StartsAt,
            vacancy.EndsAt,
            $"workforce-vacancy-{vacancy.Id}-filled",
            cancellationToken);

        return AssignmentDto.From(assignment, vacancy.ShiftName, attendance: null, now);
    }
}

/// <summary>
/// Dismisses an open shift vacancy when no replacement is needed.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="VacancyId">The vacancy identifier.</param>
/// <param name="ManagerId">The manager dismissing the vacancy.</param>
public sealed record DismissVacancyCommand(Guid LotId, Guid VacancyId, Guid ManagerId) : IRequest;

/// <summary>
/// Handles <see cref="DismissVacancyCommand"/>.
/// </summary>
public sealed class DismissVacancyHandler : IRequestHandler<DismissVacancyCommand>
{
    private readonly IShiftVacancyRepository _vacancies;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="DismissVacancyHandler"/> class.
    /// </summary>
    /// <param name="vacancies">The shift vacancy repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The application clock.</param>
    public DismissVacancyHandler(
        IShiftVacancyRepository vacancies,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _vacancies = vacancies;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Marks the open vacancy as dismissed and persists the change.
    /// </summary>
    /// <param name="request">The dismiss command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the dismiss operation.</returns>
    /// <exception cref="NotFoundException">The vacancy does not exist in the lot.</exception>
    /// <exception cref="BusinessRuleException">The vacancy is already closed.</exception>
    public async Task Handle(DismissVacancyCommand request, CancellationToken cancellationToken)
    {
        var vacancy = await _vacancies.GetByIdAsync(request.VacancyId, cancellationToken);
        if (vacancy == null || vacancy.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.VacancyNotFoundCode, "vacancyId", ShiftMessages.VacancyNotFound);
        }

        if (vacancy.Status != VacancyStatus.Open)
        {
            throw new BusinessRuleException(ShiftMessages.VacancyClosed, ShiftMessages.VacancyClosedCode);
        }

        vacancy.Dismiss(request.ManagerId, _timeProvider.GetUtcNow());
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
