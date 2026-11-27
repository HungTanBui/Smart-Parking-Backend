using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Tests.Infrastructure;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Tests.Shifts;

public class ShiftLifecycleEdgeCaseTests
{
    private static readonly DateTimeOffset Now = new(2027, 4, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a shift and its assignment.</summary>
    /// <returns>The shift and assignment.</returns>
    private static (Shift Shift, ShiftAssignment Assignment) Create()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Shift", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, Now);
        return (shift, ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2027, 4, 5), ShiftTestData.Position(shift), null, Guid.NewGuid(), Now));
    }

    /// <summary>Checks vacancy creation and replacement guards reject invalid identifiers and preserve snapshots.</summary>
    [Fact]
    public void VacancyAndReplacement_InvalidInput_RejectsInvalidSnapshot()
    {
        var (shift, assignment) = Create(); var manager = Guid.NewGuid();
        var noAssignment = () => ShiftVacancy.FromAssignment(null!, "Shift", VacancyReason.Leave, null, manager, Now);
        noAssignment.Should().Throw<ArgumentNullException>();
        var noManager = () => ShiftVacancy.FromAssignment(assignment, "Shift", VacancyReason.Leave, null, Guid.Empty, Now);
        noManager.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("by");
        var longName = () => ShiftVacancy.FromAssignment(assignment, new string('x', 101), VacancyReason.Leave, null, manager, Now);
        longName.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("shiftName");
        var vacancy = ShiftVacancy.FromAssignment(assignment, "Shift", VacancyReason.Leave, null, manager, Now);
        var (other, _) = Create();
        var mismatched = () => ShiftAssignment.CreateFromVacancy(other, vacancy, Guid.NewGuid(), manager, Now);
        mismatched.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("shift");
        var noStaff = () => ShiftAssignment.CreateFromVacancy(shift, vacancy, Guid.Empty, manager, Now);
        noStaff.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("staffUserId");
        var noAssigner = () => ShiftAssignment.CreateFromVacancy(shift, vacancy, Guid.NewGuid(), Guid.Empty, Now);
        noAssigner.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("assignedBy");
        var probe = ShiftAssignment.CreateCandidateProbe(vacancy, null, Guid.NewGuid());
        probe.StartsAt.Should().Be(vacancy.StartsAt); probe.EndsAt.Should().Be(vacancy.EndsAt); probe.BreakMinutes.Should().Be(0); probe.BreakStartsAt.Should().BeNull();
    }

    /// <summary>Checks fill validation rejects every empty identifier.</summary>
    [Fact]
    public void FillVacancyValidator_EmptyIds_ReportsAllFields()
    {
        var validator = new FillVacancyCommandValidator();
        validator.Validate(new FillVacancyCommand(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty)).Errors.Select(e => e.PropertyName)
            .Should().BeEquivalentTo(["LotId", "VacancyId", "StaffUserId", "ManagerId"]);
        validator.Validate(new FillVacancyCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    /// <summary>Checks an open vacancy whose shift was removed fails before any assignment or save.</summary>
    /// <returns>The fill assertion task.</returns>
    [Fact]
    public async Task FillVacancy_MissingShift_ThrowsShiftNotFoundWithoutSaving()
    {
        var (_, assignment) = Create(); var manager = Guid.NewGuid(); var vacancy = ShiftVacancy.FromAssignment(assignment, "Shift", VacancyReason.Leave, null, manager, Now);
        var vacancies = new Mock<IShiftVacancyRepository>(); var shifts = new Mock<IShiftRepository>(); var assignments = new Mock<IShiftAssignmentRepository>(); var uow = new Mock<IUnitOfWork>();
        vacancies.Setup(v => v.GetByIdAsync(vacancy.Id, It.IsAny<CancellationToken>())).ReturnsAsync(vacancy);
        var clock = new FakeTimeProvider(); clock.Set(Now);
        var handler = new FillVacancyHandler(vacancies.Object, shifts.Object, assignments.Object, Mock.Of<IParkingLotGateway>(), Mock.Of<IStaffRequestRepository>(), uow.Object, Mock.Of<INotificationSender>(), clock);
        var act = () => handler.Handle(new(vacancy.ParkingLotId, vacancy.Id, Guid.NewGuid(), manager), default);
        (await act.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftNotFoundCode);
        assignments.VerifyNoOtherCalls(); uow.VerifyNoOtherCalls(); vacancy.Status.Should().Be(VacancyStatus.Open);
    }

    /// <summary>Checks invalid replacement audit inputs cannot produce a misleading log.</summary>
    /// <param name="field">The invalid input.</param>
    [Theory]
    [InlineData("assignmentId")]
    [InlineData("parkingLotId")]
    [InlineData("fromStaffUserId")]
    [InlineData("toStaffUserId")]
    [InlineData("sameStaff")]
    [InlineData("changedBy")]
    [InlineData("reason")]
    [InlineData("longReason")]
    public void ReplacementLog_InvalidInput_ThrowsArgumentException(string field)
    {
        var from = Guid.NewGuid();
        var act = () => ShiftReplacementLog.Create(field == "assignmentId" ? Guid.Empty : Guid.NewGuid(), field == "parkingLotId" ? Guid.Empty : Guid.NewGuid(), field == "fromStaffUserId" ? Guid.Empty : from, field == "toStaffUserId" ? Guid.Empty : field == "sameStaff" ? from : Guid.NewGuid(), field == "reason" ? " " : field == "longReason" ? new string('x', ShiftReplacementLog.ReasonMaxLength + 1) : "reason", field == "changedBy" ? Guid.Empty : Guid.NewGuid(), Now);
        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be(field is "sameStaff" ? "toStaffUserId" : field is "longReason" ? "reason" : field);
    }

    /// <summary>Checks vacancy guards preserve the open state and terminal states reject further changes.</summary>
    [Fact]
    public void Vacancy_InvalidCloseAndRepeatedClose_PreservesStateOrThrows()
    {
        var (_, assignment) = Create(); var manager = Guid.NewGuid();
        var vacancy = ShiftVacancy.FromAssignment(assignment, " Shift ", VacancyReason.Leave, Guid.NewGuid(), manager, Now);
        vacancy.Invoking(v => v.Fill(Guid.Empty, manager, Now)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("assignmentId");
        vacancy.Invoking(v => v.Fill(Guid.NewGuid(), Guid.Empty, Now)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("by");
        vacancy.Invoking(v => v.Dismiss(Guid.Empty, Now)).Should().Throw<ArgumentException>();
        vacancy.Status.Should().Be(VacancyStatus.Open);
        var replacement = Guid.NewGuid(); vacancy.Fill(replacement, manager, Now.AddHours(1));
        vacancy.FilledAssignmentId.Should().Be(replacement); vacancy.ClosedAt.Should().Be(Now.AddHours(1)); vacancy.ClosedBy.Should().Be(manager);
        vacancy.Invoking(v => v.Fill(Guid.NewGuid(), manager, Now)).Should().Throw<InvalidOperationException>();
        vacancy.Invoking(v => v.Dismiss(manager, Now)).Should().Throw<InvalidOperationException>();
        var dismissed = ShiftVacancy.FromAssignment(assignment, "Shift", VacancyReason.Leave, null, manager, Now);
        dismissed.Dismiss(manager, Now);
        dismissed.Status.Should().Be(VacancyStatus.Dismissed); dismissed.FilledAssignmentId.Should().BeNull();
        dismissed.Invoking(v => v.Dismiss(manager, Now)).Should().Throw<InvalidOperationException>();
    }

    /// <summary>Checks assignment replacement cannot cross the shift start boundary.</summary>
    [Fact]
    public void Reassign_AtShiftStart_RejectsChangeWithoutMutatingStaff()
    {
        var (_, assignment) = Create(); var original = assignment.StaffUserId;
        assignment.Invoking(a => a.Reassign(Guid.Empty, Guid.NewGuid(), Now)).Should().Throw<ArgumentException>();
        assignment.Invoking(a => a.Reassign(Guid.NewGuid(), Guid.NewGuid(), assignment.StartsAt)).Should().Throw<InvalidOperationException>();
        assignment.StaffUserId.Should().Be(original);
    }
}
