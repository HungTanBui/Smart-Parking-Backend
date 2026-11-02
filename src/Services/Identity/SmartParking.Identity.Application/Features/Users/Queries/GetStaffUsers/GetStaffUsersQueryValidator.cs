using FluentValidation;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

/// <summary>
/// Validator for GetStaffUsersQuery enforcing safe bounds on pagination and filters.
/// </summary>
public class GetStaffUsersQueryValidator : AbstractValidator<GetStaffUsersQuery>
{
    public const int MaxPageSize = 50;

    public GetStaffUsersQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Số trang phải lớn hơn hoặc bằng 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .WithMessage($"Số lượng nhân sự trên mỗi trang phải từ 1 đến {MaxPageSize}.");

        RuleFor(x => x.Search)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Search))
            .WithMessage("Từ khóa tìm kiếm không được vượt quá 100 ký tự.");
    }
}

