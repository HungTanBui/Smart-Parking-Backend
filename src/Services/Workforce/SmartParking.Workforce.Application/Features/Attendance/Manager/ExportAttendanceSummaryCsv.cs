using SmartParking.Workforce.Application.Interfaces;
using System.Globalization;
using System.Text;
using FluentValidation;
using MediatR;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Exports the per-staff attendance summary for a parking lot as a UTF-8 with BOM CSV file.
/// </summary>
public sealed record ExportAttendanceSummaryCsvQuery(
    Guid LotId,
    DateOnly? From,
    DateOnly? To) : IRequest<AttendanceCsvFileDto>;

public class ExportAttendanceSummaryCsvQueryValidator : AbstractValidator<ExportAttendanceSummaryCsvQuery>
{
    public const int MaxDays = 62;

    /// <summary>
    /// Initializes validation rules for <see cref="ExportAttendanceSummaryCsvQuery"/>.
    /// </summary>
    public ExportAttendanceSummaryCsvQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("from");

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.To.Value.DayNumber - x.From.Value.DayNumber + 1 <= MaxDays)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("to");
    }
}

public class ExportAttendanceSummaryCsvHandler : IRequestHandler<ExportAttendanceSummaryCsvQuery, AttendanceCsvFileDto>
{
    public const string HeaderLine =
        "Mã nhân viên,Họ tên,Số ca,Giờ làm,Giờ đêm,Đi trễ,Về sớm,Vắng,Thiếu giờ ra,Chờ duyệt";

    private readonly IParkingLotGateway _lots;
    private readonly ISender _sender;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExportAttendanceSummaryCsvHandler"/> class.
    /// </summary>
    /// <param name="lots">The parking lot repository.</param>
    /// <param name="sender">The MediatR sender used to reuse <see cref="GetAttendanceSummaryQuery"/>.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public ExportAttendanceSummaryCsvHandler(
        IParkingLotGateway lots,
        ISender sender,
        TimeProvider timeProvider)
    {
        _lots = lots;
        _sender = sender;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Builds the UTF-8 with BOM CSV file for the requested lot and date range.
    /// </summary>
    /// <param name="request">The CSV export query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The CSV byte content and file name.</returns>
    public async Task<AttendanceCsvFileDto> Handle(
        ExportAttendanceSummaryCsvQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken) ?? throw new NotFoundException(CommonErrorCodes.NotFound, "lotId", ShiftMessages.LotNotFound);
        var (from, to) = ManagerAttendanceRules.ResolveDateRange(request.From, request.To, _timeProvider.GetUtcNow());

        var rows = await _sender.Send(new GetAttendanceSummaryQuery(request.LotId, from, to), cancellationToken);
        var bytes = BuildCsvBytes(rows);
        var fileName = $"cham-cong-{lot.Code}-{ShiftFormat.Date(from)}-{ShiftFormat.Date(to)}.csv";

        return new AttendanceCsvFileDto(bytes, fileName);
    }

    /// <summary>
    /// Encodes the summary rows into UTF-8 with BOM CSV bytes with Vietnamese headers and 2-decimal hour columns.
    /// </summary>
    /// <param name="rows">The summary rows to format.</param>
    /// <returns>The UTF-8 with BOM byte array.</returns>
    public static byte[] BuildCsvBytes(IReadOnlyList<StaffAttendanceSummaryDto> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(HeaderLine);

        foreach (var row in rows)
        {
            var workedHours = (row.WorkedMinutes / 60.0).ToString("0.00", CultureInfo.InvariantCulture);
            var nightHours = (row.NightMinutes / 60.0).ToString("0.00", CultureInfo.InvariantCulture);

            sb.Append(Quote(row.StaffUserId.ToString())).Append(',')
              .Append(Quote(row.FullName ?? string.Empty)).Append(',')
              .Append(Quote(row.Shifts.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Quote(workedHours)).Append(',')
              .Append(Quote(nightHours)).Append(',')
              .Append(Quote(row.LateCount.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Quote(row.EarlyLeaveCount.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Quote(row.AbsentCount.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Quote(row.MissingClockOutCount.ToString(CultureInfo.InvariantCulture))).Append(',')
              .Append(Quote(row.PendingCount.ToString(CultureInfo.InvariantCulture)))
              .AppendLine();
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    /// <summary>
    /// Quotes and escapes a CSV field value according to RFC 4180.
    /// </summary>
    /// <param name="value">The raw string value.</param>
    /// <returns>The double-quoted CSV field.</returns>
    private static string Quote(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
