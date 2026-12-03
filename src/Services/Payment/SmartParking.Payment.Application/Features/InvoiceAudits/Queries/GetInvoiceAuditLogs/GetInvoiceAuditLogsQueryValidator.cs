using FluentValidation;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;

/// <summary>
/// Validator for GetInvoiceAuditLogsQuery.
/// </summary>
public class GetInvoiceAuditLogsQueryValidator : AbstractValidator<GetInvoiceAuditLogsQuery>
{
    public GetInvoiceAuditLogsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThan(0)
            .WithMessage("Trang tìm kiếm phải lớn hơn hoặc bằng 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("Số lượng bản ghi mỗi trang phải từ 1 đến 100.");

        RuleFor(x => x)
            .Must(x => !x.FromUtc.HasValue || !x.ToUtc.HasValue || x.FromUtc <= x.ToUtc)
            .WithMessage("Thời điểm bắt đầu phải nhỏ hơn hoặc bằng thời điểm kết thúc.");
    }
}

