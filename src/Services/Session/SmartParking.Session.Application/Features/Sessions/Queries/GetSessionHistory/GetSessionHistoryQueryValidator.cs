using FluentValidation;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;

/// <summary>
/// Validator for GetSessionHistoryQuery enforcing safe bounds on pagination and filters.
/// </summary>
public class GetSessionHistoryQueryValidator : AbstractValidator<GetSessionHistoryQuery>
{
    public const int MaxPageSize = 50;

    public GetSessionHistoryQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Số trang phải lớn hơn hoặc bằng 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithMessage($"Số lượng phần tử trên mỗi trang phải từ 1 đến {MaxPageSize}.");

        RuleFor(x => x.Search)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Search))
            .WithMessage("Từ khóa tìm kiếm không được vượt quá 100 ký tự.");
    }
}

